using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using BuMatrixSecurityRoleAssigner.Core.Entities;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// Team/role data access and the add/remove logic. Depends only on IOrganizationService,
    /// so it can be exercised in a unit test against a fake service - no WinForms, no
    /// PluginControlBase/WorkAsync. Uses the early-bound entity classes under
    /// Generated/Entities (regenerate via `pac modelbuilder build` - see that folder's README)
    /// instead of magic-string attribute/entity names.
    /// </summary>
    public class TeamRoleAssignmentService
    {
        /// <summary>
        /// How many roles go into one Associate/Disassociate call, and so also how often progress
        /// is reported within a single target (target boundaries always report). Chunking the
        /// platform call is what lets progress move inside a target instead of only at target
        /// boundaries; 10 is small enough that a long run feels alive, and large enough that the
        /// extra round trips stay a rounding error next to the per-role work the platform does
        /// anyway.
        /// </summary>
        public const int RoleBatchSize = 10;

        private readonly IOrganizationService _service;

        public TeamRoleAssignmentService(IOrganizationService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        /// <summary>
        /// Retrieves the teams that can hold security roles.
        /// <para>
        /// <paramref name="progress"/>, when supplied, is called once per retrieved page with the
        /// running record count. A tenant with six figures of rows is tens of round trips at
        /// 5,000 a page, which is minutes of a progress dialog that would otherwise say nothing
        /// at all and read as a hang.
        /// </para>
        /// </summary>
        public List<TeamItem> RetrieveTeams(bool ignorePowerVirtualAgentTeams = true, Action<int> progress = null)
        {
            var query = new QueryExpression(Team.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Team.Fields.Name, Team.Fields.BusinessUnitId, Team.Fields.TeamType,
                    Team.Fields.Description),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            // Access teams can't hold security roles, so they're never valid targets - exclude
            // them at the query level rather than offering them as selectable and relying solely
            // on the per-target Associate/Disassociate fault catch (which stays as a fallback for
            // any other target type that legitimately can't hold a role).
            // team_type.Zugreifen (org language is German) is the generated name for the "Access" team type.
            query.Criteria.AddCondition(Team.Fields.TeamType, ConditionOperator.NotEqual, (int)team_type.Zugreifen);
            if (ignorePowerVirtualAgentTeams)
            {
                // DoesNotContain is present in the SDK enum but is rejected by some Dataverse
                // organizations as an unknown QueryExpression operator. NotLike is the supported
                // QueryExpression string operator; keep rows with no description explicitly because
                // SQL-style NOT LIKE does not match null values.
                query.Criteria.AddFilter(new FilterExpression(LogicalOperator.Or)
                {
                    Conditions =
                    {
                        new ConditionExpression(Team.Fields.Description, ConditionOperator.Null),
                        new ConditionExpression(Team.Fields.Description, ConditionOperator.NotLike,
                            "%power virtual agents%")
                    }
                });
            }
            query.AddOrder(Team.Fields.Name, OrderType.Ascending);

            var list = new List<TeamItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var t in ec.Entities.Select(e => e.ToEntity<Team>()))
                {
                    var bu = t.BusinessUnitId;
                    list.Add(new TeamItem
                    {
                        Id = t.Id,
                        Name = t.Name,
                        BusinessUnitId = bu?.Id ?? Guid.Empty,
                        BusinessUnitName = bu?.Name ?? string.Empty,
                        TeamType = t.FormattedValues.ContainsKey(Team.Fields.TeamType)
                            ? t.FormattedValues[Team.Fields.TeamType]
                            : string.Empty
                    });
                }
                progress?.Invoke(list.Count);
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
        }

        /// <summary>
        /// Users mode: analogous to <see cref="RetrieveTeams"/>. Disabled users are included, not
        /// excluded - flagged via <see cref="UserItem.IsDisabled"/> so the caller can warn rather
        /// than silently letting a role get assigned to a disabled account.
        /// <paramref name="progress"/> reports the running record count per page, as in
        /// <see cref="RetrieveTeams"/> - this is the load that gets long on a large tenant.
        /// </summary>
        public List<UserItem> RetrieveUsers(Action<int> progress = null)
        {
            var query = new QueryExpression(SystemUser.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(SystemUser.Fields.FullName, SystemUser.Fields.BusinessUnitId, SystemUser.Fields.IsDisabled),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(SystemUser.Fields.FullName, OrderType.Ascending);

            var list = new List<UserItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var u in ec.Entities.Select(e => e.ToEntity<SystemUser>()))
                {
                    var bu = u.BusinessUnitId;
                    list.Add(new UserItem
                    {
                        Id = u.Id,
                        Name = u.FullName,
                        BusinessUnitId = bu?.Id ?? Guid.Empty,
                        BusinessUnitName = bu?.Name ?? string.Empty,
                        IsDisabled = u.IsDisabled ?? false
                    });
                }
                progress?.Invoke(list.Count);
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list;
        }

        /// <summary>
        /// All security roles, one row per business-unit copy. <paramref name="progress"/> reports
        /// the running record count per page, as in <see cref="RetrieveTeams"/>.
        /// </summary>
        public List<RoleItem> RetrieveRoles(Action<int> progress = null)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.Name, Role.Fields.BusinessUnitId, Role.Fields.ParentRootRoleId),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };
            query.AddOrder(Role.Fields.Name, OrderType.Ascending);

            var list = new List<RoleItem>();
            EntityCollection ec;
            do
            {
                ec = _service.RetrieveMultiple(query);
                foreach (var r in ec.Entities.Select(e => e.ToEntity<Role>()))
                {
                    var bu = r.BusinessUnitId;
                    var root = r.ParentRootRoleId;
                    list.Add(new RoleItem
                    {
                        Id = r.Id,
                        Name = r.Name,
                        BusinessUnitId = bu?.Id ?? Guid.Empty,
                        BusinessUnitName = bu?.Name ?? string.Empty,
                        // For a role in the root BU, parentrootroleid points to itself; fall back to own id.
                        RootRoleId = root?.Id ?? r.Id
                    });
                }
                progress?.Invoke(list.Count);
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            // The query only orders by name server-side; business unit is a lookup, so ordering
            // by its attribute would sort by the underlying id rather than the displayed BU name.
            // Sort client-side instead, so every BU copy of a role sorts consistently by BU name.
            return list
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.BusinessUnitName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Informational only - reads the undocumented <c>EnableOwnershipAcrossBusinessUnits</c>
        /// OrgDBOrgSetting from <c>organization.orgdborgsettings</c> to report whether the
        /// connected org has modernized (matrix) business units switched on. There is no
        /// generated early-bound entity for <c>organization</c> (an internal/undocumented column,
        /// unlike the modeled entities used elsewhere in this class), so this queries it directly.
        /// Decides which copy of a role <see cref="Plan"/> writes.
        /// Degrades to <see cref="ModernizedBuStatus.Unknown"/> rather than throwing - the read
        /// requires elevated (System Administrator/System Customizer) privilege and the XML shape
        /// is undocumented, so any failure here should never block Load.
        /// </summary>
        public ModernizedBuStatus GetModernizedBuStatus()
        {
            try
            {
                var query = new QueryExpression("organization")
                {
                    ColumnSet = new ColumnSet("orgdborgsettings"),
                    PageInfo = new PagingInfo { Count = 1, PageNumber = 1 }
                };
                var org = _service.RetrieveMultiple(query).Entities.FirstOrDefault();
                if (org == null)
                    return ModernizedBuStatus.Unknown;

                var xml = org.GetAttributeValue<string>("orgdborgsettings");
                // Dataverse may leave out the value instead of refusing when the caller may not read it.
                // Calling that classic would add and remove copies that nobody picked.
                if (string.IsNullOrWhiteSpace(xml))
                    return ModernizedBuStatus.Unknown;

                // Match by local name, not a namespace-qualified XName: the blob's shape is
                // undocumented, and a default xmlns on its root would otherwise make Descendants(string)
                // silently find nothing.
                var value = XDocument.Parse(xml).Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "EnableOwnershipAcrossBusinessUnits")?.Value?.Trim();
                // OrgDBOrgSettings booleans appear as either "true" or "1" (see
                // docs/research/modernized-vs-classic-bu-detection.md) - accept both.
                return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1"
                    ? ModernizedBuStatus.Yes
                    : ModernizedBuStatus.No;
            }
            catch (Exception)
            {
                // Privilege fault, throttling, or a future shape change in the undocumented blob -
                // never let this fail the whole Load.
                return ModernizedBuStatus.Unknown;
            }
        }

        /// <summary>Role ids (BU-specific) currently associated with the given team.</summary>
        public HashSet<Guid> GetTeamRoleIds(Guid teamId)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.RoleId)
            };
            var link = query.AddLink(TeamRoles.EntityLogicalName, Role.Fields.RoleId, TeamRoles.Fields.RoleId);
            link.LinkCriteria.AddCondition(TeamRoles.Fields.TeamId, ConditionOperator.Equal, teamId);

            var result = _service.RetrieveMultiple(query);
            return new HashSet<Guid>(result.Entities.Select(e => e.Id));
        }

        /// <summary>Role ids (BU-specific) currently associated with the given user.</summary>
        public HashSet<Guid> GetUserRoleIds(Guid userId)
        {
            var query = new QueryExpression(Role.EntityLogicalName)
            {
                ColumnSet = new ColumnSet(Role.Fields.RoleId)
            };
            var link = query.AddLink(SystemUserRoles.EntityLogicalName, Role.Fields.RoleId, SystemUserRoles.Fields.RoleId);
            link.LinkCriteria.AddCondition(SystemUserRoles.Fields.SystemUserId, ConditionOperator.Equal, userId);

            var result = _service.RetrieveMultiple(query);
            return new HashSet<Guid>(result.Entities.Select(e => e.Id));
        }

        internal HashSet<Guid> GetExistingRoleIds(IAssignmentTarget target) =>
            target.EntityLogicalName == Team.EntityLogicalName
                ? GetTeamRoleIds(target.Id)
                : GetUserRoleIds(target.Id);

        /// <summary>
        /// Reads what the targets hold now and works out what a run would change, without changing anything.
        /// Targets are teams or users, not mixed. Which copy of a role is meant depends on <paramref name="mode"/>:
        /// <list type="bullet">
        /// <item>Yes (modernized): exactly the copy selected. Never another one.</item>
        /// <item>No (classic): the list shows one row per role, so a row stands for the role in every
        /// business unit. Add means the copy in the target's own business unit, remove means every copy.</item>
        /// <item>Unknown: exactly the copy selected. Only if Dataverse refuses that very role on add because
        /// of its business unit,
        /// <see cref="Apply"/> tries the target's own copy and says so (<see cref="OperationLog.ClassicBuDetected"/>).</item>
        /// </list>
        /// </summary>
        /// <param name="allRoles">Every role, not just the selection.</param>
        /// <param name="removeFromAllBus">
        /// Remove only, off by default: also remove the copies of each selected role from other business units.
        /// </param>
        /// <param name="progress">Gets the number of targets read so far.</param>
        /// <param name="stop">Asked before each read. Null is returned once it says true.</param>
        public AssignmentPlan Plan(
            IReadOnlyList<IAssignmentTarget> targets,
            IReadOnlyList<RoleItem> selectedRoles,
            IReadOnlyList<RoleItem> allRoles,
            bool add,
            bool removeFromAllBus = false,
            ModernizedBuStatus mode = ModernizedBuStatus.Unknown,
            Action<int> progress = null,
            Func<bool> stop = null)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            if (selectedRoles == null) throw new ArgumentNullException(nameof(selectedRoles));
            if (allRoles == null) throw new ArgumentNullException(nameof(allRoles));

            var classic = mode == ModernizedBuStatus.No;
            var copies = new RoleCopies(allRoles);
            var everyCopy = !add && (classic || removeFromAllBus);
            var knownIds = new HashSet<Guid>(allRoles.Select(r => r.Id));
            var selectedIds = new HashSet<Guid>(selectedRoles.Select(r => r.Id));
            var rows = (everyCopy ? selectedRoles.SelectMany(copies.Of) : selectedRoles)
                .GroupBy(r => r.Id).Select(g => g.First()).ToList();
            // With classic business units a row stands for the role in every business unit.
            var checkedRows = selectedRoles.GroupBy(r => classic ? r.RootRoleId : r.Id).Select(g => g.First()).ToList();

            PlannedRole PlanAdd(IAssignmentTarget target, RoleItem row, HashSet<Guid> existing)
            {
                var role = classic ? copies.In(row, target.BusinessUnitId) : row;
                return role == null
                    ? new PlannedRole(row, PlannedEffect.NoCopy, false)
                    : new PlannedRole(role, existing.Contains(role.Id) ? PlannedEffect.AlreadyDone : PlannedEffect.Change, false);
            }

            // Only copies that are there matter. With hundreds of business units the others would swamp the
            // count and the memory. A checked row that finds nothing to remove is mentioned once.
            List<PlannedRole> PlanRemove(HashSet<Guid> existing)
            {
                var changes = rows.Where(r => existing.Contains(r.Id))
                    .Select(r => new PlannedRole(r, PlannedEffect.Change, isUnchecked: !classic && !selectedIds.Contains(r.Id))).ToList();
                var changingRoots = new HashSet<Guid>(changes.Select(c => c.Role.RootRoleId));
                return changes.Concat(checkedRows
                        .Where(r => classic ? !changingRoots.Contains(r.RootRoleId) : !existing.Contains(r.Id))
                        .Select(r => new PlannedRole(r, PlannedEffect.AlreadyDone, false)))
                    .ToList();
            }

            var planned = new List<PlannedTarget>();
            foreach (var target in targets)
            {
                if (stop != null && stop()) return null;
                try
                {
                    var existing = GetExistingRoleIds(target);
                    planned.Add(new PlannedTarget(target, !add
                        ? PlanRemove(existing)
                        : rows.Select(row => PlanAdd(target, row, existing)).GroupBy(r => r.Role.Id).Select(g => g.First()).ToList(),
                        mayHoldMoreCopies: everyCopy && !existing.IsSubsetOf(knownIds)));
                }
                catch (Exception ex)
                {
                    planned.Add(new PlannedTarget(target, checkedRows.Select(r => new PlannedRole(r, PlannedEffect.AlreadyDone, false)).ToList(), ex.Message));
                }
                progress?.Invoke(planned.Count);
            }
            return new AssignmentPlan(add, mode, planned, copies);
        }

        /// <summary>
        /// Carries out a plan, and nothing that isn't in it. What has settled itself since the plan was made
        /// is skipped.
        /// </summary>
        /// <param name="progress">
        /// Reported in role units, see <see cref="AssignRemoveProgress"/>, about once per
        /// <see cref="RoleBatchSize"/> units.
        /// </param>
        /// <param name="stop">
        /// Asked before each change. Once it says true, nothing more is sent, and the log says what was left.
        /// </param>
        public OperationLog Apply(AssignmentPlan plan, Action<AssignRemoveProgress> progress = null, Func<bool> stop = null) =>
            new AssignmentRun(this, plan ?? throw new ArgumentNullException(nameof(plan)), progress, stop).Execute();

        internal void AssociateOrDisassociate(IAssignmentTarget target, IEnumerable<EntityReference> roleRefs, bool add)
        {
            var refs = new EntityReferenceCollection(roleRefs.ToList());
            var relationship = new Relationship(target.RelationshipSchemaName);
            if (add)
                _service.Associate(target.EntityLogicalName, target.Id, relationship, refs);
            else
                _service.Disassociate(target.EntityLogicalName, target.Id, relationship, refs);
        }
    }
}
