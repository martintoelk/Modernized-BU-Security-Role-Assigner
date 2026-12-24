using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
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
        /// Decides which copy of a role <see cref="AssignOrRemove"/> writes.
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

        private HashSet<Guid> GetExistingRoleIds(IAssignmentTarget target) =>
            target.EntityLogicalName == Team.EntityLogicalName
                ? GetTeamRoleIds(target.Id)
                : GetUserRoleIds(target.Id);

        /// <summary>
        /// Assigns or removes <paramref name="selectedRoles"/> for each of <paramref name="targets"/>
        /// - teams or users, not mixed within one call (mode is decided by the caller).
        /// Which copy of a role is written depends on <paramref name="mode"/>:
        /// <list type="bullet">
        /// <item>Yes (modernized): exactly the copy selected, or an error. Never another one.</item>
        /// <item>No (classic): the list shows one row per role, so a row stands for the role in every
        /// business unit. Add assigns the copy in the target's own business unit, remove takes away
        /// every copy.</item>
        /// <item>Unknown: exactly the copy selected. Only if Dataverse refuses that very role on add,
        /// the target's own copy (from <paramref name="allRoles"/>) is tried, and a success is surfaced
        /// as a warning (<see cref="OperationLog.ClassicBuDetected"/>).</item>
        /// </list>
        /// <para>
        /// Remove-only, default off: <paramref name="removeFromAllBus"/>. Normal remove only touches
        /// the exact role row(s) selected (one BU copy per selection). When on, each selected role is
        /// widened to every BU copy sharing its <see cref="RoleItem.RootRoleId"/> and every copy
        /// currently assigned to the team is removed, not just the row picked in the list - a wider
        /// blast radius, so the caller should confirm first.
        /// </para>
        /// <para>
        /// <paramref name="progress"/> is reported in role units - see
        /// <see cref="AssignRemoveProgress"/> - and is throttled to roughly one report per
        /// <see cref="RoleBatchSize"/> units.
        /// </para>
        /// </summary>
        public OperationLog AssignOrRemove(
            IReadOnlyList<IAssignmentTarget> targets,
            IReadOnlyList<RoleItem> selectedRoles,
            IReadOnlyList<RoleItem> allRoles,
            bool add,
            bool removeFromAllBus = false,
            Action<AssignRemoveProgress> progress = null,
            ModernizedBuStatus mode = ModernizedBuStatus.Unknown)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            if (selectedRoles == null) throw new ArgumentNullException(nameof(selectedRoles));
            if (allRoles == null) throw new ArgumentNullException(nameof(allRoles));

            var classic = mode == ModernizedBuStatus.No;
            if (classic && !add) removeFromAllBus = true;

            // Index every role copy by (root role, business unit), for classic business units.
            var byRootBu = allRoles.GroupBy(r => r.RootRoleId)
                                    .ToDictionary(g => g.Key, g => g.ToDictionary(r => r.BusinessUnitId, r => r));

            // Only needed for "remove from all BUs": every role copy sharing a root role, as a list.
            var byRootAll = !add && removeFromAllBus
                ? allRoles.GroupBy(r => r.RootRoleId).ToDictionary(g => g.Key, g => g.ToList())
                : null;

            var log = new OperationLog();

            // Modernized default: assign/remove exactly what the user picked, whatever its BU -
            // unless removeFromAllBus widens each selection to every BU copy of that logical role.
            // Neither the selection nor the widening depends on the target, so this is computed
            // once and every target works through the same rows.
            var rolesPerTarget = WidenSelection(selectedRoles, byRootAll);

            // Progress is counted in role units - see AssignRemoveProgress for why targets alone
            // make too coarse a denominator.
            var totalUnits = rolesPerTarget.Count * targets.Count;
            var unitsDone = 0;
            var targetsDone = 0;
            var lastReportedUnits = -RoleBatchSize;  // so the opening report always fires
            var currentTargetName = string.Empty;

            void Report(bool force = false)
            {
                if (progress == null)
                    return;
                if (!force && unitsDone - lastReportedUnits < RoleBatchSize)
                    return;
                lastReportedUnits = unitsDone;
                progress(new AssignRemoveProgress(unitsDone, totalUnits, targetsDone, targets.Count, currentTargetName));
            }

            void ProcessTarget(IAssignmentTarget target)
            {
                if (add && target is UserItem { IsDisabled: true })
                    log.DisabledUserWarnings.Add(target.Name);

                HashSet<Guid> existing;
                try
                {
                    existing = GetExistingRoleIds(target);
                }
                catch (Exception ex)
                {
                    log.Errors.Add($"{target.Name}: could not read existing roles ({ex.Message})");
                    return;
                }

                var roleTargets = new List<RoleItem>();
                foreach (var picked in rolesPerTarget)
                {
                    var row = classic && add ? CopyIn(byRootBu, picked, target.BusinessUnitId) : picked;
                    if (row == null)
                    {
                        log.NoRoleInBu.Add($"{target.Name} ({target.BusinessUnitName}) <- {picked.Name}");
                        continue;
                    }

                    if (add)
                    {
                        if (existing.Contains(row.Id))
                            log.AlreadyPresent.Add($"{target.Name} <- {row.Name}");
                        else
                            roleTargets.Add(row);
                    }
                    else
                    {
                        if (!existing.Contains(row.Id))
                            log.NotPresent.Add($"{target.Name} <- {row.Name}");
                        else
                            roleTargets.Add(row);
                    }
                }

                // Rows already in the wanted state need no platform call, but they're still work
                // this run accounted for - credit them or the bar stalls short of the total.
                unitsDone += rolesPerTarget.Count - roleTargets.Count;

                // One classic-BU warning and one error line per target, not per batch: the summary
                // counts targets ("detected for N team(s)"), and a target that can't hold roles at
                // all fails every one of its batches with the same message.
                var classicBuResolved = 0;
                var targetErrors = new List<string>();

                try
                {
                    foreach (var rows in InBatches(roleTargets, RoleBatchSize))
                    {
                        // An earlier batch's fallback may have written a role of this one.
                        var batch = rows.Where(r => existing.Contains(r.Id) != add).ToList();
                        if (batch.Count > 0) classicBuResolved += ApplyRoleBatch(target, batch, add, existing, byRootBu,
                            add && mode == ModernizedBuStatus.Unknown, log, targetErrors);
                        unitsDone += rows.Count;
                        Report();
                    }
                }
                catch (OutcomeUnknownException ex)
                {
                    AddError(targetErrors, ex.Message + " The rest of this row was left alone.");
                }

                if (classicBuResolved > 0)
                    log.ClassicBuDetected.Add(
                        $"{target.Name} ({target.BusinessUnitName}): matched {classicBuResolved} role(s) to the target's own business unit.");

                foreach (var message in targetErrors)
                    log.Errors.Add($"{target.Name}: {message}");
            }

            foreach (var target in targets)
            {
                currentTargetName = target.Name;
                var unitsBeforeTarget = unitsDone;
                // A target boundary always reports, throttle or not. Throttling these too would
                // starve any run whose targets are worth fewer than RoleBatchSize units each -
                // 9 teams x 1 role would sit at 0% with no ETA from start to finish, which is
                // worse than the per-target reporting this replaced.
                Report(force: true);

                ProcessTarget(target);

                // Whatever ProcessTarget managed to do - including bailing out early - the target's
                // units are all settled once it returns.
                unitsDone = unitsBeforeTarget + rolesPerTarget.Count;
                targetsDone++;
            }

            Report(force: true);
            return log;
        }

        /// <summary>
        /// The distinct role rows each target will be worked through: the selection exactly as
        /// picked, or - when "remove from all BUs" is on (<paramref name="byRootAll"/> non-null) -
        /// every BU copy sharing each selection's root role. Deduped, because two selected rows can
        /// widen onto the same copy (e.g. two BU copies of one logical role both selected).
        /// </summary>
        private static List<RoleItem> WidenSelection(
            IReadOnlyList<RoleItem> selectedRoles,
            Dictionary<Guid, List<RoleItem>> byRootAll)
        {
            var widened = new List<RoleItem>();
            var seen = new HashSet<Guid>();
            foreach (var role in selectedRoles)
            {
                var rows = byRootAll != null && byRootAll.TryGetValue(role.RootRoleId, out var copies)
                    ? (IReadOnlyList<RoleItem>)copies
                    : new[] { role };

                foreach (var row in rows)
                {
                    if (seen.Add(row.Id))
                        widened.Add(row);
                }
            }
            return widened;
        }

        /// <summary>Splits a list into consecutive batches of at most <paramref name="size"/> items.</summary>
        private static IEnumerable<List<T>> InBatches<T>(IReadOnlyList<T> items, int size)
        {
            for (var start = 0; start < items.Count; start += size)
            {
                var batch = new List<T>(Math.Min(size, items.Count - start));
                for (var i = start; i < start + size && i < items.Count; i++)
                    batch.Add(items[i]);
                yield return batch;
            }
        }

        /// <summary>
        /// (Dis)associates one batch of roles for one target. The platform refuses a batch as a whole,
        /// so a fault says nothing about the single role: each one is then tried alone. Returns how many
        /// roles the same-BU fallback resolved. Error messages are appended to
        /// <paramref name="targetErrors"/> (deduped) for the caller to report once per target rather
        /// than once per batch.
        /// </summary>
        private int ApplyRoleBatch(
            IAssignmentTarget target,
            List<RoleItem> batch,
            bool add,
            HashSet<Guid> existing,
            Dictionary<Guid, Dictionary<Guid, RoleItem>> byRootBu,
            bool mayFallBack,
            OperationLog log,
            List<string> targetErrors)
        {
            if (TryApply(target, batch, add, existing, log, out var batchError))
                return 0;

            var resolved = 0;
            foreach (var role in batch)
            {
                // Settled by the failed call after all, or by the fallback of a role before it.
                if (existing.Contains(role.Id) == add)
                    continue;

                var error = batchError;
                if (batch.Count > 1 && TryApply(target, new List<RoleItem> { role }, add, existing, log, out error))
                    continue;

                // A refused cross-BU role is how classic business units show when the mode could not
                // be read. A role that is the target's own copy already was refused for another reason,
                // such as a missing privilege.
                var ownCopy = mayFallBack ? CopyIn(byRootBu, role, target.BusinessUnitId) : null;
                if (mayFallBack && ownCopy == null)
                    log.NoRoleInBu.Add($"{target.Name} ({target.BusinessUnitName}) <- {role.Name}");
                if (ownCopy == null || ownCopy.Id == role.Id)
                {
                    AddError(targetErrors, error);
                    continue;
                }

                if (existing.Contains(ownCopy.Id))
                    log.AlreadyPresent.Add($"{target.Name} <- {ownCopy.Name}");
                else if (TryApply(target, new List<RoleItem> { ownCopy }, add, existing, log, out error))
                    resolved++;
                else
                    AddError(targetErrors, error);
            }
            return resolved;
        }

        private static void AddError(List<string> errors, string message)
        {
            if (!errors.Contains(message))
                errors.Add(message);
        }

        private static RoleItem CopyIn(Dictionary<Guid, Dictionary<Guid, RoleItem>> byRootBu, RoleItem role, Guid businessUnitId) =>
            byRootBu.TryGetValue(role.RootRoleId, out var copies) && copies.TryGetValue(businessUnitId, out var copy) ? copy : null;

        /// <summary>
        /// One platform call. A fault sent by Dataverse means it refused, and the call as a whole did
        /// nothing. Any other error, such as a timeout, only says that the answer got lost: the change
        /// may be saved, or still be on its way, so it counts only once the target's roles show it.
        /// </summary>
        private bool TryApply(IAssignmentTarget target, List<RoleItem> roles, bool add, HashSet<Guid> existing, OperationLog log, out string error)
        {
            bool refused;
            try
            {
                AssociateOrDisassociate(target, roles.Select(r => r.ToRef()), add);
                log.Changed += roles.Count;
                MarkApplied(existing, roles, add);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                refused = ex is FaultException<OrganizationServiceFault>;
            }

            HashSet<Guid> now;
            try
            {
                now = GetExistingRoleIds(target);
            }
            catch (Exception)
            {
                if (refused) return false;
                throw new OutcomeUnknownException(error + NotKnown);
            }

            // Reads leave out what the caller may not see, so after a refusal a missing role is no
            // proof that it is gone.
            if (refused && !add) return false;

            var done = roles.Count(r => now.Contains(r.Id) == add);
            if (!refused) log.Changed += done;
            existing.Clear();
            existing.UnionWith(now);
            if (done == roles.Count) return true;

            // Trying again now could add a second copy next to one that is saved late.
            if (!refused) throw new OutcomeUnknownException(error + NotKnown);
            return false;
        }

        private const string NotKnown = " It is not known whether this change was saved.";

        private sealed class OutcomeUnknownException : Exception
        {
            public OutcomeUnknownException(string message) : base(message) { }
        }

        /// <summary>
        /// Folds a successful (dis)association back into the target's known role set, so a later
        /// batch for the same target treats it as settled. Matters for the classic-BU fallback:
        /// two selected BU copies of one logical role resolve onto the same same-BU copy, and
        /// without this the second batch would re-attempt a row the first already applied.
        /// </summary>
        private static void MarkApplied(HashSet<Guid> existing, IEnumerable<RoleItem> roles, bool add)
        {
            foreach (var role in roles)
            {
                if (add)
                    existing.Add(role.Id);
                else
                    existing.Remove(role.Id);
            }
        }

        private void AssociateOrDisassociate(IAssignmentTarget target, IEnumerable<EntityReference> roleRefs, bool add)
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
