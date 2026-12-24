using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// Everything that Load reads, in the words of the screen. There a role is one row for all its copies, and the business
    /// units are the parts that a team or user has it from.
    /// </summary>
    public sealed class RoleData
    {
        private readonly Dictionary<Guid, RoleItem> _byId;
        private readonly RoleCopies _copies;
        private readonly Dictionary<string, RoleItem> _roleOf;
        private readonly Dictionary<string, IAssignmentTarget> _targetOf;
        private readonly Dictionary<string, string> _units;

        public RoleData(List<TeamItem> teams, List<UserItem> users, List<RoleItem> roles, ModernizedBuStatus mode,
            Dictionary<Guid, HashSet<Guid>> held, Dictionary<Guid, int> members)
        {
            Mode = mode;
            AllRoles = roles;
            Held = held;
            HasMembers = members != null;
            _copies = new RoleCopies(roles);
            _byId = roles.ToDictionary(role => role.Id);
            _roleOf = roles.GroupBy(role => role.RootRoleId).ToDictionary(copies => copies.Key.ToString(), copies => copies.FirstOrDefault(role => role.Id == copies.Key) ?? copies.First());
            _targetOf = teams.Cast<IAssignmentTarget>().Concat(users).ToDictionary(target => target.Id.ToString());
            _units = roles.GroupBy(role => role.BusinessUnitId).ToDictionary(own => own.Key.ToString(), own => own.First().BusinessUnitName);
            Roles = _roleOf.OrderBy(pair => pair.Value.Name, StringComparer.CurrentCultureIgnoreCase).Select(pair => new Item(pair.Key, pair.Value.Name, "role")).ToList();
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

        /// <summary>The business units that roles were sent from by another tool, by role.</summary>
        public IReadOnlyDictionary<string, string[]> SentFrom { get; set; } = new Dictionary<string, string[]>();

        public IAssignmentTarget TargetOf(string whoId) => _targetOf[whoId];

        /// <summary>The copy of a role in a business unit, or null.</summary>
        public RoleItem CopyOf(string roleId, string unitId) => _copies.In(_roleOf[roleId], Guid.Parse(unitId));

        /// <summary>Any copy, for its name.</summary>
        public RoleItem RoleOf(string roleId) => _roleOf[roleId];

        internal RoleCopies Copies => _copies;

        public string UnitName(string unitId) => _units.TryGetValue(unitId, out var name) ? name : "";

        public IEnumerable<KeyValuePair<string, string>> UnitsOf(Item role) =>
            _copies.Of(_roleOf[role.Id]).Select(copy => new KeyValuePair<string, string>(copy.BusinessUnitId.ToString(), copy.BusinessUnitName));

        /// <summary>
        /// A role that somebody doesn't have comes from their own business unit, unless another tool has sent it from a certain
        /// one. With classic business units nothing else is possible.
        /// </summary>
        /// <param name="data">What is loaded at that moment.</param>
        public static Rules Rules(Func<RoleData> data) => new Rules
        {
            Fresh = (who, role) => data().Own(who, role),
            Tick = (row, saved, role, isOn, who) =>
                !isOn ? row.With(role.Id, null)
                : row.ContainsKey(role.Id) ? row
                : row.With(role.Id, saved.PartsOf(role.Id) ?? data().Sent(role) ?? data().Own(who, role))
        };

        private string[] Sent(Item role) => Mode != ModernizedBuStatus.No && SentFrom.TryGetValue(role.Id, out var sent) ? sent : null;

        private string[] Own(Item who, Item role)
        {
            var own = TargetOf(who.Id).BusinessUnitId;
            if (Mode == ModernizedBuStatus.No) return new[] { own.ToString() };
            return new[] { (_copies.In(_roleOf[role.Id], own) ?? _copies.Of(_roleOf[role.Id]).First()).BusinessUnitId.ToString() };
        }

        /// <summary>A role that is missing from the loaded list is left out. Nothing here can change it.</summary>
        public Rows ToRows()
        {
            var rows = new Rows();
            foreach (var pair in Held)
            {
                var row = new Row();
                foreach (var own in pair.Value.Where(_byId.ContainsKey).Select(id => _byId[id]).GroupBy(role => role.RootRoleId))
                    row[own.Key.ToString()] = own.Select(role => role.BusinessUnitId.ToString()).ToArray();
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
