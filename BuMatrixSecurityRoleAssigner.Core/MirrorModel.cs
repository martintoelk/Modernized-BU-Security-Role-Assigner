using System;
using System.Collections.Generic;
using System.Linq;

namespace AddonMirror
{
    /// <summary>One kind of what is ticked, such as teams or users. The Role Manager has one tab with a tree in it.</summary>
    public sealed class Tab
    {
        public Tab(string id, string label, string one)
        {
            Id = id;
            Label = label;
            One = one;
        }

        public string Id { get; }

        public string Label { get; }

        public string One { get; }

        public IReadOnlyList<Item> Items { get; set; } = new Item[0];

        /// <summary>The filter beside the search, such as "All business units". Its values are the groups, in a tree the places.</summary>
        public string Filter { get; set; }

        /// <summary>Heads of the columns, or null without that column.</summary>
        public string PeopleHeader { get; set; }

        public string GroupHeader { get; set; }

        public string ExtraHeader { get; set; }
    }

    /// <summary>Where a tick comes from, such as the business unit of a role.</summary>
    public sealed class PartChoice
    {
        public string Title { get; set; }

        /// <summary>Head of the column, by the side that has the ticks.</summary>
        public Func<Side, string> Header { get; set; }

        /// <summary>The id and name of every part that this role could come from.</summary>
        public Func<Item, IEnumerable<KeyValuePair<string, string>>> Options { get; set; }

        public Func<string, string> NameOf { get; set; }
    }

    /// <summary>Makes the list a tree: place, group, item, such as app, table, form.</summary>
    public sealed class Tree
    {
        /// <summary>The kinds of items to choose from, such as "form" and "Forms".</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Kinds { get; set; }

        /// <summary>The first level in its order. The item is the app itself, or null if it can't be ticked.</summary>
        public IReadOnlyList<KeyValuePair<string, Item>> Places { get; set; }

        /// <summary>What the second level is, such as "Table". A group in <see cref="OtherGroups"/> isn't one, and stands first.</summary>
        public string GroupName { get; set; }

        public ISet<string> OtherGroups { get; set; } = new HashSet<string>();

        public IReadOnlyDictionary<string, Func<Item, IReadOnlyList<Item>, Draft, bool>> States { get; set; }
    }

    /// <summary>
    /// A filter that an item can be in several times, such as a solution. The tool keeps what is chosen, because it may
    /// have to read what is in it.
    /// </summary>
    public sealed class Scope
    {
        /// <summary>Without a choice, such as "All solutions".</summary>
        public string Label { get; set; }

        /// <summary>Id and name of each choice. Without any the filter is hidden.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Options { get; set; } = new KeyValuePair<string, string>[0];

        /// <summary>The id of the choice, or empty.</summary>
        public string Value { get; set; } = "";

        public Func<Item, bool> Has { get; set; }

        public bool IsSet => !string.IsNullOrEmpty(Value);
    }

    public enum LineKind
    {
        /// <summary>Can be picked.</summary>
        Choice,
        /// <summary>Has a tick.</summary>
        Tick,
        /// <summary>The title of a group.</summary>
        Heading,
        /// <summary>A place or group in the tree, without a tick.</summary>
        Node
    }

    /// <summary>One row on screen.</summary>
    public sealed class Line
    {
        public LineKind Kind { get; internal set; }

        /// <summary>Null for a heading and a node.</summary>
        public Item Item { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Beside the name, such as "also in Quality Desk", or the table where the tree is one flat list.</summary>
        public string Note { get; internal set; } = "";

        /// <summary>From 1 in the tree. 0 outside of it.</summary>
        public int Level { get; internal set; }

        /// <summary>Set if it can be folded.</summary>
        public string FoldKey { get; internal set; }

        public bool IsOpen { get; internal set; }

        /// <summary>What belongs to a heading or a node.</summary>
        public IReadOnlyList<Item> Inside { get; internal set; } = new Item[0];
    }

    public enum ColumnKind
    {
        Name,
        /// <summary>The business unit of a role.</summary>
        From,
        /// <summary>Such as "Form", only in the tree.</summary>
        One,
        Also,
        /// <summary>How many of the open tab have it.</summary>
        Holders,
        /// <summary>In a list to pick from: who has it, or how many it has.</summary>
        Counts,
        People,
        Group,
        Extra,
        Parts,
        /// <summary>The arrow that turns the question around.</summary>
        Turn
    }

    public sealed class Column
    {
        internal Column(ColumnKind kind, string header, int width, bool isNumber = false)
        {
            Kind = kind;
            Header = header;
            Width = width;
            IsNumber = isNumber;
        }

        public ColumnKind Kind { get; }

        public string Header { get; }

        /// <summary>In pixels at 100% scaling, or a share of the list if negative: -22 is 22%. 0 gets what is left.</summary>
        public int Width { get; }

        public bool IsNumber { get; }
    }

    public sealed class Sentence
    {
        public IReadOnlyList<Run> Title { get; internal set; }

        /// <summary>The title with numbers for names, for a window too narrow for <see cref="Title"/>.</summary>
        public IReadOnlyList<Run> ShortTitle { get; internal set; }

        /// <summary>In red, in front of <see cref="Detail"/>.</summary>
        public string Loss { get; internal set; } = "";

        public string Detail { get; internal set; } = "";

        /// <summary>How many other changes wait for the review.</summary>
        public string Waiting { get; internal set; } = "";

        /// <summary>What those take away, in red.</summary>
        public string WaitingLoss { get; internal set; } = "";

