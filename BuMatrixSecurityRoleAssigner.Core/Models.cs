using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Xrm.Sdk;
using BuMatrixSecurityRoleAssigner.Core.Entities;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// A row that can hold security-role assignments - a team or a user. A plan works
    /// against either, dispatching the entity/relationship names from the instance rather than
    /// having separate team/user code paths.
    /// </summary>
    public interface IAssignmentTarget
    {
        Guid Id { get; }
        string Name { get; }
        Guid BusinessUnitId { get; }
        string BusinessUnitName { get; }
        string EntityLogicalName { get; }
        string RelationshipSchemaName { get; }
    }

    /// <summary>A team row shown in the target list.</summary>
    public class TeamItem : IAssignmentTarget
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }   // formatted label: Owner / Access / AAD Security Group / AAD Office Group

        public string EntityLogicalName => Entities.Team.EntityLogicalName;
        public string RelationshipSchemaName => Entities.Team.Fields.teamroles_association;
    }

    /// <summary>A user row shown in the target list, in Users mode.</summary>
    public class UserItem : IAssignmentTarget
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public bool IsDisabled { get; set; }

        public string EntityLogicalName => Entities.SystemUser.EntityLogicalName;
        public string RelationshipSchemaName => Entities.SystemUser.Fields.systemuserroles_association;
    }

    /// <summary>A security role row shown in the right list.</summary>
    public class RoleItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }

        /// <summary>
        /// Id of the role in the ROOT business unit. All BU copies of the same logical
        /// role share this value (via parentrootroleid), so it is the key we use to find
        /// "the same role, but in the team's BU".
        /// </summary>
        public Guid RootRoleId { get; set; }

        /// <summary>The name alone doesn't say which copy is meant.</summary>
        public string DisplayName => $"{Name} ({BusinessUnitName})";

        public EntityReference ToRef() => new EntityReference(Role.EntityLogicalName, Id);
    }

    /// <summary>A solution, and which roles are in it.</summary>
    public sealed class SolutionItem
    {
        public SolutionItem(Guid id, string name)
        {
            Id = id;
            Name = name;
        }

        public Guid Id { get; }

        public string Name { get; }

        /// <summary>By <see cref="RoleItem.RootRoleId"/>: a solution holds that copy of a role.</summary>
        public HashSet<Guid> Roles { get; } = new HashSet<Guid>();
    }

    /// <summary>
    /// Whether the connected org has modernized (matrix) business units switched on, per the
    /// undocumented <c>EnableOwnershipAcrossBusinessUnits</c> OrgDBOrgSetting, read by
    /// <see cref="TeamRoleAssignmentService.GetModernizedBuStatus"/>. Decides which copy of a role
    /// <see cref="TeamRoleAssignmentService.Plan"/> means.
    /// </summary>
    public enum ModernizedBuStatus
    {
        /// <summary>The read failed (privilege, throttling, or an unparsable blob) or returned no row or no value.</summary>
        Unknown,
        /// <summary><c>EnableOwnershipAcrossBusinessUnits</c> is absent or not "true".</summary>
        No,
        /// <summary><c>EnableOwnershipAcrossBusinessUnits</c> is present and "true".</summary>
        Yes
    }

    /// <summary>
    /// Reported by <see cref="TeamRoleAssignmentService.Apply"/> as a run proceeds, so
    /// the caller (background thread) can show overall progress and estimate time remaining
    /// without this layer knowing anything about wall-clock time or UI - it just reports counts.
    /// <para>
    /// Progress is counted in <em>role units</em> - one per (target, role) pair the run will
    /// attempt, after the "remove from all BUs" widening - rather than in targets. Counting
    /// targets makes the bar jump in whole-target steps: 3 teams x 40 roles would only ever read
    /// 0%, 33%, 66%, and no ETA at all until the first team finished. Role units move the bar
    /// (and the ETA derived from it) inside a target too.
    /// </para>
    /// <para>
    /// Within a target, reports are throttled to roughly one per
    /// <see cref="TeamRoleAssignmentService.RoleBatchSize"/> units. Every target boundary reports
    /// regardless, so a run of one role across many targets still moves; the opening report is at
    /// 0 and the closing one always lands on <see cref="TotalUnits"/>, so a caller showing a
    /// percentage both starts at 0% and finishes at 100%.
    /// </para>
    /// </summary>
    public readonly struct AssignRemoveProgress
    {
        public AssignRemoveProgress(int unitsDone, int totalUnits, int targetsDone, int totalTargets, string currentTargetName)
        {
            UnitsDone = unitsDone;
            TotalUnits = totalUnits;
            TargetsDone = targetsDone;
            TotalTargets = totalTargets;
            CurrentTargetName = currentTargetName;
        }

        /// <summary>
        /// Role units settled so far - (dis)associated, or skipped because they were already in
        /// the wanted state. Skips count too, so this always ends on <see cref="TotalUnits"/>.
        /// </summary>
        public int UnitsDone { get; }

        /// <summary>Total role units this run will settle: targets x (widened) selected roles.</summary>
        public int TotalUnits { get; }

        /// <summary>
        /// Number of targets fully processed before the current one (0-based progress) - so the
        /// target being worked on is the (TargetsDone + 1)th. The one exception is the closing
        /// report, which fires after the last target finished and therefore carries
        /// TargetsDone == <see cref="TotalTargets"/>; clamp before rendering "target N of M".
        /// </summary>
        public int TargetsDone { get; }

        /// <summary>Total number of targets in this run.</summary>
        public int TotalTargets { get; }

        /// <summary>
        /// Name of the target now being processed (the (TargetsDone + 1)th of TotalTargets); on
        /// the closing report, the last target of the run.
        /// </summary>
        public string CurrentTargetName { get; }
    }

    /// <summary>What happened during a run, for the result dialog.</summary>
    public class OperationLog
    {
        public bool Add;

        /// <summary>How many changes the user confirmed.</summary>
        public int Confirmed;

        public int Changed;

        /// <summary>Changes that were refused or could not be tried, explained in <see cref="Errors"/>.</summary>
        public int Failed;

        /// <summary>Changes whose answer got lost, listed in <see cref="NotKnown"/>.</summary>
        public int Unknown;

        /// <summary>Changes left out after a stop or a lost answer, listed in <see cref="LeftAlone"/>.</summary>
        public int NotTried;

        /// <summary>Changes that turned out not to be needed, listed in <see cref="FoundThere"/> or <see cref="ClassicBuDetected"/>.</summary>
        public int Covered;

        /// <summary>Checked roles that needed no change, also those that others changed in the meantime.</summary>
        public int Skipped;

        public readonly List<string> Done = new List<string>();
        public readonly List<string> AlreadyPresent = new List<string>();
        public readonly List<string> NotPresent = new List<string>();
        public readonly List<string> NoRoleInBu = new List<string>();
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> NotKnown = new List<string>();
        public readonly List<string> LeftAlone = new List<string>();

        /// <summary>Not taken away, because the same role from another business unit was not given. Also in <see cref="NotTried"/>.</summary>
        public readonly List<string> HeldBack = new List<string>();

        /// <summary>What each target holds now, as far as the run knows.</summary>
        public readonly Dictionary<Guid, HashSet<Guid>> Held = new Dictionary<Guid, HashSet<Guid>>();

        /// <summary>Roles that the target got as the copy of its own business unit instead.</summary>
        public readonly List<(Guid Target, RoleItem Role)> Replaced = new List<(Guid, RoleItem)>();

        /// <summary>Refused, but assigned when read again.</summary>
        public readonly List<string> FoundThere = new List<string>();

        /// <summary>
        /// Filled when Dataverse refused the exact role and the target has the copy of its own business
        /// unit instead, so that it is never a silent switch.
        /// </summary>
        public readonly List<string> ClassicBuDetected = new List<string>();

        /// <summary>Disabled users who were given a role. Allowed, but never a silent side effect.</summary>
        public readonly List<string> DisabledUserWarnings = new List<string>();

        public string Title =>
            Errors.Count > 0 ? "Finished with errors"
            : NotKnown.Count > 0 ? "Not known whether everything was saved"
            : NotTried > 0 ? "Stopped"
            : "Finished";

        public string Headline =>
            $"{(Add ? "Added" : "Removed")} {Changed:N0} of {AssignmentPlan.Count(Confirmed, "role assignment")}.";

        /// <summary>What needs attention first. The counts add up to <see cref="Confirmed"/>.</summary>
        public string Summary()
        {
            var sb = new StringBuilder();
            void Section(string title, ICollection<string> lines)
            {
                if (lines.Count == 0) return;
                sb.AppendLine(title);
                foreach (var line in lines)
                    sb.AppendLine("  - " + line);
                sb.AppendLine();
            }

            Section(Failed > 0 ? $"Failed: {Failed}" : "Could not be read and were skipped:", Errors);
            Section($"Not known whether saved: {Unknown}. Click Load / Refresh to see what is still open.", NotKnown);
            Section("Not tried:", LeftAlone);
            Section("Not taken away, because the same role from the other business unit could not be given:", HeldBack);
            Section("Dataverse refused roles of another business unit. The copy in the target's own business unit is assigned instead:", ClassicBuDetected);
            Section($"Already there when Dataverse was asked to add them, from this run or from someone else: {FoundThere.Count}", FoundThere);
            Section("No copy of the role in the target's business unit:", NoRoleInBu);
            Section("These users have been given roles although they are disabled:", DisabledUserWarnings);
            Section($"{(Add ? "Added" : "Removed")}: {Changed}", Done);

            if (Skipped > 0) sb.AppendLine($"Skipped: {Skipped} {(Add ? "already assigned" : "not assigned")}.");
            return sb.ToString().TrimEnd();
        }
    }
}
