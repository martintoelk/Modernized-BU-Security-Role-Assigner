using System;
using System.Collections.Generic;
using System.Linq;

namespace BuMatrixSecurityRoleAssigner.Core
{
    public enum PlannedEffect
    {
        Change,
        /// <summary>Already assigned on add, not assigned on remove.</summary>
        AlreadyDone,
        /// <summary>Classic business units only: the target's business unit has no copy of the role.</summary>
        NoCopy
    }

    /// <summary>One role copy for one target.</summary>
    public sealed class PlannedRole
    {
        public PlannedRole(RoleItem role, PlannedEffect effect)
        {
            Role = role;
            Effect = effect;
        }

        public RoleItem Role { get; }

        public PlannedEffect Effect { get; }
    }

    public sealed class PlannedTarget
    {
        public PlannedTarget(IAssignmentTarget target, List<PlannedRole> roles, string readError = null)
        {
            Target = target;
            Roles = roles;
            ReadError = readError;
        }

        public IAssignmentTarget Target { get; }

        /// <summary>Without effect if <see cref="ReadError"/> is set.</summary>
        public IReadOnlyList<PlannedRole> Roles { get; }

        /// <summary>Why the current roles could not be read. Nothing is done for this target then.</summary>
        public string ReadError { get; }

        public IEnumerable<PlannedRole> Changes =>
            ReadError != null ? Enumerable.Empty<PlannedRole>() : Roles.Where(r => r.Effect == PlannedEffect.Change);
    }

    /// <summary>Finds the copies that one logical role has in the business units.</summary>
    internal sealed class RoleCopies
    {
        private readonly ILookup<Guid, RoleItem> _byRootRole;

        public RoleCopies(IEnumerable<RoleItem> allRoles) => _byRootRole = allRoles.ToLookup(r => r.RootRoleId);

        public IEnumerable<RoleItem> Of(RoleItem role) => _byRootRole[role.RootRoleId];

        /// <summary>The copy in this business unit, or null.</summary>
        public RoleItem In(RoleItem role, Guid businessUnitId) => Of(role).FirstOrDefault(r => r.BusinessUnitId == businessUnitId);
    }

    /// <summary>
    /// What one run gives or takes, as a part of a <see cref="ChangePlan"/>. The user confirms that, and
    /// <see cref="AssignmentRun"/> does nothing that isn't in it.
    /// </summary>
    public sealed class AssignmentPlan
    {
        private readonly RoleCopies _copies;

        internal AssignmentPlan(bool add, ModernizedBuStatus mode, IReadOnlyList<PlannedTarget> targets, RoleCopies copies)
        {
            Add = add;
            Mode = mode;
            Targets = targets;
            _copies = copies;
            Changes = targets.Sum(t => t.Changes.Count());
        }

        public bool Add { get; }

        public ModernizedBuStatus Mode { get; }

        public IReadOnlyList<PlannedTarget> Targets { get; }

        /// <summary>How many role assignments would be added or removed.</summary>
        public int Changes { get; }

        /// <summary>What a run counts, see <see cref="AssignRemoveProgress"/>.</summary>
        internal int Units => Targets.Sum(t => t.Roles.Count);

        /// <summary>The copy of a role in a business unit, or null.</summary>
        internal RoleItem CopyIn(RoleItem role, Guid businessUnitId) => _copies.In(role, businessUnitId);

        /// <summary>How many roles need no change on a target.</summary>
        internal static int Skipped(PlannedTarget target) =>
            target.ReadError != null ? 0 : target.Roles.Count(r => r.Effect == PlannedEffect.AlreadyDone);

        internal static string Line(IAssignmentTarget target, RoleItem role, bool add) =>
            $"{target.Name} {(add ? "+" : "\u2212")} {role.DisplayName}";

        internal static string Count(int count, string one, string many = null) =>
            $"{count:N0} {(count == 1 ? one : many ?? one + "s")}";
    }
}
