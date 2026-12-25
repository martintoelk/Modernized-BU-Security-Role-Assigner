using System;
using System.Collections.Generic;
using System.Linq;

namespace AddonMirror
{
    /// <summary>
    /// The two sides of the Mirror design: what can be given (roles), and who can have it (teams, users, forms, views).
    /// The same file in every XrmToolBox tool, and the same rules as in ui/rules.ts for Power Platform ToolBox. Change
    /// them in the design, not here.
    /// </summary>
    public enum Side
    {
        What,
        Who
    }

    public sealed class Item
    {
        /// <param name="one">One of them in lower case, such as "team" or "form".</param>
        public Item(string id, string name, string one)
        {
            Id = id;
            Name = name ?? "";
            One = one;
        }

        public string Id { get; }

        public string Name { get; }

        public string One { get; }

        /// <summary>What the filter and the tree sort by, such as the business unit or the table.</summary>
        public string Group { get; set; } = "";

        /// <summary>
        /// The business unit of a role, where the same role is in the list once for each of them. Stands beside the name in the
        /// lists, and in brackets after it everywhere else.
        /// </summary>
        public string From { get; set; } = "";

        /// <summary>The name, with what tells it apart from another one of that name.</summary>
        public string FullName => From.Length > 0 ? $"{Name} ({From})" : Name;

        /// <summary>Only in the tree: the apps it is in.</summary>
        public IReadOnlyList<string> Places { get; set; } = new string[0];

        /// <summary>How many people it stands for. Null if that is not known.</summary>
        public int? People { get; set; }

        /// <summary>A warning that always stands beside the name, such as "disabled".</summary>
        public string Mark { get; set; } = "";

        /// <summary>Says something there that is no warning, such as "fallback form". A mark goes first.</summary>
        public string Hint { get; set; } = "";

        /// <summary>The mark, or the hint without one.</summary>
        public string Remark => Mark.Length > 0 ? Mark : Hint;

        /// <summary>Another column of the list, such as the layer of a form.</summary>
        public string Extra { get; set; } = "";

        /// <summary>Stays on top however the list is sorted, such as "Everyone".</summary>
        public bool IsFirst { get; set; }

        public override string ToString() => Name;
    }

    /// <summary>
    /// What one team or form has: the id of each role, and the parts it has it from, such as ids of business units.
    /// Parts are never empty. A row is never changed once it is in <see cref="Rows"/>.
    /// </summary>
    public sealed class Row : Dictionary<string, string[]>
    {
        /// <summary>The parts of something that comes from nowhere in particular.</summary>
        public static readonly string[] On = { "" };

        public static readonly Row Empty = new Row();

        public Row()
        {
        }

        public Row(Row other) : base(other)
        {
        }

        public string[] PartsOf(string whatId) => TryGetValue(whatId, out var parts) ? parts : null;

        /// <summary>The same row, but with these parts. Without any part it is gone.</summary>
        public Row With(string whatId, string[] parts)
        {
            var row = new Row(this);
            if (parts == null || parts.Length == 0) row.Remove(whatId);
            else row[whatId] = parts;
            return row;
        }

        public static bool IsSame(string[] left, string[] right)
        {
            left = left ?? new string[0];
            right = right ?? new string[0];
            return left.All(right.Contains) && right.All(left.Contains);
        }

        public bool IsSame(Row other) => Count == other.Count && this.All(pair => IsSame(pair.Value, other.PartsOf(pair.Key)));
    }

    /// <summary>Rows by the id of the team or form.</summary>
    public sealed class Rows : Dictionary<string, Row>
    {
        public Rows()
        {
        }

        public Rows(Rows other) : base(other)
        {
        }

        public Row Of(string id) => TryGetValue(id, out var row) ? row : Row.Empty;
    }

