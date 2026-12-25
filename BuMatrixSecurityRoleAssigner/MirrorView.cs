using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using AddonMirror;
using Count = AddonMirror.Text;

namespace AddonLook
{
    /// <summary>
    /// The screen of the Mirror design: a sentence that says what will happen, and two sides that face each other. The one
    /// that was picked from steps back, the other one is the sheet to work on. What it shows is in <see cref="MirrorModel"/>.
    /// The same file in every XrmToolBox tool: change it in the design, not here.
    /// </summary>
    internal sealed class MirrorView : Panel
    {
        private readonly Headline _headline = new Headline();
        private readonly List<(LookButton Button, Func<bool> IsShown)> _buttons = new List<(LookButton, Func<bool>)>();
        private readonly LookButton _review = new LookButton { IsPrimary = true };
        private readonly LookButton _discard = new LookButton { Text = "&Discard" };
        private readonly LookButton _same = new LookButton { Glyph = Glyph.None };
        private readonly MirrorPane _what;
        private readonly MirrorPane _who;
        private readonly Panel _blank = new Panel { Visible = false };
        private readonly Headline _blankText = new Headline { IsCentred = true };
        private LookButton _blankButton;
        private MessageLine _message;

        public MirrorView(MirrorModel model)
        {
            Model = model;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            Look.Follow(this, () => BackColor = Look.IsOn ? Look.Ground : SystemColors.Control);

            _what = new MirrorPane(this, Side.What);
            _who = new MirrorPane(this, Side.Who);

            var goTo = new LookButton { Text = "&Go to anything   Ctrl K", AccessibleName = "Go to anything, Ctrl K", IsQuiet = true };
            goTo.Click += (s, e) => GoTo();
            var back = new LookButton { Text = model.Words.StartTitle };
            back.Click += (s, e) => Restart();
            _same.Click += (s, e) => GiveSame();
            _discard.Click += (s, e) => AskDiscard();
            _review.Click += (s, e) => Review();
            _buttons.Add((goTo, () => true));
            _buttons.Add((back, () => Model.Lead == Side.Who));
            _buttons.Add((_same, () => Model.Lead == Side.Who && _same.Text.Length > 0));
            _buttons.Add((_discard, () => Model.Total > 0));
            _buttons.Add((_review, () => true));

            Controls.Add(_headline);
            foreach (var (button, _) in _buttons) Controls.Add(button);
            Controls.Add(_what);
            Controls.Add(_who);
            _blank.Controls.Add(_blankText);
            Controls.Add(_blank);
            for (var i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
            Reload();
        }

        public MirrorModel Model { get; }

        /// <summary>The changes are ready to be asked about and written.</summary>
        public event EventHandler ReviewClicked;

        /// <summary>Something was picked, ticked or discarded. Not while the tool itself loads.</summary>
        public event EventHandler Changed;

        /// <summary>This scope got another value. The tool may have to read what is in it, and calls <see cref="Reload"/> then.</summary>
        public event Action<Scope> ScopePicked;

        /// <summary>Offers to give the picked rows the same as another one, such as "Same roles as...". Empty: not in this tool.</summary>
        public string SameLabel
        {
            get => _same.Text;
            set => _same.Text = value;
        }

        /// <summary>One more button for what is picked, such as one that opens another tool.</summary>
        public void AddAction(LookButton button, Func<bool> isShown)
        {
            _buttons.Insert(_buttons.Count - 2, (button, isShown));
            Controls.Add(button);
            for (var i = 0; i < _buttons.Count; i++) _buttons[i].Button.TabIndex = i + 1;
            ShowWords();
        }

        /// <summary>A result or an error stands below the sentence.</summary>
        public void SetMessageLine(MessageLine line)
        {
            _message = line;
            line.Dock = DockStyle.None;
            Controls.Add(line);
            line.TabIndex = _buttons.Count;
            line.VisibleChanged += (s, e) => PerformLayout();
            line.SizeChanged += (s, e) => PerformLayout();
        }

        /// <summary>Before anything is loaded, or after a switch: takes the place of everything.</summary>
        /// <param name="button">What to do next, such as Load. Always the same one.</param>
        public void ShowBlank(string title, string text, LookButton button)
        {
            if (_blankButton == null)
            {
                _blankButton = button;
                _blank.Controls.Add(button);
            }
            _blankText.Say(new[] { new Run(title) }, null, new[] { new Run(text) });
            SetBlank(true);
        }

        private void SetBlank(bool isBlank)
        {
            _blank.Visible = isBlank;
            _headline.Visible = _what.Visible = _who.Visible = !isBlank;
            ShowWords();
        }

        /// <summary>After <see cref="MirrorModel.Load"/>, <see cref="MirrorModel.Rebase"/> or anything else that the tool changed in the model.</summary>
        /// <param name="keepsPlace">Stays on the same row, for the second look before a review and after a write.</param>
        public void Reload(bool keepsPlace = false)
        {
            SetBlank(false);
            _what.ShowRows(keepsPlace);
            _who.ShowRows(keepsPlace);
        }

        /* ---- what the user does ---- */

        internal void OnPicked()
        {
            var answer = PaneOf(MirrorModel.Other(Model.Lead ?? Side.Who));
            answer.ShowRows();
            PaneOf(MirrorModel.Other(answer.Side)).ShowRole();
            ShowWords();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The same rows, but other ticks and numbers.</summary>
        internal void ShowTicks()
        {
            _what.ShowTicks();
            _who.ShowTicks();
            ShowWords();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>For the scopes that have another value than before.</summary>
        internal void OnScopesPicked(Dictionary<Scope, string> before)
        {
            foreach (var pair in before.Where(pair => pair.Key.Value != pair.Value)) ScopePicked?.Invoke(pair.Key);
        }

        internal Dictionary<Scope, string> ScopeValues() => Model.WhatScopes.Concat(Model.WhoScopes).ToDictionary(scope => scope, scope => scope.Value);

        /// <summary>Picks one from wherever it is, and goes there.</summary>
        public void Show(Side side, Item item, Tab tab = null)
        {
            var before = ScopeValues();
            Model.Show(side, item, tab);
            Reload();
            PaneOf(side).FocusList();
            OnScopesPicked(before);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Restart()
        {
            Model.Pick(Side.What, new Item[0]);
            Reload();
            _what.FocusList();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Puts the keyboard into the list to work on.</summary>
        public void FocusList() => PaneOf(Model.Lead == null ? Side.What : MirrorModel.Other(Model.Lead.Value)).FocusList();

        private void GoTo()
        {
            var hit = Finder.Ask(FindForm(), "Go to anything", query => Model.Hits(query).Select(one => new Found(one.Item.Name, one.Note, one)).ToList())?.Value as Hit;
            if (hit != null) Show(hit.Side, hit.Item, hit.Tab);
        }

        /// <summary>There is no way back, so one click alone does nothing.</summary>
        private void AskDiscard()
        {
            var menu = new Menu();
            menu.Add("Discard " + Count.Plural(Model.Total, "change"), () =>
            {
                Model.Discard();
                ShowTicks();
                FocusList();
            });
            menu.Add("Keep", () => { });
            menu.Show(_discard, new Point(0, _discard.Height + this.Px(2)));
        }

        private void GiveSame()
        {
            var hit = Finder.Ask(FindForm(), $"Same {Count.Many(Model.WhatOne)} as which {Model.Tab.One}?", query => Model.Models(query).Select(one => new Found(one.Item.Name, one.Note, one)).ToList())?.Value as Hit;
            if (hit == null) return;
            Model.GiveSame(hit.Item);
            ShowTicks();
            FocusList();
        }

        private void Review()
        {
            if (Model.IsReady) ReviewClicked?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The keys of the whole tool. Call it first in its ProcessCmdKey, so that they also work from the toolbar.</summary>
        public bool HandleKey(Keys keys)
        {
            if (_blank.Visible || !Enabled) return false;
            var zone = _what.ContainsFocus ? 0 : _who.ContainsFocus ? 1 : 2;
            switch (keys)
            {
                case Keys.Control | Keys.K:
                    GoTo();
                    return true;
                case Keys.Control | Keys.F:
                    (zone == 1 ? _who : zone == 0 ? _what : PaneOf(Model.Lead == null ? Side.What : MirrorModel.Other(Model.Lead.Value))).FocusFind();
                    return true;
                case Keys.Control | Keys.Enter:
                    Review();
                    return true;
                case Keys.F6:
                case Keys.F6 | Keys.Shift:
                    var next = (zone + (keys == Keys.F6 ? 1 : 2)) % 3;
                    if (next == 2) _review.Focus();
                    else (next == 0 ? _what : _who).FocusList();
                    return true;
                case Keys.Escape:
                    if (zone < 2 && (zone == 0 ? _what : _who).ClearFind()) return true;
                    if (Model.Lead == null || !ContainsFocus) return false;
                    Restart();
                    return true;
                default:
                    return false;
            }
        }

        private MirrorPane PaneOf(Side side) => side == Side.What ? _what : _who;

        /* ---- drawing ---- */

        private void ShowWords()
        {
            var isBlank = _blank.Visible;
            if (!isBlank)
            {
                var sentence = Model.Say();
                _headline.Say(sentence.Title, sentence.ShortTitle, sentence.Below);
            }
            _review.Text = Model.Total > 0 ? $"&Review {Count.Plural(Model.Total, "change")}" : "No changes yet";
            _review.IsReady = Model.IsReady;
            foreach (var (button, isShown) in _buttons) button.Visible = !isBlank && isShown();
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Width < 50 || Height < 50) return;
            int edge = this.Px(Width < this.Px(900) ? 14 : 22), gap = this.Px(8), row = this.Px(34), top = this.Px(12);
            if (_blank.Visible)
            {
                _blank.SetBounds(0, 0, Width, Height);
                var line = HasMessage ? PlaceMessage(edge, top) : 0;
                var width = Math.Min(Width - 2 * edge, this.Px(620));
                var high = _blankText.FixedHeight + this.Px(14);
                var at = Math.Max(line, (Height - high - row) * 2 / 5);
                _blankText.SetBounds((Width - width) / 2, at, width, high);
                _blankButton?.SetBounds((Width - _blankButton.Wanted.Width) / 2, at + high + gap, _blankButton.Wanted.Width, row);
                return;
            }

            var shown = _buttons.Where(each => each.Button.Visible).Select(each => each.Button).ToList();
            // As if there were changes already. Otherwise the first tick could move the lists.
            var reserved = shown.Sum(button => button.Wanted.Width + gap) + (_discard.Visible ? 0 : _discard.Wanted.Width + gap);
            var isStacked = Width - 2 * edge - reserved < Math.Max(this.Px(330), Width * 38 / 100);
            var height = _headline.FixedHeight;
            _headline.SetBounds(edge, top, Width - 2 * edge - (isStacked ? 0 : shown.Sum(button => button.Wanted.Width + gap) + this.Px(12)), height);
            var right = Width - edge;
            var buttonTop = isStacked ? top + height + this.Px(2) : top + this.Px(1);
            foreach (var button in shown.AsEnumerable().Reverse())
            {
                var width = Math.Min(button.Wanted.Width, Width - 2 * edge);
                if (right - width < edge)
                {
                    right = Width - edge;
                    buttonTop += row + gap;
                }
                right -= width;
                button.SetBounds(right, buttonTop, width, row);
                right -= gap;
            }
            top = Math.Max(top + height, isStacked ? buttonTop + row : 0) + this.Px(12);
            if (HasMessage) top = PlaceMessage(edge, top);

            int space = this.Px(12), room = Width - 2 * edge - space, bottom = Height - this.Px(16);
            var isWide = Model.Lead == Side.Who;
            var small = room * 10 / (Width < this.Px(1080) ? 28 : 32);
            var left = isWide ? room - small : small;
            _what.SetBounds(edge, top, left, Math.Max(this.Px(60), bottom - top));
            _who.SetBounds(edge + left + space, top, room - left, Math.Max(this.Px(60), bottom - top));
        }

        // Not Visible: that is false as long as the tool itself is hidden.
        private bool HasMessage => _message != null && _message.IsShown;

        private int PlaceMessage(int edge, int top)
        {
            _message.SetBounds(edge, top, Width - 2 * edge, _message.Height);
            _message.BringToFront();
            return top + _message.Height + this.Px(10);
        }
    }

    /// <summary>
    /// The sentence and the line below it. Always as high as before, so that a longer sentence moves no list: it gets
    /// smaller letters instead.
    /// </summary>
    internal sealed class Headline : Label
    {
        private static readonly Font[] Sizes = { Look.Headline, new Font(Look.StrongFamily, 14.5f), new Font(Look.StrongFamily, 12f) };
        private IReadOnlyList<Run> _title = new Run[0], _shortTitle = new Run[0];
        private IReadOnlyList<Run> _below = new Run[0];

        public Headline()
        {
            AutoSize = false;
            UseMnemonic = false;
            // Narrator and NVDA read a new text of a live region out.
            LiveSetting = AutomationLiveSetting.Polite;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public bool IsCentred { get; set; }

        /// <summary>Two lines of the smallest title, or one of the largest, and the line below.</summary>
        public int FixedHeight => Math.Max(2 * Sizes[2].Height, Sizes[0].Height) + Look.Body.Height + this.Px(6);

        /// <param name="shortTitle">For when <paramref name="title"/> does not fit, or null. A screen reader always gets the title.</param>
        public void Say(IReadOnlyList<Run> title, IReadOnlyList<Run> shortTitle, IReadOnlyList<Run> below)
        {
            _title = title;
            _shortTitle = shortTitle ?? title;
            _below = below;
            var text = string.Join(". ", new[] { title, below }.Select(runs => string.Concat(runs.Select(run => run.Text))).Where(part => part.Length > 0));
            if (text != Text) Text = text;
            Invalidate();
        }

        private static Color InkOf(Tint tint) => !Look.IsOn ? SystemColors.WindowText : tint == Tint.Gain ? Look.Gain : tint == Tint.Loss ? Look.Loss : Look.Ink;

        protected override void OnPaint(PaintEventArgs e)
        {
            Look.Fill(e.Graphics, Parent?.BackColor ?? Look.Ground, ClientRectangle);
            var below = Broken(_below, Look.Body);
            var (lines, font) = Fitting(below.Count);
            var top = 0;
            foreach (var line in lines) PaintLine(e.Graphics, line, font, ref top, run => InkOf(run.Tint));
            top += this.Px(IsCentred ? 8 : 3);
            foreach (var line in Cut(below, Math.Max(1, (Height - top) / Look.Body.Height))) PaintLine(e.Graphics, line, Look.Body, ref top, run => run.Tint == Tint.Loss ? InkOf(Tint.Loss) : Look.IsOn ? Look.InkMuted : SystemColors.WindowText);
        }

        /// <summary>
        /// The end of the title says what somebody loses, so it is never cut off without a sign. What does not fit
        /// in the smallest size says numbers for names, and after that the name in front gets shorter.
        /// </summary>
        private (List<List<Run>> Lines, Font Font) Fitting(int linesBelow)
        {
            var smallest = Sizes[Sizes.Length - 1];
            foreach (var title in new[] { _title, _shortTitle })
            foreach (var font in Sizes)
            {
                var lines = Broken(title, font);
                if (lines.Count * font.Height + linesBelow * Look.Body.Height + this.Px(3) <= Height) return (lines, font);
            }
            foreach (var title in new[] { _title, _shortTitle })
            {
                var lines = Broken(title, smallest);
                if (lines.Count <= 2) return (lines, smallest);
            }
            var name = _shortTitle[0].Text.TrimEnd();
            var rest = _shortTitle.Skip(1).ToList();
            for (var length = name.Length - 1; length > 0 && rest.Count > 0; length--)
            {
                var lines = Broken(new[] { new Run(name.Substring(0, length).TrimEnd() + "\u2026 ", _shortTitle[0].Tint) }.Concat(rest).ToList(), smallest);
                if (lines.Count <= 2) return (lines, smallest);
            }
            return (Cut(Broken(_shortTitle, smallest), 2), smallest);
        }

        /// <summary>The first lines, with dots if there are more.</summary>
        private static List<List<Run>> Cut(List<List<Run>> lines, int count)
        {
            if (lines.Count <= count) return lines;
            var line = lines[count - 1];
            var last = line[line.Count - 1];
            line[line.Count - 1] = new Run(last.Text.TrimEnd() + "\u2026", last.Tint);
            return lines.Take(count).ToList();
        }

        private void PaintLine(Graphics g, List<Run> line, Font font, ref int top, Func<Run, Color> ink)
        {
            var left = IsCentred ? Math.Max(0, (Width - line.Sum(run => Draw.WidthOf(run.Text, font))) / 2) : this.Px(1);
            foreach (var run in line)
            {
                var width = Draw.WidthOf(run.Text, font);
                Look.Text(g, run.Text, font, ink(run), new Rectangle(left, top, Math.Min(width + this.Px(4), Width - left), font.Height));
                left += width;
            }
            top += font.Height;
        }

        /// <summary>Breaks the coloured pieces into lines.</summary>
        private List<List<Run>> Broken(IReadOnlyList<Run> runs, Font font)
        {
            var lines = new List<List<Run>> { new List<Run>() };
            var used = 0;
            foreach (var run in runs)
            {
                var piece = "";
                foreach (var word in System.Text.RegularExpressions.Regex.Matches(run.Text, @"\s*\S+\s*").Cast<System.Text.RegularExpressions.Match>().Select(match => match.Value))
                {
                    if (used > 0 && used + Draw.WidthOf(piece + word.TrimEnd(), font) > Width)
                    {
                        if (piece.Length > 0) lines.Last().Add(new Run(piece, run.Tint));
                        lines.Add(new List<Run>());
                        piece = "";
                        used = 0;
                    }
                    piece += word;
                    if (used == 0) used = 1;
                }
                if (piece.Length == 0) continue;
                lines.Last().Add(new Run(piece, run.Tint));
                used += Draw.WidthOf(piece, font);
            }
            return lines.Where(line => line.Count > 0).ToList();
        }
    }

    /// <summary>One side: its title or tabs, search, filters and list.</summary>
    internal sealed class MirrorPane : Panel
    {
        /// <summary>A longer list of choices opens with a search.</summary>
        private const int MenuLimit = 12;

        private readonly MirrorView _view;
        private readonly MirrorModel _model;
        private readonly Label _title = new Label { AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Segments _tabs;
        private readonly FindBox _find = new FindBox();
        private readonly List<FilterButton> _filters = new List<FilterButton>();
        private readonly ChoiceList _choices;
        private readonly TickList _ticks;
        private readonly LinkButton _foldAll = new LinkButton();
        private readonly LinkButton _tickAll = new LinkButton();
        private readonly Label _tip = new Label { AutoSize = false, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label _none = new Label { AutoSize = false, UseMnemonic = false };
        private readonly LinkButton _clear = new LinkButton { Text = "Clear filters" };
        private readonly LinkButton _showAll = new LinkButton { Text = "Show all", Visible = false };
        private bool _isShowing;

        public MirrorPane(MirrorView view, Side side)
        {
            _view = view;
            _model = view.Model;
            Side = side;
            DoubleBuffered = true;
            ResizeRedraw = true;
            _title.Font = Look.Section;
            _tip.Font = Look.Small;
            _none.Font = Look.Body;
            _none.TextAlign = ContentAlignment.TopLeft;

            if (side == Side.Who)
            {
                if (_model.Tree != null) _tabs = new Segments(new[] { "All" }.Concat(_model.Tree.Kinds.Select(kind => kind.Value)), index =>
                {
                    _model.Filter(kind: index == 0 ? "" : _model.Tree.Kinds[index - 1].Key);
                    ShowRows();
                });
                else _tabs = new Segments(_model.Tabs.Select(tab => tab.Label), index =>
                {
                    _model.SwitchTab(_model.Tabs[index]);
                    _view.Reload();
                });
            }

            _choices = new ChoiceList(_model, side);
            _choices.Picked += (s, e) => _view.OnPicked();
            _choices.Arranged += (s, e) => ShowLinks();
            _ticks = new TickList(_model, side) { Visible = false };
            _ticks.Ticked += (s, e) => _view.ShowTicks();
            _ticks.Turned += item => _view.Show(side, item);
            _ticks.Arranged += (s, e) => ShowLinks();
            _find.TextChanged += (s, e) =>
            {
                if (_isShowing) return;
                _model.Find(side, _find.Text);
                ShowRows();
            };
            _find.Box.KeyDown += (s, e) =>
            {
                if (e.KeyData != Keys.Down && e.KeyData != Keys.Enter) return;
                e.Handled = e.SuppressKeyPress = true;
                FocusList();
            };
            _foldAll.Click += (s, e) =>
            {
                _model.FoldAll();
                _ticks.Fill();
                ShowLinks();
            };
            _tickAll.Click += (s, e) => _ticks.TickAllShown();
            foreach (var clear in new[] { _clear, _showAll })
                clear.Click += (s, e) =>
                {
                    var before = _view.ScopeValues();
                    _model.ClearFilters(side);
                    ShowRows();
                    FocusFind();
                    _view.OnScopesPicked(before);
                };

            foreach (var scope in _model.ScopesOf(side))
                AddFilter(() => scope.Options.Count > 0 ? scope.Label : null, () => scope.Options.ToList(), () => scope.Value ?? "", id =>
                {
                    var before = _view.ScopeValues();
                    scope.Value = id;
                    _view.OnScopesPicked(before);
                });
            if (side == Side.Who)
            {
                AddFilter(() => _model.Tab.Filter, () => _model.Groups().Select(Same).ToList(), () => _model.GroupFilter, id => _model.Filter(group: id));
                if (_model.Tree?.States != null) AddFilter(() => _model.Lead == Side.What ? "Any state" : null, () => _model.Tree.States.Keys.Select(Same).ToList(), () => _model.StateFilter, id => _model.Filter(state: id));
            }

            var all = new List<Control> { _title };
            if (_tabs != null) all.Add(_tabs);
            all.AddRange(new Control[] { _foldAll, _tickAll, _find });
            all.AddRange(_filters);
            all.AddRange(new Control[] { _none, _clear, _choices, _ticks, _tip, _showAll });
            for (var i = 0; i < all.Count; i++) all[i].TabIndex = i;
            Controls.AddRange(all.ToArray());
            Look.Follow(this, ShowRole);
        }

        public Side Side { get; }

        private RowList List => _model.HasTicks(Side) ? (RowList)_ticks : _choices;

        private static KeyValuePair<string, string> Same(string name) => new KeyValuePair<string, string>(name, name);

        /// <param name="label">What it says without a choice. Null while there is nothing to filter.</param>
        private void AddFilter(Func<string> label, Func<List<KeyValuePair<string, string>>> options, Func<string> value, Action<string> pick)
        {
            var button = new FilterButton();
            void Pick(string id)
            {
                if (id == value()) return;
                pick(id);
                ShowRows();
            }
            button.Click += (s, e) =>
            {
                // The click can still arrive after there is nothing left to filter.
                if (label() == null) return;
                var all = new[] { new KeyValuePair<string, string>("", label()) }.Concat(options()).ToList();
                if (all.Count > MenuLimit)
                {
                    var found = Finder.Ask(FindForm(), "Search " + label().ToLower(), query => all.Where(one => MirrorModel.WordsIn(query).All(word => MirrorModel.Has(one.Value, word)))
                        .Select(one => new Found(one.Value, one.Key == value() ? "chosen" : "", one.Key)).ToList());
                    if (found != null) Pick((string)found.Value);
                    return;
                }
                var menu = new Menu();
                foreach (var one in all) menu.Add(one.Value, () => Pick(one.Key), isChecked: one.Key == value());
                menu.Show(button, new Point(0, button.Height + this.Px(2)));
            };
            button.Refresh = () =>
            {
                var name = label();
                button.IsShown = name != null;
                var chosen = value();
                button.Say(name ?? "", chosen.Length == 0 ? null : options().Where(one => one.Key == chosen).Select(one => one.Value).FirstOrDefault() ?? chosen);
            };
            _filters.Add(button);
        }

        /// <summary>Another selection, filter or order: draws everything here again.</summary>
        public void ShowRows(bool keepsPlace = false)
        {
            ShowRole();
            // The one that is not shown gets empty.
            if (_model.HasTicks(Side) && keepsPlace) _ticks.FillAgain();
            else _ticks.Fill();
            _choices.Fill();
            ShowLinks();
            // What the other side says does not depend on this one, but both know the search.
        }

        public void ShowTicks()
        {
            _choices.Redraw();
            _ticks.Redraw();
            ShowLinks();
        }

        /// <summary>Whether this side is picked from or works.</summary>
        public void ShowRole()
        {
            _isShowing = true;
            var isSheet = _model.Lead == null ? Side == Side.What : _model.Lead != Side;
            BackColor = Look.IsOn ? Look.Ground : SystemColors.Control;
            var ground = !Look.IsOn ? SystemColors.Control : isSheet ? Look.Surface : Look.Ground;
            _isSheet = isSheet;
            _title.Text = _model.LabelOf(Side);
            _title.AccessibleName = _title.Text;
            foreach (var label in new[] { _title, _tip, _none })
            {
                label.BackColor = ground;
                label.ForeColor = !Look.IsOn ? SystemColors.ControlText : label == _title ? Look.Ink : Look.InkMuted;
            }
            foreach (var part in Controls.OfType<IGrounded>()) part.Ground = ground;
            _choices.Ground = _ticks.Ground = ground;
            _tabs?.Show(_model.Tree != null ? _model.Tree.Kinds.ToList().FindIndex(kind => kind.Key == _model.KindFilter) + 1 : _model.Tabs.ToList().IndexOf(_model.Tab));

            var label1 = _model.LabelOf(Side).ToLower();
            _find.Say(_model.HasTicks(Side) ? "Search all columns" : $"Search {_model.Source(Side).Count:N0} {label1}{(Side == Side.What && _model.FromHeader != null ? " or " + Count.Many(_model.FromHeader.ToLower()) : "")}", "Search " + label1);
            if (_find.Text.Trim() != _model.FindOf(Side)) _find.Text = _model.FindOf(Side);
            foreach (var filter in _filters) filter.Refresh();
            _choices.AccessibleName = _ticks.AccessibleName = _model.LabelOf(Side);
            _choices.Visible = !_model.HasTicks(Side);
            _ticks.Visible = _model.HasTicks(Side);
            _hint = !_model.HasTicks(Side) ? "Ctrl or Shift selects several"
                : $"Space ticks. The arrow or Enter {(Side == Side.Who ? $"shows all {Count.Many(_model.WhatOne)} of that" : "goes to that")} {(_model.Tree != null && Side == Side.Who ? "entry" : _model.OneOf(Side))}.";
            _isShowing = false;
            PerformLayout();
            Invalidate();
        }

        private bool _isSheet;

        /// <summary>What the keys do.</summary>
        private string _hint = "";

        private void ShowLinks()
        {
            var hasTicks = _model.HasTicks(Side);
            _foldAll.Text = _model.IsAnyFolded ? "Expand all" : "Collapse all";
            _foldAll.Visible = hasTicks && Side == Side.Who && _model.Tree != null && _model.SortColumn(Side).Kind == ColumnKind.Name && _model.FindOf(Side).Length == 0;
            var all = hasTicks && _model.IsFiltered(Side) ? _ticks.AllShown() : new List<Item>();
            _tickAll.Text = $"{(all.Count > 0 && _model.IsFull(all) ? "Untick" : "Tick")} all {all.Count:N0} shown";
            _tickAll.Visible = MirrorModel.CanTickAll(all);

            var hidden = _model.HiddenTicks(Side);
            _tip.Text = hidden > 0 ? $"{hidden:N0} more with a tick {(hidden == 1 ? "is" : "are")} hidden by the filters." : _hint;
            _showAll.Visible = hidden > 0;

            var isEmpty = List.VirtualListSize == 0;
            _none.Text = _model.Source(Side).Count == 0 ? $"There are no {_model.LabelOf(Side).ToLower()} that you can see." : "Nothing matches.";
            _none.Visible = isEmpty;
            _clear.Visible = isEmpty && _model.IsFiltered(Side);
            List.AccessibleDescription = isEmpty ? _none.Text : null;
            PerformLayout();
        }

        public void FocusList() => List.Focus();

        public void FocusFind() => _find.Start();

        /// <summary>False if there was nothing to clear.</summary>
        public bool ClearFind()
        {
            if (_find.Text.Length == 0) return false;
            _find.Text = "";
            return true;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Width < 40 || _view == null) return;
            int edge = this.Px(12), gap = this.Px(8), line = this.Px(32), top = this.Px(10), right = Width - edge;
            _title.Visible = Side == Side.What;
            _title.SetBounds(edge + this.Px(2), top, Width / 2, this.Px(30));
            if (_tabs != null)
            {
                _tabs.SetBounds(edge, top, Math.Min(_tabs.Wanted, Width - 2 * edge), this.Px(30));
            }
            var used = Side == Side.What ? edge + Draw.WidthOf(_title.Text, _title.Font) : _tabs.Right;
            foreach (var link in new[] { _tickAll, _foldAll }.Where(link => link.Visible))
            {
                // Everything but this link is in the menu of a row too.
                var width = Math.Min(link.Wanted, right - used);
                link.SetBounds(right - width, top + this.Px(3), Math.Max(0, width), this.Px(24));
                right -= width + this.Px(4);
            }
            top += this.Px(38);

            foreach (var filter in _filters) filter.Visible = filter.IsShown;
            var filters = _filters.Where(filter => filter.IsShown).ToList();
            var wanted = filters.Sum(filter => filter.Wanted + gap);
            var isWrapped = Width - 2 * edge - wanted < this.Px(170);
            _find.SetBounds(edge, top, Width - 2 * edge - (isWrapped ? 0 : wanted), line);
            var left = isWrapped ? edge : _find.Right + gap;
            if (isWrapped && filters.Count > 0) top += line + this.Px(6);
            foreach (var filter in filters)
            {
                var width = Math.Min(filter.Wanted, (Width - 2 * edge - (isWrapped ? (filters.Count - 1) * gap : 0)) / (isWrapped ? filters.Count : 1));
                filter.SetBounds(left, top, width, line);
                left += width + gap;
            }
            top += line + this.Px(6);

            var foot = this.Px(32);
            var tipWidth = Width - 2 * edge - this.Px(8);
            if (_showAll.Visible)
            {
                tipWidth = Math.Min(tipWidth - _showAll.Wanted, Draw.WidthOf(_tip.Text, _tip.Font) + this.Px(8));
                _showAll.SetBounds(edge + this.Px(4) + tipWidth, Height - foot + this.Px(3), _showAll.Wanted, this.Px(24));
            }
            _tip.SetBounds(edge + this.Px(4), Height - foot + 1, tipWidth, foot - this.Px(5));
            var list = new Rectangle(this.Px(6), top, Width - this.Px(8), Math.Max(this.Px(30), Height - foot - top - 1));
            // In front of the empty list, below the heads of its columns.
            _none.SetBounds(edge + this.Px(4), top + this.Px(40), Width - 2 * edge, this.Px(24));
            _clear.SetBounds(edge - this.Px(2), _none.Bottom, _clear.Wanted, this.Px(26));
            _choices.Bounds = _ticks.Bounds = list;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!Look.IsOn)
            {
                e.Graphics.DrawRectangle(SystemPens.WindowText, 0, 0, Width - 1, Height - 1);
                return;
            }
            if (!_isSheet) return;
            Look.Shape(e.Graphics, ClientRectangle, this.Px(11), Look.Surface, Look.Line);
            Look.Fill(e.Graphics, Look.Line, new Rectangle(1, Height - this.Px(32), Width - 2, 1));
        }
    }

    /// <summary>A part that has to know the colour it lies on.</summary>
    internal interface IGrounded
    {
        Color Ground { set; }
    }

    /// <summary>A search box with a magnifier and a hint inside.</summary>
    internal sealed class FindBox : Panel, IGrounded
    {
        private const int EM_SETCUEBANNER = 0x1501;

        private readonly TextBox _text = new TextBox { BorderStyle = BorderStyle.None };
        private string _hint = "";

        public FindBox()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            _text.Font = Look.Body;
            Controls.Add(_text);
            Click += (s, e) => _text.Focus();
            _text.TextChanged += (s, e) => OnTextChanged(e);
            _text.GotFocus += (s, e) => Invalidate();
            _text.LostFocus += (s, e) => Invalidate();
            _text.HandleCreated += (s, e) => ShowHint();
            Look.Follow(this, Colour);
        }

        public override string Text
        {
            get => _text?.Text ?? "";
            set => _text.Text = value;
        }

        /// <summary>The box itself, for the keys of a dialog.</summary>
        public TextBox Box => _text;

        public Color Ground
        {
            set
            {
                BackColor = value;
                Colour();
            }
        }

        private static Color Field => Look.IsOn ? Look.Surface : SystemColors.Window;

        private void Colour()
        {
            _text.BackColor = Field;
            _text.ForeColor = Look.IsOn ? Look.Ink : SystemColors.WindowText;
            Invalidate();
        }

        public void Say(string hint, string name)
        {
            _text.AccessibleName = name;
            if (_hint == hint) return;
            _hint = hint;
            ShowHint();
        }

        private void ShowHint()
        {
            if (_text.IsHandleCreated) SendMessage(_text.Handle, EM_SETCUEBANNER, new IntPtr(1), _hint);
        }

        public void Start()
        {
            _text.Focus();
            _text.SelectAll();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            _text?.SetBounds(this.Px(32), (Height - _text.PreferredHeight) / 2, Math.Max(10, Width - this.Px(42)), _text.PreferredHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // The line tells it apart from the filters, which look like buttons.
            Look.Shape(e.Graphics, ClientRectangle, this.Px(7), Field, Look.IsOn ? Look.LineStrong : SystemColors.WindowText);
            if (_text.Focused) Look.Ring(e.Graphics, ClientRectangle, this.Px(7), Look.IsOn ? Look.Accent : SystemColors.Highlight);
            Draw.Magnifier(e.Graphics, new Point(this.Px(17), Height / 2), Look.IsOn ? Look.InkMuted : SystemColors.WindowText);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }

    /// <summary>A button without a frame, drawn by itself unless there is a contrast theme.</summary>
    internal abstract class FlatPart : Button, IGrounded
    {
        protected bool IsHot { get; private set; }

        protected FlatPart()
        {
            Font = Look.Body;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public Color Ground
        {
            set
            {
                _ground = value;
                Invalidate();
            }
        }

        private Color _ground = Look.Surface;

        protected Color OnGround => _ground;

        protected override void OnMouseEnter(EventArgs e)
        {
            IsHot = true;
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            IsHot = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Look.IsOn)
            {
                base.OnPaint(e);
                return;
            }
            Look.Fill(e.Graphics, _ground, ClientRectangle);
            PaintPart(e.Graphics);
            if (Focused && ShowFocusCues) Look.Ring(e.Graphics, ClientRectangle, this.Px(6), Look.Accent);
        }

        protected abstract void PaintPart(Graphics g);
    }

    /// <summary>A small action beside a list.</summary>
    internal sealed class LinkButton : FlatPart
    {
        public LinkButton() => Font = Look.Strong;

        public int Wanted => Draw.WidthOf(Text, Font) + this.Px(16);

        protected override void PaintPart(Graphics g)
        {
            if (IsHot) Look.Shape(g, ClientRectangle, this.Px(6), Look.HoverOn(OnGround), Look.HoverOn(OnGround));
            Look.Text(g, Text, Font, Look.Accent, new Rectangle(this.Px(8), 0, Width - this.Px(10), Height));
        }
    }

    /// <summary>One filter. It says what is chosen, and has a blue frame then.</summary>
    internal sealed class FilterButton : FlatPart
    {
        private bool _isSet;

        /// <summary>Whether there is something to filter now.</summary>
        public bool IsShown { get; set; }

        /// <summary>Reads the choice again.</summary>
        public new Action Refresh { get; set; }

        public int Wanted => Math.Min(this.Px(230), Draw.WidthOf(Text, Look.Strong) + this.Px(38));

        public void Say(string label, string chosen)
        {
            _isSet = chosen != null;
            Text = chosen ?? label;
            AccessibleName = $"Filter {label.ToLower()}: {Text}";
            Invalidate();
        }

        protected override void PaintPart(Graphics g)
        {
            var field = OnGround == Look.Surface ? Look.Field : Look.Surface;
            Look.Shape(g, ClientRectangle, this.Px(7), IsHot ? Look.HoverOn(Look.Ground) : field, IsHot ? Look.HoverOn(Look.Ground) : field);
            if (_isSet) Look.Ring(g, ClientRectangle, this.Px(7), Look.Accent);
            Look.Text(g, Text, _isSet ? Look.Strong : Look.Body, Look.Ink, new Rectangle(this.Px(12), 0, Width - this.Px(36), Height));
            Draw.Caret(g, new Point(Width - this.Px(14), Height / 2), true, Look.InkMuted);
            if (Focused && ShowFocusCues && _isSet) Look.Ring(g, Rectangle.Inflate(ClientRectangle, -this.Px(3), -this.Px(3)), this.Px(5), Look.Ink);
        }
    }

    /// <summary>One of several, such as teams or users. Radio buttons, so the arrow keys choose.</summary>
    internal sealed class Segments : Panel, IGrounded
    {
        private readonly List<Segment> _all;
        private bool _isShowing;

        public Segments(IEnumerable<string> names, Action<int> pick)
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "Show";
            AccessibleRole = AccessibleRole.Grouping;
            _all = names.Select(name => new Segment { Text = name, TabStop = true }).ToList();
            foreach (var each in _all)
            {
                each.CheckedChanged += (s, e) =>
                {
                    if (!_isShowing && ((RadioButton)s).Checked) pick(_all.IndexOf((Segment)s));
                };
                Controls.Add(each);
            }
        }

        public int Wanted => _all.Sum(each => each.Wanted) + this.Px(4);

        public Color Ground
        {
            set
            {
                BackColor = value;
                foreach (var each in _all) each.Invalidate();
            }
        }

        public void Show(int index)
        {
            _isShowing = true;
            for (var i = 0; i < _all.Count; i++)
                if (_all[i].Checked != (i == index)) _all[i].Checked = i == index;
            _isShowing = false;
        }

        /// <summary>The groove that the buttons lie in.</summary>
        internal Color Groove => BackColor == Look.Surface ? Look.Field : Color.FromArgb(226, 229, 236);

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_all == null) return;
            // In a very narrow window each one gets its share.
            var left = this.Px(2);
            var wanted = Math.Max(1, Wanted - this.Px(4));
            foreach (var each in _all)
            {
                var width = Math.Min(each.Wanted, each.Wanted * (Width - this.Px(4)) / wanted);
                each.SetBounds(left, this.Px(2), width, Height - this.Px(4));
                left += width;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Look.IsOn) Look.Shape(e.Graphics, ClientRectangle, this.Px(8), Groove, Groove);
        }

        private sealed class Segment : RadioButton
        {
            private bool _isHot;

            public Segment()
            {
                Font = Look.Body;
                Appearance = Appearance.Button;
                TextAlign = ContentAlignment.MiddleCenter;
                AutoSize = false;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public int Wanted => Draw.WidthOf(Text, Look.Strong) + this.Px(24);

            protected override void OnMouseEnter(EventArgs e)
            {
                _isHot = true;
                base.OnMouseEnter(e);
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _isHot = false;
                base.OnMouseLeave(e);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (!Look.IsOn)
                {
                    base.OnPaint(e);
                    return;
                }
                Look.Fill(e.Graphics, ((Segments)Parent).Groove, ClientRectangle);
                if (Checked) Look.Shape(e.Graphics, ClientRectangle, this.Px(6), Look.Surface, Look.LineStrong);
                Look.Text(e.Graphics, Text, Checked ? Look.Strong : Look.Body, Checked || _isHot ? Look.Ink : Look.InkMuted, ClientRectangle, TextFormatFlags.HorizontalCenter);
                if (Focused && ShowFocusCues) Look.Ring(e.Graphics, ClientRectangle, this.Px(6), Look.Accent);
            }
        }
    }
}
