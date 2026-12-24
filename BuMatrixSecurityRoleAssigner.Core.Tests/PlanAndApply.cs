using System;
using System.Collections.Generic;
using System.Linq;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    internal static class PlanAndApply
    {
        /// <summary>
        /// Picks roles and targets for a run, without changing anything. The tool itself plans from ticks: <see cref="ChangePlan"/>.
        /// Targets are teams or users, not mixed. Which copy of a role is meant depends on <paramref name="mode"/>:
        /// <list type="bullet">
        /// <item>Yes (modernized): exactly the copy selected. Never another one.</item>
        /// <item>No (classic): the list shows one row per role, so a row stands for the role in every
        /// business unit. Add means the copy in the target's own business unit, remove means every copy.</item>
        /// <item>Unknown: exactly the copy selected. Only if Dataverse refuses that very role on add because
        /// of its business unit,
        /// the run tries the target's own copy and says so (<see cref="OperationLog.ClassicBuDetected"/>).</item>
        /// </list>
        /// </summary>
        /// <param name="allRoles">Every role, not just the selection.</param>
        /// <param name="removeFromAllBus">
        /// Remove only, off by default: also remove the copies of each selected role from other business units.
        /// </param>
        /// <param name="progress">Gets the number of targets read so far.</param>
        /// <param name="stop">Asked before each read. Null is returned once it says true.</param>
        public static AssignmentPlan Plan(
            this TeamRoleAssignmentService service,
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
            var rows = (everyCopy ? selectedRoles.SelectMany(copies.Of) : selectedRoles)
                .GroupBy(r => r.Id).Select(g => g.First()).ToList();
            // With classic business units a row stands for the role in every business unit.
            var checkedRows = selectedRoles.GroupBy(r => classic ? r.RootRoleId : r.Id).Select(g => g.First()).ToList();

            PlannedRole PlanAdd(IAssignmentTarget target, RoleItem row, HashSet<Guid> existing)
            {
                var role = classic ? copies.In(row, target.BusinessUnitId) : row;
                return role == null
                    ? new PlannedRole(row, PlannedEffect.NoCopy)
                    : new PlannedRole(role, existing.Contains(role.Id) ? PlannedEffect.AlreadyDone : PlannedEffect.Change);
            }

            // Only copies that are there matter. With hundreds of business units the others would swamp the
            // count and the memory. A checked row that finds nothing to remove is mentioned once.
            List<PlannedRole> PlanRemove(HashSet<Guid> existing)
            {
                var changes = rows.Where(r => existing.Contains(r.Id))
                    .Select(r => new PlannedRole(r, PlannedEffect.Change)).ToList();
                var changingRoots = new HashSet<Guid>(changes.Select(c => c.Role.RootRoleId));
                return changes.Concat(checkedRows
                        .Where(r => classic ? !changingRoots.Contains(r.RootRoleId) : !existing.Contains(r.Id))
                        .Select(r => new PlannedRole(r, PlannedEffect.AlreadyDone)))
                    .ToList();
            }

            var planned = new List<PlannedTarget>();
            foreach (var target in targets)
            {
                if (stop != null && stop()) return null;
                try
                {
                    var existing = service.GetExistingRoleIds(target);
                    planned.Add(new PlannedTarget(target, !add
                        ? PlanRemove(existing)
                        : rows.Select(row => PlanAdd(target, row, existing)).GroupBy(r => r.Role.Id).Select(g => g.First()).ToList()));
                }
                catch (Exception ex)
                {
                    planned.Add(new PlannedTarget(target, checkedRows.Select(r => new PlannedRole(r, PlannedEffect.AlreadyDone)).ToList(), ex.Message));
                }
                progress?.Invoke(planned.Count);
            }
            return new AssignmentPlan(add, mode, planned, copies);
        }

        /// <summary>Plans and carries it out.</summary>
        public static OperationLog AssignOrRemove(
            this TeamRoleAssignmentService service,
            IReadOnlyList<IAssignmentTarget> targets,
            IReadOnlyList<RoleItem> selectedRoles,
            IReadOnlyList<RoleItem> allRoles,
            bool add,
            bool removeFromAllBus = false,
            Action<AssignRemoveProgress> progress = null,
            ModernizedBuStatus mode = ModernizedBuStatus.Unknown) =>
            service.Apply(service.Plan(targets, selectedRoles, allRoles, add, removeFromAllBus, mode), progress);
    }
}