        /// <summary>The line below the title.</summary>
        public IReadOnlyList<Run> Below
        {
            get
            {
                var runs = new List<Run>();
                void Add(string text, Tint tint = Tint.Plain)
                {
                    if (text.Length > 0) runs.Add(new Run((runs.Count > 0 ? " " : "") + text, tint));
                }
                Add(Loss, Tint.Loss);
                Add(Detail);
                Add(Waiting + (Waiting.Length == 0 ? "" : WaitingLoss.Length > 0 ? ":" : "."));
                Add(WaitingLoss + (WaitingLoss.Length > 0 ? "." : ""), Tint.Loss);
                return runs;
            }
        }

        public string PlainTitle => string.Concat(Title.Select(run => run.Text));
    }

    /// <summary>One row that "Go to anything" can find.</summary>
    public sealed class Hit
    {
        internal Hit(Side side, Item item, string note, Tab tab)
        {
            Side = side;
            Item = item;
            Note = note;
            Tab = tab;
        }

        public Side Side { get; }

        public Item Item { get; }

        public string Note { get; }

        public Tab Tab { get; }
    }

    /// <summary>
    /// Everything the Mirror screen knows, without the screen: what is picked, filtered and ticked, which rows that gives
    /// and what the sentence says. The view only draws it. The same file in every XrmToolBox tool: change it in the
    /// design, not here.
    /// </summary>
    public sealed class MirrorModel
    {
        private readonly Dictionary<Side, string> _find = new Dictionary<Side, string> { [Side.What] = "", [Side.Who] = "" };
        private readonly HashSet<string> _folded = new HashSet<string>();
        private Dictionary<string, List<Item>> _holders, _savedHolders;
        private Dictionary<string, Item> _whatById = new Dictionary<string, Item>();
        private Dictionary<string, int> _whatOrder = new Dictionary<string, int>();
        private readonly Dictionary<Side, (ColumnKind By, bool IsDown)> _sort = new Dictionary<Side, (ColumnKind, bool)> { [Side.What] = (ColumnKind.Name, false), [Side.Who] = (ColumnKind.Name, false) };
        private List<Change> _changes;
        private HashSet<string> _changedWhat;
        private HashSet<string> _pickedIds = new HashSet<string>();
        /// <summary>What the search looks through, by id. By what is saved, so that a tick never hides its own row.</summary>
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>();

        public MirrorModel(Words words, Rules rules, string whatLabel, string whatOne, params Tab[] tabs)
        {
            Words = words;
            Rules = rules;
            WhatLabel = whatLabel;
            WhatOne = whatOne;
            Tabs = tabs;
            Tab = tabs[0];
            Draft = new Draft(rules, new Rows());
        }

        public Words Words { get; }

        public Rules Rules { get; }

        public string WhatLabel { get; }

        public string WhatOne { get; }

        /// <summary>What <see cref="Item.From"/> is called in the head of its column, such as "Business unit", or null.</summary>
        public string FromHeader { get; set; }

        public IReadOnlyList<Item> What { get; private set; } = new Item[0];

        public IReadOnlyList<Tab> Tabs { get; }

        public Tab Tab { get; private set; }

        public PartChoice Parts { get; set; }

        public Tree Tree { get; set; }

        public Draft Draft { get; private set; }

        /// <summary>More filters of a side, such as the business unit and the solution of a role.</summary>
        public IReadOnlyList<Scope> WhatScopes { get; set; } = new Scope[0];

        public IReadOnlyList<Scope> WhoScopes { get; set; } = new Scope[0];

        /// <summary>Why the changes can't be reviewed yet, or null.</summary>
        public Func<string> Problem { get; set; } = () => null;

        /// <summary>Leaves out the columns that are nice to have.</summary>
        public bool IsNarrow { get; set; }

        public IEnumerable<Item> AllWho => Tabs.SelectMany(tab => tab.Items);

        /// <summary>The side that is picked from, or null before anything is picked.</summary>
        public Side? Lead { get; private set; }

        public IReadOnlyList<Item> Picked { get; private set; } = new Item[0];

        public string GroupFilter { get; private set; } = "";

        public string KindFilter { get; private set; } = "";

        public string StateFilter { get; private set; } = "";

        /// <summary>Each list has its own order.</summary>
        public ColumnKind SortedBy(Side side) => _sort[side].By;

        public bool IsSortedDown(Side side) => _sort[side].IsDown;

        public static Side Other(Side side) => side == Side.What ? Side.Who : Side.What;

        public IReadOnlyList<Item> Source(Side side) => side == Side.What ? What : Tab.Items;

        public string OneOf(Side side) => side == Side.What ? WhatOne : Tab.One;

        public string LabelOf(Side side) => side == Side.What ? WhatLabel : Tab.Label;

        public string FindOf(Side side) => _find[side];

        public bool HasTicks(Side side) => Lead != null && Lead != side;

        public IReadOnlyList<Scope> ScopesOf(Side side) => side == Side.What ? WhatScopes : WhoScopes;

        public bool IsFiltered(Side side) => _find[side].Length > 0 || ScopesOf(side).Any(scope => scope.IsSet) || side == Side.Who && (GroupFilter + KindFilter + StateFilter).Length > 0;

        /* ---- what is loaded ---- */