    /// <summary>One part that is given or taken.</summary>
    public sealed class Change
    {
        public Change(Item who, string whatId, string part, bool isAdded)
        {
            Who = who;
            WhatId = whatId;
            Part = part;
            IsAdded = isAdded;
        }

        public Item Who { get; }

        public string WhatId { get; }

        public string Part { get; }

        public bool IsAdded { get; }
    }

    /// <summary>What a tick means in a tool. Without any of these a tick gives or takes just this one.</summary>
    public sealed class Rules
    {
        /// <summary>What a row has after a tick: the row now, as saved, what, whether it is ticked, and who.</summary>
        public Func<Row, Row, Item, bool, Item, Row> Tick { get; set; }

        /// <summary>
        /// What is left of a row after somebody else's change, where that and the own ones can have led to what no tick could
        /// give, such as "Everyone" beside single roles. Gets the row, and the ids of what this draft gives.
        /// </summary>
        public Func<Row, IReadOnlyList<string>, Row> Settle { get; set; }

        /// <summary>The parts of something that is new. Must be the own ones, such as the own business unit, because "Same as..." goes by it. Without any part it can't be given.</summary>
        public Func<Item, Item, string[]> Fresh { get; set; }

        /// <summary>
        /// For "Same as...": what somebody gets instead of a role that the other one has, such as its copy in the own business
        /// unit. Gets who, the other one and the id. Without it that same role.
        /// </summary>
        public Func<Item, Item, string, string> Alike { get; set; }

        /// <summary>Two that no row can have at once, such as "Everyone" and a role. They can't be picked together either.</summary>
        public Func<Item, Item, bool> IsApart { get; set; }

        /// <summary>How many changes these are to the person who confirms them. Gets those of one row. Without it every part counts.</summary>
        public Func<IReadOnlyList<Change>, int> Count { get; set; }

        public int CountOf(IEnumerable<Change> changes) =>
            Count == null ? changes.Count() : changes.GroupBy(change => change.Who.Id).Sum(own => Count(own.ToList()));
    }

    /// <summary>One row of the side with the ticks, compared with everything that is picked on the other side.</summary>
    public sealed class Fact
    {
        internal Fact(Item item, string[][] before, string[][] wanted)
        {
            Item = item;
            Before = before;
            Wanted = wanted;
            for (var i = 0; i < before.Length; i++)
            {
                if (before[i] != null) Was = true;
                if (wanted[i] != null) On++;
                if (wanted[i] != null && before[i] == null) Plus++;
                else if (wanted[i] == null && before[i] != null) Less++;
                else if (!Row.IsSame(wanted[i], before[i])) IsMoved = true;
            }
        }

        public Item Item { get; }

        /// <summary>What each picked one had here, and has or gets. Null: nothing.</summary>
        public string[][] Before { get; }

        public string[][] Wanted { get; }

        /// <summary>Something was there before. Decides the group, so that a tick never moves its own row.</summary>
        public bool Was { get; }

        /// <summary>How many have a tick, get one and lose one.</summary>
        public int On { get; }

        public int Plus { get; }

        public int Less { get; }

        /// <summary>It stays, but from somewhere else.</summary>
        public bool IsMoved { get; }

        public bool IsChanged => Plus > 0 || Less > 0 || IsMoved;
    }

    /// <summary>
    /// The changes that were not written yet, as whole rows that lie over the saved ones. A row that is as saved is not in it.
    /// </summary>
    public sealed class Draft
    {
        private readonly Rules _rules;
        private Rows _rows = new Rows();

        public Draft(Rules rules, Rows saved)
        {
            _rules = rules;
            Saved = saved;
        }

        public Rows Saved { get; private set; }

        public bool IsEmpty => _rows.Count == 0;

        public IReadOnlyCollection<string> ChangedIds => _rows.Keys;

        public bool IsChanged(string whoId) => _rows.ContainsKey(whoId);

        public Row Wanted(string whoId) => _rows.TryGetValue(whoId, out var row) ? row : Saved.Of(whoId);

