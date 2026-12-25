using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// Everything that Load reads, in the words of the screen. There every copy of a role is a row of its own, because its
    /// business unit decides whose data it opens. Only with classic business units a role is one row for all its copies: a team
    /// or user can only have the own one.
    /// </summary>
    public sealed class RoleData
    {
        private readonly Dictionary<Guid, RoleItem> _byId;
        private readonly RoleCopies _copies;
        private readonly Dictionary<string, RoleItem> _roleOf;
        private readonly Dictionary<string, IAssignmentTarget> _targetOf;
        private readonly Dictionary<string, string> _units;
        private readonly Dictionary<string, SolutionItem> _solutions;

        public RoleData(List<TeamItem> teams, List<UserItem> users, List<RoleItem> roles, ModernizedBuStatus mode,
            Dictionary<Guid, HashSet<Guid>> held, Dictionary<Guid, int> members, IReadOnlyList<SolutionItem> solutions = null)
        {
            Mode = mode;
            AllRoles = roles;
            Held = held;
            HasMembers = members != null;
            _copies = new RoleCopies(roles);
            _byId = roles.ToDictionary(role => role.Id);
            _roleOf = roles.GroupBy(KeyOf).ToDictionary(copies => copies.Key, copies => copies.FirstOrDefault(role => role.Id == role.RootRoleId) ?? copies.First());
            _targetOf = teams.Cast<IAssignmentTarget>().Concat(users).ToDictionary(target => target.Id.ToString());
            _units = roles.GroupBy(role => role.BusinessUnitId).ToDictionary(own => own.Key.ToString(), own => own.First().BusinessUnitName);
            Roles = _roleOf.OrderBy(pair => pair.Value.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(pair => pair.Value.BusinessUnitName, StringComparer.CurrentCultureIgnoreCase)
                .Select(pair => new Item(pair.Key, pair.Value.Name, "role") { From = IsClassic ? "" : pair.Value.BusinessUnitName }).ToList();
            Units = IsClassic ? new KeyValuePair<string, string>[0] : _units.OrderBy(unit => unit.Value, StringComparer.CurrentCultureIgnoreCase).ToArray();
            var roots = new HashSet<Guid>(roles.Select(role => role.RootRoleId));
            _solutions = (solutions ?? new SolutionItem[0]).Where(solution => solution.Roles.Overlaps(roots)).ToDictionary(solution => solution.Id.ToString());
            HasSolutions = solutions != null;
            Teams = teams.Select(team => new Item(team.Id.ToString(), team.Name, "team")
            {
                Group = team.BusinessUnitName, People = members == null ? (int?)null : members.TryGetValue(team.Id, out var count) ? count : 0
            }).ToList();
            Users = users.Select(user => new Item(user.Id.ToString(), user.Name, "user") { Group = user.BusinessUnitName, People = 1, Mark = user.IsDisabled ? "disabled" : "" }).ToList();
        }

        /// <summary>
        /// Whether changes planned on one still mean the same on the other. A role from another business unit is no plan any
        /// more once the environment has classic ones. The connection is the same, because a switch takes everything.
        /// </summary>
        public static bool IsSamePlan(RoleData left, RoleData right) => left.Mode == right.Mode;

        public ModernizedBuStatus Mode { get; }

        /// <summary>Every copy.</summary>
        public IReadOnlyList<RoleItem> AllRoles { get; }

        /// <summary>The ids of the copies that each team and user holds.</summary>
        public Dictionary<Guid, HashSet<Guid>> Held { get; }

        public bool HasMembers { get; }

        public IReadOnlyList<Item> Roles { get; }

        public IReadOnlyList<Item> Teams { get; }

        public IReadOnlyList<Item> Users { get; }

        /// <summary>Id and name of the business units to filter the roles by. None with classic ones.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Units { get; }

        /// <summary>False if they could not be read.</summary>
        public bool HasSolutions { get; }

        /// <summary>Id and name of the solutions to filter the roles by: those with a role in them.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Solutions => _solutions.Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value.Name)).ToArray();

        private bool IsClassic => Mode == ModernizedBuStatus.No;

        /// <summary>The row that a role is in.</summary>
        public string KeyOf(RoleItem role) => (IsClassic ? role.RootRoleId : role.Id).ToString();

        public IAssignmentTarget TargetOf(string whoId) => _targetOf[whoId];

        /// <summary>The role of a row in a business unit, or null.</summary>
        public RoleItem CopyOf(string key, string unitId)
        {
            var role = _roleOf[key];
            return IsClassic ? _copies.In(role, Guid.Parse(unitId)) : role.BusinessUnitId.ToString() == unitId ? role : null;
        }

        /// <summary>With the business unit, unless it goes without saying.</summary>
        public string NameOf(string key) => IsClassic || _roleOf[key].BusinessUnitName.Length == 0 ? _roleOf[key].Name : _roleOf[key].DisplayName;

        /// <summary>Whether the role of a row is from this business unit.</summary>
        public bool IsFrom(string key, string unitId) => _roleOf[key].BusinessUnitId.ToString() == unitId;

        /// <summary>Whether the role of a row is in this solution. All its copies are, or none.</summary>
        public bool IsIn(string key, string solutionId) => _solutions[solutionId].Roles.Contains(_roleOf[key].RootRoleId);

        internal RoleCopies Copies => _copies;

        public string UnitName(string unitId) => _units.TryGetValue(unitId, out var name) ? name : "";

        /// <summary>A copy is from its own business unit. With classic ones it always is the copy of the team or user.</summary>
        /// <param name="data">What is loaded at that moment.</param>
        public static Rules Rules(Func<RoleData> data) => new Rules
        {
            // "Same roles as..." of somebody in another business unit: their role from the own one is the own one here too.
            Alike = (who, model, key) => data().CopyFor(data().TargetOf(who.Id), data().TargetOf(model.Id), key),
            Fresh = (who, role) => new[] { (data().IsClassic ? data().TargetOf(who.Id).BusinessUnitId : data()._roleOf[role.Id].BusinessUnitId).ToString() }
        };

        private string CopyFor(IAssignmentTarget who, IAssignmentTarget model, string key)
        {
            var role = _roleOf[key];
            var own = IsClassic || role.BusinessUnitId != model.BusinessUnitId ? null : _copies.In(role, who.BusinessUnitId);
            return own == null ? key : KeyOf(own);
        }

        /// <summary>A role that is missing from the loaded list is left out. Nothing here can change it.</summary>
        public Rows ToRows()
        {
            var rows = new Rows();
            foreach (var pair in Held)
            {
                var row = new Row();
                foreach (var own in pair.Value.Where(_byId.ContainsKey).Select(id => _byId[id]).GroupBy(KeyOf))
                    row[own.Key] = own.Select(role => role.BusinessUnitId.ToString()).ToArray();
                rows[pair.Key.ToString()] = row;
            }
            return rows;
        }

        /// <summary>Whether somebody holds a role that is missing from the loaded list, such as one of a new business unit.</summary>
        internal bool HoldsUnknown(Guid targetId) => Held.TryGetValue(targetId, out var held) && held.Any(id => !_byId.ContainsKey(id));

        /// <summary>These were read again, or have just changed.</summary>
        public void Update(IReadOnlyDictionary<Guid, HashSet<Guid>> held)
        {
            foreach (var pair in held) Held[pair.Key] = pair.Value;
        }
    }
}