        /// <summary>
        /// Shows newly read rows. The tabs get their items before. Changes stay if they are still possible, unless
        /// they belong to another environment.
        /// </summary>
        public void Load(IReadOnlyList<Item> what, Rows saved, bool keepsChanges)
        {
            var changes = keepsChanges ? Changes : new List<Change>();
            var picked = keepsChanges ? _pickedIds : new HashSet<string>();
            var lead = Lead;
            What = what;
            _whatById = what.ToDictionary(item => item.Id);
            _whatOrder = what.Select((item, index) => (item.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
            _texts.Clear();
            _savedHolders = null;
            var there = new HashSet<string>(AllWho.Select(item => item.Id));
            // One that is no longer offered could not be seen or taken back.
            foreach (var scope in WhatScopes.Concat(WhoScopes))
                if (scope.Options.All(option => option.Key != scope.Value)) scope.Value = "";
            Draft = new Draft(Rules, saved);
            Draft.Rebase(saved, changes.Where(change => there.Contains(change.Who.Id) && _whatById.ContainsKey(change.WhatId)));
            if (!keepsChanges)
            {
                Tab = Tabs[0];
                ClearFilters();
                _folded.Clear();
            }
            else if (GroupFilter.Length > 0 && !Groups().Contains(GroupFilter))
            {
                GroupFilter = "";
            }
            Lead = null;
            if (lead != null) Pick(lead.Value, (lead == Side.What ? What : Tab.Items).Where(item => picked.Contains(item.Id)));
            Touched();
        }

        /// <summary>After a write or a second look: these are saved now, and these changes are still open.</summary>
        public void Rebase(Rows saved, IEnumerable<Change> open)
        {
            Draft.Rebase(saved, open.ToList());
            _texts.Clear();
            _savedHolders = null;
            Touched();
        }

        /// <summary>Forgets what was worked out from the draft.</summary>
        private void Touched()
        {
            _holders = null;
            _changes = null;
            _changedWhat = null;
        }

        /// <summary>The words of a search. All of them have to be somewhere in the row.</summary>
        public static string[] WordsIn(string search) => search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        public static bool Has(string text, string word) => text != null && text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;

        /// <summary>Everything that a row can show.</summary>
        private string TextOf(Side side, Item item)
        {
            var key = side + item.Id;
            if (_texts.TryGetValue(key, out var text)) return text;
            var cells = new[] { item.Name, item.From, item.Group, item.Mark, item.Hint, item.Extra }.Concat(item.Places);
            if (side == Side.Who) cells = cells.Concat(Draft.Saved.Of(item.Id).Keys.Select(id => WhatOf(id)?.FullName));
            return _texts[key] = string.Join("\n", cells);
        }

        public Item WhatOf(string id) => _whatById.TryGetValue(id, out var item) ? item : null;

        /* ---- picking and filtering ---- */

        /// <summary>Only what is in the list on screen, and never two that no row can have at once.</summary>
        /// <param name="first">The one that was clicked. It goes before those that it can't be picked with.</param>
        public void Pick(Side side, IEnumerable<Item> items, Item first = null)
        {
            var source = new HashSet<Item>(Source(side));
            var picked = items.Where(source.Contains).Distinct().ToList();
            if (side == Side.What && Rules.IsApart != null)
            {
                var kept = new List<Item>();
                foreach (var item in picked.OrderByDescending(item => item == first))
                    if (!kept.Any(one => Rules.IsApart(one, item))) kept.Add(item);
                picked = picked.Where(kept.Contains).ToList();
            }
            Picked = picked;
            _pickedIds = new HashSet<string>(Picked.Select(item => item.Id));
            var lead = Picked.Count > 0 ? side : (Side?)null;
            // A list keeps its order until it turns from one to pick from into one with ticks, or back.
            foreach (var each in new[] { Side.What, Side.Who })
                if (IsChoice(each, lead) != IsChoice(each, Lead)) SortByName(each);
            if (lead != Side.What) StateFilter = "";
            Lead = lead;
        }

        private static bool IsChoice(Side side, Side? lead) => lead == null || lead == side;

        private void SortByName(Side side) => _sort[side] = (ColumnKind.Name, false);

        public bool IsPicked(Item item) => _pickedIds.Contains(item.Id);

        /// <summary>Picks one from wherever it is, so nothing may hide it.</summary>
        public void Show(Side side, Item item, Tab tab = null)
        {
            if (side == Side.Who && tab == null) tab = Tabs.FirstOrDefault(each => each.Items.Contains(item));
            if (!(side == Side.What ? What : tab?.Items ?? new Item[0]).Contains(item)) return;
            ClearFilters();
            foreach (var scope in ScopesOf(side))
                if (scope.IsSet && !scope.Has(item)) scope.Value = "";
            if (side == Side.Who) Tab = tab;
            Pick(side, new[] { item });
        }

        public void SwitchTab(Tab tab)
        {
            if (tab == Tab) return;
            Tab = tab;
            _find[Side.Who] = "";
            GroupFilter = "";
            SortByName(Side.Who);
            // The picked role stays. A picked team has no place in the list of users.
            if (Lead == Side.Who) Pick(Side.Who, tab.Items.Take(1));
        }

        public void Find(Side side, string text) => _find[side] = (text ?? "").Trim();

        public void Filter(string group = null, string kind = null, string state = null)
        {
            GroupFilter = group ?? GroupFilter;
            KindFilter = kind ?? KindFilter;
            // Only a role can have a form or not.
            StateFilter = Lead == Side.What ? state ?? StateFilter : "";
        }

        public void ClearFilters()
        {
            _find[Side.What] = _find[Side.Who] = "";
            GroupFilter = KindFilter = StateFilter = "";
        }

        /// <summary>For a list without any row left.</summary>
        public void ClearFilters(Side side)
        {
            _find[side] = "";
            foreach (var scope in ScopesOf(side)) scope.Value = "";
            if (side == Side.Who) GroupFilter = KindFilter = StateFilter = "";
        }

        /// <summary>Another click on the same head turns the order around.</summary>
        public void Sort(Side side, ColumnKind kind) => _sort[side] = (kind, _sort[side].By == kind && !_sort[side].IsDown);

        public void Fold(string key)
        {
            if (!_folded.Remove(key)) _folded.Add(key);
        }

        public bool IsAnyFolded => _folded.Count > 0;

        public void FoldAll()
        {
            if (IsAnyFolded) _folded.Clear();
            else _folded.UnionWith(Tab.Items.SelectMany(item => item.Places.Select(place => place + "/" + item.Group)));
        }

        /// <summary>The values of the filter beside the search.</summary>
        public List<string> Groups() =>
            Tab.Items.SelectMany(item => Tree != null ? item.Places : new[] { item.Group }).Where(name => !string.IsNullOrEmpty(name))
                .Distinct().OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();

        private List<Item> Shown(Side side)
        {
            var query = WordsIn(_find[side]);
            var scopes = ScopesOf(side).Where(scope => scope.IsSet).ToList();
            // What has no place in the tree can't be ticked by "all shown" either.
            var places = side == Side.Who && Tree != null ? new HashSet<string>(Tree.Places.Select(place => place.Key)) : null;
            var state = side == Side.Who && Lead == Side.What && Tree != null && StateFilter.Length > 0 ? Tree.States[StateFilter] : null;
            return Source(side).Where(item =>
                query.All(word => Has(TextOf(side, item), word))
                && scopes.All(scope => scope.Has(item))
                && (places == null || item.Places.Any(places.Contains))
                && (side == Side.What
                    || (GroupFilter.Length == 0 || (Tree != null ? item.Places.Contains(GroupFilter) : item.Group == GroupFilter))
                    && (KindFilter.Length == 0 || item.One == KindFilter)
                    && (state == null || state(item, Picked, Draft)))).ToList();
        }

        /* ---- rows ---- */

        /// <summary>
        /// The rows of a side, sorted and grouped. A tick changes neither, so they stay until something is picked, filtered,
        /// sorted or loaded, and no row jumps away under the mouse.
        /// </summary>
        public List<Line> Lines(Side side)
        {
            var shown = Shown(side);
            var column = SortColumn(side);
            if (!HasTicks(side)) return Sorted(side, shown, column).Select(item => new Line { Kind = LineKind.Choice, Item = item, Name = item.Name }).ToList();
            if (side == Side.Who && Tree != null) return column.Kind == ColumnKind.Name ? TreeLines(shown) : Sorted(side, shown, column).Select(Flat).ToList();

            var lines = new List<Line>();
            var rows = Sorted(side, shown, column).Select(item => (Item: item, Fact: FactOf(item))).Select(row => (row.Item, row.Fact, Near: row.Fact.Was ? null : Words.Near(row.Item, Lead.Value, Picked)));
            foreach (var group in rows.OrderByDescending(row => row.Fact.Was).ThenByDescending(row => !string.IsNullOrEmpty(row.Near))
                .GroupBy(row => Words.GroupOf(Lead.Value, row.Fact) + (row.Near == null ? "" : ", " + (row.Near.Length > 0 ? row.Near : Words.Others)), row => row.Item))
            {
                if (group.Key.Length > 0) lines.Add(new Line { Kind = LineKind.Heading, Name = group.Key, Inside = group.ToList() });
                lines.AddRange(group.Select(item => new Line { Kind = LineKind.Tick, Item = item, Name = item.Name }));
            }
            return lines;
        }

        /// <summary>The column that a list is sorted by. One that is gone from a narrow list counts as the name.</summary>
        public Column SortColumn(Side side)
        {
            var columns = Columns(side);
            return columns.FirstOrDefault(each => each.Kind == _sort[side].By) ?? columns[0];
        }

        /// <summary>By another column than the name the tree is one list, with everything in it once and its table beside the name.</summary>
        private Line Flat(Item item) => new Line { Kind = LineKind.Tick, Item = item, Name = item.Name, Note = Tree.OtherGroups.Contains(item.Group) ? "" : item.Group };

        /// <summary>By this column, then by name and business unit. As it is saved, so that no tick moves a row.</summary>
        private IEnumerable<Item> Sorted(Side side, List<Item> items, Column column)
        {
            var names = StringComparer.CurrentCultureIgnoreCase;
            // A row whose name was searched for stands above one that only has such a role.
            var query = HasTicks(side) ? WordsIn(_find[side]) : new string[0];
            var first = items.OrderByDescending(item => item.IsFirst).ThenByDescending(item => query.All(word => Has(item.Name, word)));
            IOrderedEnumerable<Item> By<T>(Func<Item, T> value, IComparer<T> comparer) =>
                IsSortedDown(side) ? first.ThenByDescending(value, comparer) : first.ThenBy(value, comparer);
            return (IsByNumber(side, column)
                ? By(item => NumberOf(item, column.Kind, isSaved: true), Comparer<int>.Default)
                : By(item => column.Kind == ColumnKind.Name ? item.Name : CellOf(item, column.Kind, isSaved: true), names)).ThenBy(item => item.Name, names).ThenBy(item => item.From, names);
        }

        // "4 teams, 1 user" goes by how many that is.
        private bool IsByNumber(Side side, Column column) => column.IsNumber || column.Kind == ColumnKind.Counts && (side == Side.What || Tree == null);

        private List<Line> TreeLines(List<Item> shown)
        {
            var isDown = IsSortedDown(Side.Who);
            IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> list, Func<T, string> value) => isDown ? list.ThenByDescending(value, StringComparer.CurrentCultureIgnoreCase) : list.ThenBy(value, StringComparer.CurrentCultureIgnoreCase);
            var names = StringComparer.CurrentCultureIgnoreCase;
            var hits = new HashSet<string>(shown.Select(item => item.Id));
            var inside = shown.SelectMany(item => item.Places.Select(place => (Place: place, Item: item)))
                .Where(pair => !Tree.Places.Any(place => place.Value?.Id == pair.Item.Id)).ToLookup(pair => pair.Place, pair => pair.Item);
            var isSearch = _find[Side.Who].Length > 0;
            var lines = new List<Line>();
            // The last ones can be a rest, such as "In no app". So they are turned around and not sorted.
            foreach (var place in isDown ? Tree.Places.Reverse() : Tree.Places)
            {
                if (GroupFilter.Length > 0 && GroupFilter != place.Key) continue;
                var own = inside[place.Key].ToList();
                var isTop = place.Value != null && hits.Contains(place.Value.Id);
                if (own.Count == 0 && !isTop) continue;
                var isOpen = isSearch || !_folded.Contains(place.Key);
                lines.Add(new Line
                {
                    Kind = isTop ? LineKind.Tick : LineKind.Node, Item = isTop ? place.Value : null, Name = place.Key, Level = 1,
                    FoldKey = own.Count > 0 ? place.Key : null, IsOpen = isOpen, Inside = own
                });
                if (!isOpen) continue;
                foreach (var group in Then(own.GroupBy(item => item.Group).OrderByDescending(group => Tree.OtherGroups.Contains(group.Key)), group => group.Key))
                {
                    var key = place.Key + "/" + group.Key;
                    var isGroupOpen = isSearch || !_folded.Contains(key);
                    var also = Tree.OtherGroups.Contains(group.Key) ? new List<string>() : group.SelectMany(item => item.Places).Distinct().Where(name => name != place.Key).ToList();
                    lines.Add(new Line
                    {
                        Kind = LineKind.Node, Name = group.Key, Level = 2, FoldKey = key, IsOpen = isGroupOpen, Inside = group.ToList(),
                        Note = also.Count == 0 ? "" : also.Count > 2 ? $"also in {also.Count:N0} other apps" : "also in " + Text.Listed(also)
                    });
                    if (isGroupOpen)
                        lines.AddRange(Then(group.OrderBy(item => item.One, names), item => item.Name)
                            .Select(item => new Line { Kind = LineKind.Tick, Item = item, Name = item.Name, Level = 3 }));
                }
            }
            return lines;
        }

        public List<Column> Columns(Side side)
        {
            var isTree = Tree != null;
            var isWho = side == Side.Who;
            var columns = new List<Column> { new Column(ColumnKind.Name, isTree && isWho ? "Name" : Text.Capital(OneOf(side)), 0) };
            if (!HasTicks(side))
            {
                var group = !isWho ? null : isTree ? Tree.GroupName : Tab.GroupHeader;
                if (group != null) columns.Add(new Column(ColumnKind.Group, group, -32));
                // The business unit says more than who has it.
                if (!isWho && FromHeader != null) columns.Add(new Column(ColumnKind.From, FromHeader, -42));
                else columns.Add(new Column(ColumnKind.Counts, Words.Counts(side), group != null ? -27 : -42));
                return columns;
            }
            if (!isWho && FromHeader != null) columns.Add(new Column(ColumnKind.From, FromHeader, 160));
            // In the tree the kind of a row says more than anything else.
            if (isTree && isWho) columns.Add(new Column(ColumnKind.One, "Type", 84));
            if (!IsNarrow) columns.Add(new Column(ColumnKind.Also, Words.Also(side), isWho ? -24 : -28));
            if (isWho && !isTree)
            {
                if (Tab.PeopleHeader != null) columns.Add(new Column(ColumnKind.People, Tab.PeopleHeader, 64, isNumber: true));
                if (Tab.GroupHeader != null && !(IsNarrow && Parts != null)) columns.Add(new Column(ColumnKind.Group, Tab.GroupHeader, 140));
            }
            if (isWho && Tab.ExtraHeader != null && !IsNarrow) columns.Add(new Column(ColumnKind.Extra, Tab.ExtraHeader, 96));
            if (!isWho && !isTree) columns.Add(new Column(ColumnKind.Holders, Tab.Label, 64, isNumber: true));
            if (Parts != null) columns.Add(new Column(ColumnKind.Parts, Parts.Header(side), 164));
            columns.Add(new Column(ColumnKind.Turn, "", 40));
            return columns;
        }

        public Fact FactOf(Item item) => Draft.FactOf(Picked, Lead ?? Side.What, item);

        /// <summary>The text of a cell. In the column of the name it is only that.</summary>
        public string Cell(Line line, ColumnKind kind)
        {
            if (kind == ColumnKind.Name) return line.Name;
            if (line.Kind == LineKind.Node)
                return line.Level == 1 ? ""
                    : kind == ColumnKind.One ? (Tree.OtherGroups.Contains(line.Name) ? "" : Tree.GroupName)
                    : kind == ColumnKind.Also ? Text.Tally(line.Inside, countsOnly: true)
                    : "";
            return line.Item == null ? "" : CellOf(line.Item, kind);
        }

        /// <param name="isSaved">As it is saved, for the order. Otherwise a tick could move its own row. The cells say what will be.</param>
        private int NumberOf(Item item, ColumnKind kind, bool isSaved = false) =>
            kind == ColumnKind.People ? item.People ?? 0
            : kind == ColumnKind.Counts ? (_whatById.TryGetValue(item.Id, out var what) && what == item ? HoldersOf(isSaved).TryGetValue(item.Id, out var holders) ? holders.Count : 0 : (isSaved ? Draft.Saved.Of(item.Id) : Draft.Wanted(item.Id)).Count)
            : HoldersOf(isSaved).TryGetValue(item.Id, out var all) ? all.Count(one => one.One == Tab.One) : 0;

        private string CellOf(Item item, ColumnKind kind, bool isSaved = false)
        {
            switch (kind)
            {
                case ColumnKind.From: return item.From;
                case ColumnKind.One: return Text.Capital(item.One);
                case ColumnKind.Also: return AlsoOf(item, isSaved);
                case ColumnKind.Holders:
                case ColumnKind.People: return NumberOf(item, kind).ToString("N0");
                case ColumnKind.Counts: return CountsOf(item, isSaved);
                case ColumnKind.Group: return item.Group;
                case ColumnKind.Extra: return item.Extra;
                case ColumnKind.Parts: return PartText(isSaved ? FactOf(item).Before : FactOf(item).Wanted);
                default: return "";
            }
        }

        /// <summary>What else it has, or who else has it. In the tree everything, because that is who can see it.</summary>
        private string AlsoOf(Item item, bool isSaved)
        {
            if (Lead == Side.What)
            {
                // What everybody has says nothing, so the rare ones go first. The business unit only where it is another one.
                var held = HoldersOf(isSaved: true);
                return Counted((isSaved ? Draft.Saved.Of(item.Id) : Draft.Wanted(item.Id)).Keys.Where(id => Tree != null || !_pickedIds.Contains(id)).Select(WhatOf).Where(one => one != null)
                    .OrderBy(one => held.TryGetValue(one.Id, out var who) ? who.Count : 0).ThenBy(one => _whatOrder[one.Id]).Select(one => one.From == item.Group ? one.Name : one.FullName), WhatOne, _find[Side.Who]);
            }
            return HoldersOf(isSaved).TryGetValue(item.Id, out var all)
                ? Counted(all.Where(one => !_pickedIds.Contains(one.Id) && (Tree != null || one.One == Tab.One)).Select(one => one.FullName), Tab.One, _find[Side.What])
                : "";
        }

        /// <summary>
        /// "14 roles: Account Auditor, Basic User, ...". The count stands in front, because the end of a long list is cut off,
        /// and so do those that are searched for.
        /// </summary>
        private static string Counted(IEnumerable<string> names, string one, string search)
        {
            const int few = 3, most = 40;
            var query = WordsIn(search);
            var all = names.OrderByDescending(name => query.Any(word => Has(name, word))).ToList();
            return $"{(all.Count > few ? Text.Plural(all.Count, one) + ": " : "")}{string.Join(", ", all.Take(most))}{(all.Count > most ? ", ..." : "")}";
        }

        private string PartText(string[][] from)
        {
            var texts = from.Where(parts => parts != null)
                .Select(parts => parts.Length > 2 ? $"{parts.Length:N0} units" : Text.Listed(parts.Select(Parts.NameOf).ToList())).Distinct().ToList();
            return texts.Count > 1 ? "Different" : texts.FirstOrDefault() ?? "";
        }

        /// <summary>What happens to a row, beside its name.</summary>
        public Run WordOf(Fact fact)
        {
            var side = Lead ?? Side.What;
            var special = Words.RowWord(fact, side, Picked, Draft);
            if (special != null) return special;
            Run Of(string text, int count, Tint tint) => new Run(Picked.Count > 1 ? $"{text}: {count:N0} of {Picked.Count:N0}" : text, tint);
            if (fact.Plus > 0) return Of(Words.RowPlus(side), fact.Plus, Tint.Gain);
            if (fact.Less > 0) return Of(Words.RowLess(side), fact.Less, Tint.Loss);
            if (fact.IsMoved) return new Run(Words.RowMoved, Tint.Gain);
            if (fact.On > 0 && fact.On < Picked.Count) return new Run($"{fact.On:N0} of {Picked.Count:N0}");
            return new Run(fact.Item.Remark, fact.Item.Mark.Length > 0 ? Tint.Loss : Tint.Plain);
        }

        /// <summary>The colour of a whole row.</summary>
        public static Tint TintOf(Fact fact) => fact.Plus > 0 ? Tint.Gain : fact.Less > 0 ? Tint.Loss : fact.IsMoved ? Tint.Gain : Tint.Plain;

        /// <summary>"4 teams, 1 user" or "3 roles".</summary>
        private string CountsOf(Item item, bool isSaved)
        {
            if (WhatOf(item.Id) != item) return Words.Holds(item, isSaved ? Draft.Saved.Of(item.Id) : Draft.Wanted(item.Id), WhatOne);
            return HoldersOf(isSaved).TryGetValue(item.Id, out var all) ? Text.Tally(all, countsOnly: true).Replace(" and ", ", ") : Words.Nobody;
        }

        public bool HasChanges(Side side, Item item)
        {
            if (side == Side.Who) return Draft.IsChanged(item.Id);
            if (_changedWhat == null) _changedWhat = new HashSet<string>(Changes.Select(change => change.WhatId));
            return _changedWhat.Contains(item.Id);
        }

        /// <summary>
        /// The whole row for a screen reader, which reads this text and the state of the checkbox. What the eye gets from
        /// colour, indent and arrows has to be said here.
        /// </summary>
        public string Spoken(Side side, Line line)
        {
            var parts = new List<string> { line.Name };
            if (line.Kind == LineKind.Heading) parts.Add("group, " + Text.Plural(line.Inside.Count, "row"));
            if (line.Kind == LineKind.Choice && line.Item.Remark.Length > 0) parts.Add(line.Item.Remark);
            if (line.Kind == LineKind.Choice && HasChanges(side, line.Item)) parts.Add("has changes");
            if (line.Kind == LineKind.Tick)
            {
                var fact = FactOf(line.Item);
                var word = WordOf(fact).Text;
                if (word.Length > 0) parts.Add(word);
                if (fact.On > 0 && fact.On < Picked.Count && !word.Contains(" of ")) parts.Add($"{fact.On:N0} of {Picked.Count:N0}");
            }
            if (line.Note.Length > 0) parts.Add(line.Note);
            if (line.Level > 0) parts.Add("level " + line.Level);
            if (line.FoldKey != null) parts.Add(line.IsOpen ? "expanded" : "collapsed");
            return string.Join(", ", parts);
        }

        /* ---- ticks ---- */

        /// <summary>Who has each of them, as saved or with the changes.</summary>
        private Dictionary<string, List<Item>> HoldersOf(bool isSaved)
        {
            var known = isSaved ? _savedHolders : _holders;
            if (known != null) return known;
            known = new Dictionary<string, List<Item>>();
            foreach (var item in AllWho)
            foreach (var id in (isSaved ? Draft.Saved.Of(item.Id) : Draft.Wanted(item.Id)).Keys)
            {
                if (!known.TryGetValue(id, out var all)) known[id] = all = new List<Item>();
                all.Add(item);
            }
            return isSaved ? _savedHolders = known : _holders = known;
        }

        public List<Change> Changes => _changes ?? (_changes = Draft.Changes(AllWho));

        public int Total => Rules.CountOf(Changes);

        public bool IsReady => Total > 0 && Problem() == null;

        /// <summary>Several rows follow the first one, so that they end up alike.</summary>
        public void Toggle(IReadOnlyList<Item> items)
        {
            if (items.Count == 0 || Lead == null) return;
            var isOn = items.Count == 1 ? (bool?)null : FactOf(items[0]).On < Picked.Count;
            foreach (var item in items) Draft.Toggle(Picked, Lead.Value, FactOf(item), isOn);
            Touched();
        }

        /// <summary>Ticks that the filters of this side hide. Without them the list would look as if there were no more.</summary>
        public int HiddenTicks(Side side)
        {
            if (!HasTicks(side) || !IsFiltered(side)) return 0;
            var shown = new HashSet<Item>(Shown(side));
            return Source(side).Where(item => !shown.Contains(item)).Select(FactOf).Count(fact => fact.On > 0 || fact.Less > 0);
        }

        /// <summary>Whether a row can be ticked together with the others. Nobody wants the same role from every business unit.</summary>
        public static bool CanTickAll(IReadOnlyCollection<Item> items) =>
            items.Count > 1 && (items.All(item => item.From.Length == 0) || items.Select(item => item.Name).Distinct().Count() == items.Count);

        public bool IsFull(IEnumerable<Item> items) => items.All(item => FactOf(item).On == Picked.Count);

        public void ToggleAll(IReadOnlyList<Item> items)
        {
            var isOn = !IsFull(items);
            foreach (var item in items) Draft.Toggle(Picked, Lead.Value, FactOf(item), isOn);
            Touched();
        }

        public void Discard()
        {
            Draft.Clear();
            Touched();
        }

        private IEnumerable<(Item Who, Item What)> PairsOf(Item ticked) =>
            Picked.Select(one => Lead == Side.What ? (Who: ticked, What: one) : (Who: one, What: ticked)).Where(pair => Draft.Wanted(pair.Who.Id).ContainsKey(pair.What.Id));

        /// <summary>Where a ticked row can come from, and whether all that are picked have it from there.</summary>
        public List<(string Id, string Name, bool IsOn)> PartsFor(Item ticked)
        {
            var pairs = PairsOf(ticked).ToList();
            return pairs.SelectMany(pair => Parts.Options(pair.What)).GroupBy(option => option.Key).Select(option => option.First())
                .Select(option => (option.Key, option.Value, pairs.All(pair => Draft.Wanted(pair.Who.Id).PartsOf(pair.What.Id).Contains(option.Key))))
                .OrderBy(option => option.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public void SetPart(Item ticked, string part, bool isOn)
        {
            foreach (var (who, what) in PairsOf(ticked).ToList())
            {
                if (Parts.Options(what).All(option => option.Key != part)) continue;
                var parts = Draft.Wanted(who.Id).PartsOf(what.Id).Where(one => one != part);
                Draft.Set(who.Id, Draft.Wanted(who.Id).With(what.Id, (isOn ? parts.Concat(new[] { part }) : parts).ToArray()));
            }
            Touched();
        }

        /// <summary>
        /// Gives every picked team exactly the roles of another one. From its own business unit becomes from their own one. What is
        /// not in the list stays as it is: nobody could see that it goes.
        /// </summary>
        public void GiveSame(Item model)
        {
            var from = Draft.Wanted(model.Id);
            foreach (var who in Picked)
            {
                var row = new Row();
                foreach (var pair in Draft.Wanted(who.Id).Where(pair => WhatOf(pair.Key) == null)) row[pair.Key] = pair.Value;
                foreach (var pair in from)
                {
                    var what = WhatOf(pair.Key);
                    if (what == null) continue;
                    var isOwn = Rules.Fresh != null && Row.IsSame(pair.Value, Rules.Fresh(model, what));
                    var own = WhatOf(Rules.Alike?.Invoke(who, model, pair.Key) ?? pair.Key) ?? what;
                    row = row.With(own.Id, Draft.Saved.Of(who.Id).PartsOf(own.Id) ?? (isOwn ? Rules.Fresh(who, own) : pair.Value));
                }
                Draft.Set(who.Id, row);
            }
            Touched();
        }

        /// <summary>Everything by name, for "Go to anything".</summary>
        public List<Hit> Hits(string query, int limit = 60)
        {
            // "sales europe" finds the role Salesperson of the business unit Europe.
            var words = WordsIn(query);
            bool Fits(Item item) => words.All(word => Has(item.Name, word) || Has(item.From, word));
            var what = What.Where(Fits).OrderByDescending(item => item.IsFirst).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.From, StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new Hit(Side.What, item, item.From.Length > 0 ? $"{item.One}, {item.From}" : item.One, null));
            return what.Concat(Tabs.SelectMany(tab => tab.Items.Where(Fits).Select(item => new Hit(Side.Who, item, item.Group.Length > 0 ? $"{item.One}, {item.Group}" : item.One, tab)))).Take(limit).ToList();
        }

        /// <summary>Those whose roles could be taken over.</summary>
        public List<Hit> Models(string query, int limit = 60) =>
            Tab.Items.Where(item => !IsPicked(item) && item.Name.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                .Take(limit).Select(item => new Hit(Side.Who, item, string.Join(", ", new[] { item.Group, CountsOf(item, isSaved: false) }.Where(part => part.Length > 0)), Tab)).ToList();

        /* ---- the sentence ---- */

        public Sentence Say()
        {
            var sentence = new Sentence();
            var waiting = (IReadOnlyList<Change>)Changes;
            if (Lead == null)
            {
                sentence.Title = sentence.ShortTitle = new[] { new Run(Words.StartTitle) };
                sentence.Detail = Words.StartText;
            }
            else
            {
                var side = Lead.Value;
                var said = new Said
                {
                    Side = side, Picked = Picked, Draft = Draft, WhatOf = WhatOf,
                    Facts = (side == Side.What ? AllWho : What).Select(FactOf).ToList(),
                    Changes = Changes.Where(change => _pickedIds.Contains(side == Side.What ? change.WhatId : change.Who.Id)).ToList()
                };
                sentence.Title = Words.Title(said) ?? TitleOf(said);
                sentence.ShortTitle = TitleOf(said, countsOnly: true);
                (sentence.Loss, sentence.Detail) = Words.Detail(said);
                // Where a whole row counts as one change, the rest of it is none that waits.
                var rows = new HashSet<Item>(Rules.Count == null ? Enumerable.Empty<Item>() : said.Changes.Select(change => change.Who));
                waiting = Changes.Except(said.Changes).Where(change => !rows.Contains(change.Who)).ToList();
            }
            var problem = Problem();
            if (problem != null) (sentence.Loss, sentence.Detail) = (problem, "");
            if (waiting.Count > 0)
            {
                sentence.Waiting = Text.Plural(Rules.CountOf(waiting), Lead == null ? "change" : "other change") + " waiting";
                sentence.WaitingLoss = Words.Loss(waiting, Draft);
            }
            return sentence;
        }

        private List<Run> TitleOf(Said said, bool countsOnly = false)
        {
            var one = Picked[0].One;
            var plus = said.Facts.Where(fact => fact.Plus > 0).ToList();
            var less = said.Facts.Where(fact => fact.Less > 0).ToList();
            var moved = said.Facts.Where(fact => fact.IsMoved && fact.Plus == 0 && fact.Less == 0).ToList();
            bool Gains(Fact fact, int i) => fact.Wanted[i] != null && fact.Before[i] == null;
            bool Loses(Fact fact, int i) => fact.Wanted[i] == null && fact.Before[i] != null;
            var all = Enumerable.Range(0, Picked.Count).ToList();
            var touched = all.Count(i => plus.Any(fact => Gains(fact, i)) || less.Any(fact => Loses(fact, i)));
            var isMany = Picked.Count > 1;
            var isPart = isMany && touched > 0 && touched < Picked.Count;
            // Some only gain, others only lose. One verb for all of them would be wrong.
            var isUneven = isMany && plus.Count > 0 && less.Count > 0 && all.Any(i => plus.Any(fact => Gains(fact, i)) != less.Any(fact => Loses(fact, i)));
            var subject = !isMany ? Picked[0].FullName : isPart && !isUneven ? $"{touched:N0} of {Text.Plural(Picked.Count, one)}" : Text.Plural(Picked.Count, one);
            if (isUneven)
                return new List<Run>
                {
                    new Run(subject + ": "), new Run($"{plus.Sum(fact => fact.Plus):N0} added", Tint.Gain), new Run(", "), new Run($"{less.Sum(fact => fact.Less):N0} removed", Tint.Loss)
                };

            string Verb((string One, string Many) verb) => isMany && !(isPart && touched == 1) ? verb.Many : verb.One;
            var more = said.Side == Side.What && said.Facts.Any(fact => fact.Was) ? "more " : "";
            var phrases = new List<(string Verb, Run Names)>();
            if (plus.Count > 0) phrases.Add((Verb(Words.Plus(said.Side)), new Run(Text.Tally(plus.Select(fact => fact.Item), countsOnly, more), Tint.Gain)));
            if (less.Count > 0) phrases.Add((Verb(Words.Less(said.Side)), new Run(Text.Tally(less.Select(fact => fact.Item), countsOnly), Tint.Loss)));
            if (moved.Count > 0) phrases.Add((Verb(("changes", "change")) + " the business unit for", new Run(Text.Tally(moved.Select(fact => fact.Item), countsOnly), Tint.Gain)));
            if (phrases.Count == 0) return new List<Run> { new Run($"{subject} {Words.Idle(said)}") };

            var runs = new List<Run> { new Run(subject + " ") };
            for (var i = 0; i < phrases.Count; i++)
            {
                runs.Add(new Run($"{(i == 0 ? "" : i == phrases.Count - 1 ? " and " : ", ")}{phrases[i].Verb} "));
                runs.Add(phrases[i].Names);
            }
            return runs;
        }
    }
}
