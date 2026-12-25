using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AddonMirror;
using Text = AddonMirror.Text;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// The writes behind the ticks, and what the user is asked before them. Made from what everybody was just read to hold,
    /// so nothing in it has settled itself.
    /// </summary>
    public sealed class ChangePlan
    {
        private readonly RoleData _data;
        private readonly Draft _draft;
        private readonly List<IGrouping<Item, Change>> _byWho;
        private readonly List<string> _withoutCopy = new List<string>();

        public ChangePlan(RoleData data, Draft draft, IReadOnlyList<Change> changes)
        {
            _data = data;
            _draft = draft;
            var possible = new List<Change>();
            foreach (var change in changes)
            {
                if (data.CopyOf(change.WhatId, change.Part) != null) possible.Add(change);
                else _withoutCopy.Add($"{change.Who.Name} + {data.NameOf(change.WhatId)}");
            }
            _byWho = possible.GroupBy(change => change.Who).ToList();
            Give = PlanOf(isAdded: true);
            Take = PlanOf(isAdded: false);
        }

        private AssignmentPlan PlanOf(bool isAdded) => new AssignmentPlan(isAdded, _data.Mode,
            _byWho.Select(own => new PlannedTarget(_data.TargetOf(own.Key.Id), own.Where(change => change.IsAdded == isAdded).Select(change => new PlannedRole(RoleOf(change), PlannedEffect.Change)).ToList()))
                .Where(target => target.Roles.Count > 0).ToList(), _data.Copies);

        internal AssignmentPlan Give { get; }

        internal AssignmentPlan Take { get; }

        public int Changes => Give.Changes + Take.Changes;

        private RoleItem RoleOf(Change change) => _data.CopyOf(change.WhatId, change.Part);

        /// <summary>Whether the same role should have been given from another business unit, but wasn't. Then it would be gone.</summary>
        internal bool IsMissing(IAssignmentTarget target, RoleItem role, OperationLog give) =>
            Give.Targets.Where(planned => planned.Target.Id == target.Id).SelectMany(planned => planned.Changes)
                .Any(change => change.Role.RootRoleId == role.RootRoleId && !(give.Held.TryGetValue(target.Id, out var held) && held.Contains(change.Role.Id)));

        /* ---- the question ---- */

        public string Title
        {
            get
            {
                int added = Give.Changes, removed = Take.Changes;
                var roles = _byWho.SelectMany(own => own).Select(change => change.WhatId).Distinct().ToList();
                if (roles.Count == 1 && (added == 0 || removed == 0))
                    return $"{(added > 0 ? "Give" : "Take")} {_data.NameOf(roles[0])} {(added > 0 ? "to" : "from")} {Text.Tally(_byWho.Select(own => own.Key))}?";
                return added == 0 ? $"Take {Text.Plural(removed, "role")} away?" : $"Give {Text.Plural(added, "role")}{(removed > 0 ? $" and take {removed:N0} away" : "")}?";
            }
        }

        /// <summary>Who loses something, or empty.</summary>
        public string Loss
        {
            get
            {
                var losing = _byWho.Where(own => own.Any(change => !change.IsAdded)).Select(own => own.Key).ToList();
                if (losing.Count == 0) return "";
                var bare = losing.Where(IsBare).ToList();
                return $"{Text.Heads(losing)} can lose access.{(bare.Count > 0 ? $" {Text.Tally(bare)} will have no role left." : "")}";
            }
        }

        // Somebody with a role that is not in the loaded list still has that one.
        private bool IsBare(Item who) => _draft.Wanted(who.Id).Count == 0 && _draft.Saved.Of(who.Id).Count > 0 && !_data.HoldsUnknown(_data.TargetOf(who.Id).Id);

        public List<string> Warnings()
        {
            var warnings = new List<string>();
            var disabled = _byWho.Count(own => own.Key.Mark.Length > 0 && own.Any(change => change.IsAdded));
            if (disabled > 0) warnings.Add($"{Text.Plural(disabled, "disabled user")} will get roles too.");
            if (Give.Changes > 0 && _data.Mode == ModernizedBuStatus.Unknown)
                warnings.Add("It could not be read whether this environment uses modernized business units. If Dataverse refuses a role because of its business unit, its copy in the own business unit is given instead.");
            return warnings;
        }

        /// <summary>What was asked for, but can't be done.</summary>
        public List<string> LeftOut()
        {
            var notes = new List<string>();
            if (_withoutCopy.Count > 0) notes.Add($"Left out, because the role has no copy in that business unit: {Text.Few(_withoutCopy)}.");
            var unknown = _data.Mode != ModernizedBuStatus.No ? new List<string>()
                : _byWho.Where(own => own.Any(change => !change.IsAdded) && _data.HoldsUnknown(_data.TargetOf(own.Key.Id).Id)).Select(own => own.Key.Name).ToList();
            if (unknown.Count > 0)
                notes.Add($"These hold a role that is not in the loaded list, which could be one more copy: {Text.Few(unknown)}. It stays. Click Load / Refresh to find it, unless your privileges hide it.");
            return notes;
        }

        /// <summary>Every single change. A line that starts with a plus or minus is one, with "!" something to look at.</summary>
        public string Details()
        {
            var text = new StringBuilder();
            text.AppendLine($"{(Take.Changes == 0 ? "Nobody loses anything. " : "")}There is no undo.");
            foreach (var note in LeftOut()) text.AppendLine().AppendLine(note);
            foreach (var own in _byWho)
            {
                var who = own.Key;
                var about = new[] { who.Group, who.One == "team" && who.People != null ? Text.Plural(who.People.Value, "person") : who.Mark }.Where(part => part.Length > 0);
                text.AppendLine().AppendLine($"{who.Name}   {string.Join(", ", about)}");
                foreach (var change in own.OrderBy(change => change.IsAdded))
                    text.AppendLine($"{(change.IsAdded ? "+" : "\u2212")}  {RoleOf(change).Name}   from {_data.UnitName(change.Part)}");
                var kept = _draft.Saved.Of(who.Id).Keys.Where(id => own.All(change => change.WhatId != id)).Select(_data.NameOf).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (IsBare(who)) text.AppendLine("!  No role left");
                if (kept.Count > 0) text.AppendLine("Keeps " + Text.Few(kept));
            }
            return text.ToString().TrimEnd();
        }
    }

    /// <summary>What came of a <see cref="ChangePlan"/>.</summary>
    public sealed class ChangeResult
    {
        public ChangeResult(OperationLog give, OperationLog take)
        {
            Give = give;
            Take = take;
        }

        public OperationLog Give { get; }

        public OperationLog Take { get; }

        private IEnumerable<OperationLog> Both => new[] { Give, Take };

        private int Sum(Func<OperationLog, int> count) => Both.Sum(count);

        public bool HasErrors => Both.Any(log => log.Errors.Count > 0);

        /// <summary>Everything that was confirmed is saved.</summary>
        public bool IsDone => Both.All(log => log.Errors.Count == 0 && log.NotKnown.Count == 0 && log.NotTried == 0);

        public string Title =>
            HasErrors ? "Finished with errors"
            : Both.Any(log => log.NotKnown.Count > 0) ? "Not known whether everything was saved"
            : Both.Any(log => log.LeftAlone.Count > 0) ? "Stopped"
            : IsDone ? "Finished" : "Not everything was changed";

        /// <summary>The numbers add up to what was confirmed.</summary>
        public string Headline
        {
            get
            {
                int failed = Sum(log => log.Failed), unknown = Sum(log => log.Unknown), left = Sum(log => log.NotTried), done = Sum(log => log.Confirmed) - failed - unknown - left;
                var rest = string.Concat(new[] { (failed, "failed"), (unknown, "not known"), (left, "not tried") }.Where(part => part.Item1 > 0).Select(part => $", {part.Item1:N0} {part.Item2}"));
                return $"Saved {done:N0} of {Text.Plural(Sum(log => log.Confirmed), "change")}{rest}.";
            }
        }

        public string Summary() => string.Join("\r\n\r\n", Both.Select(log => log.Summary()).Where(text => text.Length > 0));

        /// <summary>What everybody holds now, as far as it is known.</summary>
        public Dictionary<Guid, HashSet<Guid>> Held()
        {
            var held = new Dictionary<Guid, HashSet<Guid>>(Give.Held);
            foreach (var pair in Take.Held) held[pair.Key] = pair.Value;
            return held;
        }

        /// <summary>Those that were given from the own business unit instead must not be asked for again.</summary>
        public bool IsReplaced(Change change) => change.IsAdded && Give.Replaced.Any(one => one.Target.ToString() == change.Who.Id
            && one.Role.Id.ToString() == change.WhatId);
    }
}
