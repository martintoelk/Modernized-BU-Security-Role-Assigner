using System;
using System.Collections.Generic;
using System.Linq;

namespace AddonMirror
{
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

        public string Group { get; set; } = "";

        public string From { get; set; } = "";

        public string FullName => From.Length > 0 ? $"{Name} ({From})" : Name;

        public IReadOnlyList<string> Places { get; set; } = new string[0];

        public int? People { get; set; }

        public string Mark { get; set; } = "";

        public string Hint { get; set; } = "";

        public string Remark => Mark.Length > 0 ? Mark : Hint;

        public string Extra { get; set; } = "";

        public bool IsFirst { get; set; }

        public override string ToString() => Name;
    }

    public sealed class Row : Dictionary<string, string[]>
    {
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

    public sealed class Rules
    {
        public Func<Row, Row, Item, bool, Item, Row> Tick { get; set; }

        public Func<Row, IReadOnlyList<string>, Row> Settle { get; set; }

        public Func<Item, Item, string[]> Fresh { get; set; }

        public Func<Item, Item, string, string> Alike { get; set; }

        public Func<Item, Item, bool> IsApart { get; set; }

        public Func<IReadOnlyList<Change>, int> Count { get; set; }

        public int CountOf(IEnumerable<Change> changes) =>
            Count == null ? changes.Count() : changes.GroupBy(change => change.Who.Id).Sum(own => Count(own.ToList()));
    }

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

        public string[][] Before { get; }

        public string[][] Wanted { get; }

        public bool Was { get; }

        public int On { get; }

        public int Plus { get; }

        public int Less { get; }

        public bool IsMoved { get; }

        public bool IsChanged => Plus > 0 || Less > 0 || IsMoved;
    }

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
        /// Lays these changes over newly read rows. Where some exclude each other, the rules have the last word.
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