        public void Clear() => _rows = new Rows();

        public void Set(string whoId, Row row)
        {
            if (row.IsSame(Saved.Of(whoId))) _rows.Remove(whoId);
            else _rows[whoId] = row;
        }

        public void Tick(Item who, Item what, bool isOn)
        {
            var before = Saved.Of(who.Id);
            var row = Wanted(who.Id);
            if (_rules.Tick != null) Set(who.Id, _rules.Tick(row, before, what, isOn, who));
            else if (!isOn) Set(who.Id, row.With(what.Id, null));
            else if (!row.ContainsKey(what.Id)) Set(who.Id, row.With(what.Id, before.PartsOf(what.Id) ?? _rules.Fresh?.Invoke(who, what) ?? Row.On));
        }

        /// <summary>Everything that differs from what is saved, in the order of the list.</summary>
        public List<Change> Changes(IEnumerable<Item> who)
        {
            var changes = new List<Change>();
            if (IsEmpty) return changes;
            foreach (var item in who)
            {
                if (!_rows.TryGetValue(item.Id, out var wanted)) continue;
                var before = Saved.Of(item.Id);
                void Missing(Row from, Row than, bool isAdded)
                {
                    foreach (var pair in from)
                    foreach (var part in pair.Value)
                        if (than.PartsOf(pair.Key)?.Contains(part) != true) changes.Add(new Change(item, pair.Key, part, isAdded));
                }
                Missing(wanted, before, true);
                Missing(before, wanted, false);
            }
            return changes;
        }

        /// <summary>
        /// Lays these changes over newly read rows. Always do that when saved rows change: the draft holds whole rows, so
        /// otherwise a role that somebody else has given meanwhile would look like one to take away.
        /// Where some exclude each other, the rules have the last word.
        /// </summary>
        public void Rebase(Rows saved, IEnumerable<Change> changes)
        {
            Saved = saved;
            _rows = new Rows();
            foreach (var own in changes.GroupBy(change => change.Who.Id))
            {
                var row = new Row(saved.Of(own.Key));
                foreach (var change in own)
                {
                    var parts = (row.PartsOf(change.WhatId) ?? new string[0]).Where(part => part != change.Part);
                    if (change.IsAdded) parts = parts.Concat(new[] { change.Part });
                    row = row.With(change.WhatId, parts.ToArray());
                }
                Set(own.Key, _rules.Settle?.Invoke(row, own.Where(change => change.IsAdded).Select(change => change.WhatId).Distinct().ToList()) ?? row);
            }
        }

        /// <param name="side">The side that is picked. The item is one of the other side.</param>
        public Fact FactOf(IReadOnlyList<Item> picked, Side side, Item item)
        {
            var before = new string[picked.Count][];
            var wanted = new string[picked.Count][];
            for (var i = 0; i < before.Length; i++)
            {
                var (who, what) = side == Side.What ? (item.Id, picked[i].Id) : (picked[i].Id, item.Id);
                before[i] = Saved.Of(who).PartsOf(what);
                wanted[i] = Wanted(who).PartsOf(what);
            }
            return new Fact(item, before, wanted);
        }

        /// <summary>
        /// Ticks or unticks one row for all that are picked. A mixed row that was emptied by a click gets its old ticks back
        /// with the next one.
        /// </summary>
        public void Toggle(IReadOnlyList<Item> picked, Side side, Fact fact, bool? isOn = null)
        {
            var on = isOn ?? fact.On < picked.Count;
            var isRestored = fact.On == 0 && fact.Less > 0 && fact.Before.Any(parts => parts == null);
            for (var i = 0; i < picked.Count; i++)
            {
                if (on && isRestored && fact.Before[i] == null) continue;
                if (side == Side.What) Tick(fact.Item, picked[i], on);
                else Tick(picked[i], fact.Item, on);
            }
        }
    }
}
