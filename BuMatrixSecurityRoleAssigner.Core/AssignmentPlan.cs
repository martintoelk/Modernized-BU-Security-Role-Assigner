using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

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
        public PlannedRole(RoleItem role, PlannedEffect effect, bool isUnchecked)
        {
            Role = role;
            Effect = effect;
            IsUnchecked = isUnchecked;
        }

        public RoleItem Role { get; }

        public PlannedEffect Effect { get; }

        /// <summary>A copy the user did not check, included because copies from other business units go too.</summary>
        public bool IsUnchecked { get; }
    }

    public sealed class PlannedTarget
    {
        public PlannedTarget(IAssignmentTarget target, List<PlannedRole> roles, string readError = null, bool mayHoldMoreCopies = false)
        {
            MayHoldMoreCopies = mayHoldMoreCopies;
            Target = target;
            Roles = roles;
            ReadError = readError;
        }

        public IAssignmentTarget Target { get; }

        /// <summary>
        /// Every checked role, and every other copy that a removal takes along. Without effect if <see cref="ReadError"/> is set.
        /// </summary>
        public IReadOnlyList<PlannedRole> Roles { get; }

        /// <summary>Why the current roles could not be read. Nothing is done for this target then.</summary>
        public string ReadError { get; }

        /// <summary>
        /// Every copy should go, but the target also holds a role that isn't in the loaded list, such as one of a
        /// business unit created since. It could be one more copy, and it stays.
        /// </summary>
        public bool MayHoldMoreCopies { get; }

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
    /// What a run would do, from <see cref="TeamRoleAssignmentService.Plan"/>. The user confirms this, and
    /// <see cref="TeamRoleAssignmentService.Apply"/> does nothing that isn't in it.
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

        /// <summary>The copy of a role in a business unit, or null.</summary>
        internal RoleItem CopyIn(RoleItem role, Guid businessUnitId) => _copies.In(role, businessUnitId);

        /// <summary>How many checked roles need no change on a target.</summary>
        internal static int Skipped(PlannedTarget target) =>
            target.ReadError != null ? 0 : target.Roles.Count(r => r.Effect == PlannedEffect.AlreadyDone);

        /// <param name="noun">What the targets are: "team" or "user".</param>
        public string Question(string noun) =>
            $"{(Add ? "Add" : "Remove")} {Count(Changes, "role assignment")} {(Add ? "to" : "from")} " +
            $"{Count(Targets.Count(t => t.Changes.Any()), noun)}?";

        /// <summary>What reaches further than it may look.</summary>
        /// <param name="noun">What the targets are: "team" or "user".</param>
        public List<string> Warnings(string noun)
        {
            var warnings = new List<string>();
            if (Unreadable > 0)
                warnings.Add($"{Count(Unreadable, $"{noun} is", $"{noun}s are")} skipped, because {(Unreadable == 1 ? "its" : "their")} current roles could not be read.");
            if (!Add && Mode == ModernizedBuStatus.No && Targets.Any(t => t.Changes.GroupBy(c => c.Role.RootRoleId).Any(copies => copies.Count() > 1)))
                warnings.Add("Business units are classic here, so every business-unit copy of the checked roles is removed.");
            var uncheckedCopies = Targets.Sum(t => t.Changes.Count(c => c.IsUnchecked));
            if (uncheckedCopies > 0)
                warnings.Add($"This also removes {Count(uncheckedCopies, "copy", "copies")} from other business units that you did not check. " +
                             "They are marked in the list.");
            if (Targets.Any(t => t.MayHoldMoreCopies)) warnings.Add(MoreCopies());

            var disabled = Targets.Count(t => t.Target is UserItem { IsDisabled: true } && t.Changes.Any());
            if (Add && disabled > 0)
                warnings.Add($"{Count(disabled, "of these users is", "of these users are")} disabled.");
            return warnings;
        }

        private int Unreadable => Targets.Count(t => t.ReadError != null);

        /// <summary>Title and text if there is no change to confirm. Roles that could not be read don't count as "nothing to do".</summary>
        public string NothingTitle =>
            Unreadable == 0 ? "Nothing to change"
            : Unreadable == Targets.Count ? "Could not read the current roles"
            : "Could not read all current roles";

        public string NothingHeadline(string noun)
        {
            var nothing = $"here is nothing to {(Add ? "add" : "remove")}";
            return Unreadable == 0 ? $"T{nothing}."
                : Unreadable == Targets.Count ? $"Nothing was changed. The current roles of {Count(Unreadable, noun)} could not be read."
                : $"Nothing was changed. The current roles of {Unreadable:N0} of {Count(Targets.Count, noun)} could not be read, and t{nothing} " +
                  $"{(Add ? "to" : "from")} the rest.";
        }

        private string MoreCopies()
        {
            const int named = 5;
            var names = Targets.Where(t => t.MayHoldMoreCopies).Select(t => t.Target.Name).ToList();
            return $"These hold a role that is not in the loaded list, which could be one more copy: {string.Join(", ", names.Take(named))}" +
                   (names.Count > named ? $" and {names.Count - named:N0} more" : "") +
                   ". It stays. Click \"Load / Refresh\" to find it, unless your privileges hide it.";
        }

        /// <summary>Whether a checked target or role has a part in a change. For a role that can also be another copy of it.</summary>
        private Func<object, bool> TakesPart()
        {
            var targets = new HashSet<Guid>(Targets.Where(t => t.Changes.Any()).Select(t => t.Target.Id));
            var changes = Targets.SelectMany(t => t.Changes).ToList();
            var roles = new HashSet<Guid>(changes.Select(c => c.Role.Id));
            var rootRoles = new HashSet<Guid>(changes.Where(c => c.IsUnchecked || Mode == ModernizedBuStatus.No).Select(c => c.Role.RootRoleId));
            return row => row is RoleItem role ? roles.Contains(role.Id) || rootRoles.Contains(role.RootRoleId)
                : targets.Contains(((IAssignmentTarget)row).Id);
        }

        /// <param name="hidden">Checked targets and roles that the search hides. Only those that take part are counted.</param>
        public string Details(string noun, IReadOnlyCollection<object> hidden = null)
        {
            var hiddenRows = hidden?.Count(TakesPart()) ?? 0;
            var text = new StringBuilder();
            var done = Targets.Sum(Skipped);
            if (done > 0)
                text.AppendLine(Add ? $"Skipped: {done} already assigned." : $"Skipped: {done} not assigned.");
            var noCopy = Targets.Where(t => t.ReadError == null).SelectMany(t => t.Roles).Count(r => r.Effect == PlannedEffect.NoCopy);
            if (noCopy > 0)
                text.AppendLine($"Skipped: {noCopy}, because the {noun}'s business unit has no copy of the role.");
            if (hiddenRows > 0)
                text.AppendLine($"{Count(hiddenRows, "checked row is", "checked rows are")} hidden by the search and included.");
            if (Add && Mode == ModernizedBuStatus.Unknown && Changes > 0)
                text.AppendLine("It could not be read whether this environment uses modernized business units. If Dataverse refuses a role because of its business unit, " +
                                $"its copy in the {noun}'s own business unit is added instead.");
            if (Changes > 0)
                text.AppendLine("There is no undo.");
            else if (Targets.Any(t => t.MayHoldMoreCopies))
                text.AppendLine(MoreCopies());

            foreach (var target in Targets.Where(t => t.ReadError != null))
                text.AppendLine($"{target.Target.Name} is skipped, because its roles could not be read: {target.ReadError}");

            if (Changes > 0)
            {
                text.AppendLine().AppendLine("Changes:");
                foreach (var target in Targets)
                foreach (var change in target.Changes)
                    text.AppendLine(Line(target.Target, change.Role, Add) + (change.IsUnchecked ? "   (not checked)" : ""));
            }
            return text.ToString().TrimEnd();
        }

        internal static string Line(IAssignmentTarget target, RoleItem role, bool add) =>
            $"{target.Name} {(add ? "+" : "\u2212")} {role.DisplayName}";

        internal static string Count(int count, string one, string many = null) =>
            $"{count:N0} {(count == 1 ? one : many ?? one + "s")}";
    }
}
