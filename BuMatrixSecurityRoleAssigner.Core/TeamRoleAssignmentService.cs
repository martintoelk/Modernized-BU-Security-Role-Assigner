using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using BuMatrixSecurityRoleAssigner.Core.Entities;

namespace BuMatrixSecurityRoleAssigner.Core
{
    public class TeamRoleAssignmentService
    {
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
            query.Criteria.AddCondition(Team.Fields.TeamType, ConditionOperator.NotEqual, (int)team_type.Zugreifen);
            if (ignorePowerVirtualAgentTeams)
            {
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
            query.AddOrder(Team.Fields.TeamId, OrderType.Ascending);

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
            query.AddOrder(SystemUser.Fields.SystemUserId, OrderType.Ascending);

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
            query.AddOrder(Role.Fields.RoleId, OrderType.Ascending);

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
                        RootRoleId = root?.Id ?? r.Id
                    });
                }
                progress?.Invoke(list.Count);
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = ec.PagingCookie;
            }
            while (ec.MoreRecords);

            return list
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.BusinessUnitName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>The roles that every team and user holds directly.</summary>
        /// <param name="progress">Gets the running number of assignments.</param>
        public Dictionary<Guid, HashSet<Guid>> RetrieveHeld(Action<int> progress = null)
        {
            var held = new Dictionary<Guid, HashSet<Guid>>();
            var count = 0;
            void Read(string table, string key, string column) => ReadAll(table, key, new[] { column, Role.Fields.RoleId }, rows =>
            {
                foreach (var row in rows)
                {
                    var holder = row.GetAttributeValue<Guid>(column);
                    if (!held.TryGetValue(holder, out var roles)) held[holder] = roles = new HashSet<Guid>();
                    roles.Add(row.GetAttributeValue<Guid>(Role.Fields.RoleId));
                }
                progress?.Invoke(count += rows.Count);
            });
            Read(TeamRoles.EntityLogicalName, TeamRoles.Fields.TeamRoleId, TeamRoles.Fields.TeamId);
            Read(SystemUserRoles.EntityLogicalName, SystemUserRoles.Fields.SystemUserRoleId, SystemUserRoles.Fields.SystemUserId);
            return held;
        }

        /// <summary>How many people are in each team. Null if that can't be read.</summary>
        public Dictionary<Guid, int> RetrieveMemberCounts()
        {
            var members = new Dictionary<Guid, int>();
            try
            {
                ReadAll("teammembership", "teammembershipid", new[] { "teamid" }, rows =>
                {
                    foreach (var team in rows.Select(row => row.GetAttributeValue<Guid>("teamid")))
                        members[team] = members.TryGetValue(team, out var count) ? count + 1 : 1;
                });
                return members;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private const int RoleComponent = 20;

        /// <summary>
        /// Every visible solution but the Default Solution, with the roles in it. Null if that can't be read.
        /// </summary>
        public List<SolutionItem> RetrieveSolutions()
        {
            var solutions = new Dictionary<Guid, SolutionItem>();
            try
            {
                ReadAll("solution", "solutionid", new[] { "uniquename", "friendlyname", "ismanaged", "isvisible" }, rows =>
                {
                    foreach (var row in rows.Where(row => row.GetAttributeValue<bool>("isvisible") && row.GetAttributeValue<string>("uniquename") != "Default"))
                    {
                        var name = row.GetAttributeValue<string>("friendlyname");
                        solutions[row.Id] = new SolutionItem(row.Id, (string.IsNullOrWhiteSpace(name) ? row.GetAttributeValue<string>("uniquename") : name) + (row.GetAttributeValue<bool>("ismanaged") ? " (managed)" : ""));
                    }
                });
                ReadAll("solutioncomponent", "solutioncomponentid", new[] { "objectid", "solutionid" }, rows =>
                {
                    foreach (var row in rows)
                        if (row.GetAttributeValue<EntityReference>("solutionid") is EntityReference solution && solutions.TryGetValue(solution.Id, out var item))
                            item.Roles.Add(row.GetAttributeValue<Guid>("objectid"));
                }, new ConditionExpression("componenttype", ConditionOperator.Equal, RoleComponent));
                return solutions.Values.OrderBy(solution => solution.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Page by page.</summary>
        private void ReadAll(string table, string key, string[] columns, Action<IReadOnlyCollection<Entity>> add, ConditionExpression only = null)
        {
            var query = new QueryExpression(table) { ColumnSet = new ColumnSet(columns), PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 } };
            if (only != null) query.Criteria.AddCondition(only);
            query.AddOrder(key, OrderType.Ascending);
            EntityCollection page;
            do
            {
                page = _service.RetrieveMultiple(query);
                add(page.Entities);
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = page.PagingCookie;
            }
            while (page.MoreRecords);
        }

        /// <summary>
        /// Reads the undocumented <c>EnableOwnershipAcrossBusinessUnits</c> OrgDBOrgSetting from
        /// <c>organization.orgdborgsettings</c> to report whether the connected org has modernized (matrix)
        /// business units switched on. Decides which copy of a role <see cref="Plan"/> writes. Any failure gives
        /// <see cref="ModernizedBuStatus.Unknown"/>.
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
                if (string.IsNullOrWhiteSpace(xml))
                    return ModernizedBuStatus.Unknown;

                var value = XDocument.Parse(xml).Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "EnableOwnershipAcrossBusinessUnits")?.Value?.Trim();
                return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1"
                    ? ModernizedBuStatus.Yes
                    : ModernizedBuStatus.No;
            }
            catch (Exception)
            {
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
        /// Carries out a plan, and nothing that isn't in it. Skips what has settled itself since the plan was
        /// made.
        /// </summary>
        /// <param name="progress">
        /// Reported in role units, see <see cref="AssignRemoveProgress"/>, about once per <see
        /// cref="RoleBatchSize"/> units.
        /// </param>
        /// <param name="stop">
        /// Asked before each change. Once it says true, nothing more is sent, and the log says what was left.
        /// </param>
        public OperationLog Apply(AssignmentPlan plan, Action<AssignRemoveProgress> progress = null, Func<bool> stop = null) =>
            new AssignmentRun(this, plan ?? throw new ArgumentNullException(nameof(plan)), progress, stop).Execute();

        /// <summary>Gives first, then takes.</summary>
        /// <param name="progress">Counts both together.</param>
        public ChangeResult Apply(ChangePlan plan, Action<AssignRemoveProgress> progress = null, Func<bool> stop = null)
        {
            var total = plan.Give.Units + plan.Take.Units;
            var give = new AssignmentRun(this, plan.Give, p => progress?.Invoke(new AssignRemoveProgress(p.UnitsDone, total, p.TargetsDone, p.TotalTargets, p.CurrentTargetName)), stop).Execute();
            var take = new AssignmentRun(this, plan.Take, p => progress?.Invoke(new AssignRemoveProgress(plan.Give.Units + p.UnitsDone, total, p.TargetsDone, p.TotalTargets, p.CurrentTargetName)), stop,
                (target, role) => plan.IsMissing(target, role, give)).Execute();
            return new ChangeResult(give, take);
        }

        /// <summary>What these teams and users hold right now, one by one. Null after a stop.</summary>
        public Dictionary<Guid, HashSet<Guid>> ReadHeld(IReadOnlyCollection<IAssignmentTarget> targets, Action<int> progress = null, Func<bool> stop = null)
        {
            var held = new Dictionary<Guid, HashSet<Guid>>();
            foreach (var target in targets)
            {
                if (stop != null && stop()) return null;
                held[target.Id] = GetExistingRoleIds(target);
                progress?.Invoke(held.Count);
            }
            return held;
        }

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
