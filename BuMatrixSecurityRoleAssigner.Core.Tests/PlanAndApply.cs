using System;
using System.Collections.Generic;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    internal static class PlanAndApply
    {
        /// <summary>What the plugin does when the user confirms right away.</summary>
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
