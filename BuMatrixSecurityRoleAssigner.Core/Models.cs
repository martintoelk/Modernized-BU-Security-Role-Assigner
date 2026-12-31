using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Xrm.Sdk;
using BuMatrixSecurityRoleAssigner.Core.Entities;

namespace BuMatrixSecurityRoleAssigner.Core
{
    public interface IAssignmentTarget
    {
        Guid Id { get; }
        string Name { get; }
        Guid BusinessUnitId { get; }
        string BusinessUnitName { get; }
        string EntityLogicalName { get; }
        string RelationshipSchemaName { get; }
    }

    public class TeamItem : IAssignmentTarget
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }
        public string TeamType { get; set; }

        public string EntityLogicalName => Entities.Team.EntityLogicalName;
        public string RelationshipSchemaName => Entities.Team.Fields.teamroles_association;
    }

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

    public class RoleItem
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public Guid BusinessUnitId { get; set; }
        public string BusinessUnitName { get; set; }

        public Guid RootRoleId { get; set; }

        public string DisplayName => $"{Name} ({BusinessUnitName})";

        public EntityReference ToRef() => new EntityReference(Role.EntityLogicalName, Id);
    }

    public sealed class SolutionItem
    {
        public SolutionItem(Guid id, string name)
        {
            Id = id;
            Name = name;
        }

        public Guid Id { get; }

        public string Name { get; }

        public HashSet<Guid> Roles { get; } = new HashSet<Guid>();
    }

    public enum ModernizedBuStatus
    {
        Unknown,
        No,
        Yes
    }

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

        public int UnitsDone { get; }

        public int TotalUnits { get; }

        public int TargetsDone { get; }

        public int TotalTargets { get; }

        public string CurrentTargetName { get; }
    }

    public class OperationLog
    {
        public bool Add;

        public int Confirmed;

        public int Changed;

        public int Failed;

        public int Unknown;

        public int NotTried;

        public int Covered;

        public int Skipped;

        public readonly List<string> Done = new List<string>();
        public readonly List<string> AlreadyPresent = new List<string>();
        public readonly List<string> NotPresent = new List<string>();
        public readonly List<string> NoRoleInBu = new List<string>();
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> NotKnown = new List<string>();
        public readonly List<string> LeftAlone = new List<string>();

        public readonly List<string> HeldBack = new List<string>();

        public readonly Dictionary<Guid, HashSet<Guid>> Held = new Dictionary<Guid, HashSet<Guid>>();

        public readonly List<(Guid Target, RoleItem Role)> Replaced = new List<(Guid, RoleItem)>();

        public readonly List<string> FoundThere = new List<string>();

        public readonly List<string> ClassicBuDetected = new List<string>();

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
