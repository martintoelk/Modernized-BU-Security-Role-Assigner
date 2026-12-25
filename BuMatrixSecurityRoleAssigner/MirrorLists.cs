using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using AddonMirror;
using Count = AddonMirror.Text;

namespace AddonLook
{
    /// <summary>How the Mirror draws. The same file in every XrmToolBox tool: change it in the design, not here.</summary>
    internal static class Draw
    {
        private const TextFormatFlags Plain = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public static readonly Font Struck = new Font(Look.StrongFamily, 9.75f, FontStyle.Strikeout);

        public static int WidthOf(string text, Font font) => text.Length == 0 ? 0
            // A blank at the end is not measured everywhere.
            : text[text.Length - 1] == ' ' ? WidthOf(text + "|", font) - WidthOf("|", font)
            : TextRenderer.MeasureText(text, font, Size.Empty, Plain).Width;

        /// <summary>A cell draws its part of what is as wide as the row, because Windows can ask for a single cell.</summary>
        public static void Within(Graphics g, Rectangle cell, Action paint)
        {
            var before = g.Save();
            g.SetClip(cell, CombineMode.Intersect);
            paint();
            g.Restore(before);
        }

        /// <summary>Text in which the words that are searched for stand out.</summary>
        public static void Marked(Graphics g, string text, Font font, Color color, Rectangle bounds, string search, TextFormatFlags align = TextFormatFlags.Left, bool isOnLead = false)
        {
            if (bounds.Width <= 0) return;
            var words = MirrorModel.WordsIn(search);
            if (words.Length > 0 && align == TextFormatFlags.Left)
                Within(g, bounds, () =>
                {
                    foreach (var word in words)
                    for (var at = text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase); at >= 0; at = text.IndexOf(word, at + word.Length, StringComparison.CurrentCultureIgnoreCase))
                    {
                        var left = bounds.X + WidthOf(text.Substring(0, at), font);
                        if (left > bounds.Right) break;
                        Look.Fill(g, isOnLead ? Look.MarkOnLead : Look.Mark, new Rectangle(left, bounds.Y + (bounds.Height - font.Height) / 2, WidthOf(text.Substring(at, word.Length), font), font.Height));
                    }
                });
            Look.Text(g, text, font, color, bounds, align);
        }

        public static void Lines(Graphics g, Color color, float width, params PointF[] points)
        {
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(pen, points);
            g.SmoothingMode = before;
        }

        /// <summary>An open triangle. Down for an open branch and a menu.</summary>
        public static void Caret(Graphics g, Point middle, bool isDown, Color color, bool isUp = false)
        {
            float a = Look.Px(4), b = Look.Px(2);
            if (isUp) b = -b;
            if (isDown || isUp) Lines(g, color, Look.Px(3) / 2f, new PointF(middle.X - a, middle.Y - b), new PointF(middle.X, middle.Y + b), new PointF(middle.X + a, middle.Y - b));
            else Lines(g, color, Look.Px(3) / 2f, new PointF(middle.X - b, middle.Y - a), new PointF(middle.X + b, middle.Y), new PointF(middle.X - b, middle.Y + a));
        }

        public static void Arrow(Graphics g, Point middle, bool isLeft, Color color)
        {
            float a = Look.Px(5), b = Look.Px(4), way = isLeft ? -1 : 1;
            Lines(g, color, Look.Px(3) / 2f, new PointF(middle.X - way * a, middle.Y), new PointF(middle.X + way * a, middle.Y));
            Lines(g, color, Look.Px(3) / 2f, new PointF(middle.X + way * (a - b), middle.Y - b), new PointF(middle.X + way * a, middle.Y), new PointF(middle.X + way * (a - b), middle.Y + b));
        }

        public static void Magnifier(Graphics g, Point middle, Color color)
        {
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float r = Look.Px(9) / 2f;
            using (var pen = new Pen(color, Look.Px(3) / 2f)) g.DrawEllipse(pen, middle.X - r - 1, middle.Y - r - 1, 2 * r, 2 * r);
            g.SmoothingMode = before;
            Lines(g, color, Look.Px(3) / 2f, new PointF(middle.X + r * .6f, middle.Y + r * .6f), new PointF(middle.X + r * 1.4f, middle.Y + r * 1.4f));
        }

        /// <summary>The ground of a row that can be picked.</summary>
        /// <returns>Its shape.</returns>
        public static Rectangle ChoiceRow(Graphics g, Rectangle row, Color ground, bool isPicked, bool isFocused, bool isHot)
        {
            Look.Fill(g, ground, row);
            var shape = new Rectangle(row.X + Look.Px(2), row.Y, row.Width - Look.Px(4), row.Height - 1);
            if (isPicked) Look.Shape(g, shape, Look.Px(7), Look.Lead, Look.Lead);
            else if (isHot) Look.Shape(g, shape, Look.Px(7), Look.HoverOn(ground), Look.HoverOn(ground));
            if (isFocused)
            {
                var ring = Rectangle.Inflate(shape, -Look.Px(2), -Look.Px(2));
                if (isPicked) Look.Shape(g, ring, Look.Px(5), Look.Lead, Look.OnLead);
                else Look.Ring(g, shape, Look.Px(7), Look.Accent);
            }
            return shape;
        }

        /// <summary>A row of "Go to anything": the name, and on the right what it is.</summary>
        public static void Choice(Graphics g, Rectangle row, Color ground, string name, string note, string search, bool isPicked, bool isHot)
        {
            var inner = Rectangle.Inflate(ChoiceRow(g, row, ground, isPicked, false, isHot), -Look.Px(10), 0);
            var right = Math.Min(WidthOf(note, Look.Small), Math.Max(inner.Width * 6 / 10, inner.Width - WidthOf(name, Look.Strong) - Look.Px(24)));
            Look.Text(g, note, Look.Small, isPicked ? Look.OnLead : Look.InkMuted, new Rectangle(inner.Right - right, inner.Y, right + 1, inner.Height));
            Marked(g, name, isPicked ? Look.Strong : Look.Body, isPicked ? Look.OnLead : Look.Ink, new Rectangle(inner.X, inner.Y, inner.Width - right - Look.Px(12), inner.Height), search, isOnLead: isPicked);
        }
    }

    /// <summary>
    /// A list of which only the visible rows exist, so that thousands of them don't matter. Without a contrast theme it
    /// draws them itself. Their text is always the whole row in words, because that is what a screen reader gets.
    /// </summary>
    internal abstract class RowList : ListView
    {
        private readonly Dictionary<int, ListViewItem> _items = new Dictionary<int, ListViewItem>();
        private readonly ToolTip _tip = new ToolTip();
        private int _hot = -1;

        protected RowList()
        {
            View = View.Details;
            VirtualMode = true;
            FullRowSelect = true;
            HideSelection = false;
            ShowItemToolTips = true;
            DoubleBuffered = true;
            Font = Look.Body;
            // The only way to set the height of a row.
            var height = new ImageList { ImageSize = new Size(1, this.Px(29)) };
            SmallImageList = height;
            Disposed += (s, e) =>
            {
                height.Dispose();
                _tip.Dispose();
            };
            Look.Follow(this, () =>
            {
                OwnerDraw = Look.IsOn;
                BorderStyle = Look.IsOn ? BorderStyle.None : BorderStyle.FixedSingle;
                BackColor = Look.IsOn ? Ground : SystemColors.Window;
                ForeColor = Look.IsOn ? Look.Ink : SystemColors.WindowText;
            });
        }

        /// <summary>What the list lies on.</summary>
        public Color Ground
        {
            get => _ground;
            set
            {
                _ground = value;
                if (Look.IsOn) BackColor = value;
            }
        }

        private Color _ground = Look.Surface;

        protected abstract int RowCount { get; }

        protected abstract ListViewItem MakeItem(int index);

        /// <summary>Everything in the row that may be cut off.</summary>
        protected abstract string FullText(int index);

        /// <summary>The texts and ticks may have changed, the rows are the same.</summary>
        public void Redraw()
        {
            _items.Clear();
            Invalidate();
        }

        /// <summary>Other rows.</summary>
        /// <param name="keepsPlace">Doesn't scroll, for a branch that was opened or closed.</param>
        protected void Swap(Action swap, bool keepsPlace)
        {
            var focused = keepsPlace ? FocusedIndex : 0;
            if (!keepsPlace) VirtualListSize = 0;
            swap();
            _items.Clear();
            _hot = -1;
            VirtualListSize = RowCount;
            if (IsHandleCreated && RowCount > 0) FocusRow(Math.Max(0, Math.Min(focused, RowCount - 1)), isShown: false);
            Invalidate();
        }

        public int FocusedIndex => IsHandleCreated && VirtualListSize > 0 ? FocusedItem?.Index ?? -1 : -1;

        /// <summary>Puts the keyboard on this row and selects only that.</summary>
        public void FocusRow(int index, bool isShown = true)
        {
            if (index < 0 || index >= VirtualListSize || !IsHandleCreated) return;
            SelectedIndices.Clear();
            Items[index].Selected = true;
            Items[index].Focused = true;
            if (isShown) EnsureVisible(index);
        }

        protected override void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
        {
            // A repaint from before the rows were swapped can still ask for one that is gone.
            if (e.ItemIndex < 0 || e.ItemIndex >= RowCount)
            {
                e.Item = new ListViewItem(Enumerable.Repeat("", Math.Max(1, Columns.Count)).ToArray());
                return;
            }
            if (!_items.TryGetValue(e.ItemIndex, out var item))
            {
                if (_items.Count > 400) _items.Clear();
                _items[e.ItemIndex] = item = MakeItem(e.ItemIndex);
                item.ToolTipText = FullText(e.ItemIndex);
            }
            e.Item = item;
        }

        protected Rectangle RowBounds(Rectangle cell) => new Rectangle(0, cell.Y, Columns.Cast<ColumnHeader>().Sum(column => column.Width), cell.Height);

        /// <summary>For the first column Windows gives the whole row.</summary>
        protected Rectangle CellBounds(int column, Rectangle bounds) => new Rectangle(Columns.Cast<ColumnHeader>().Take(column).Sum(each => each.Width), bounds.Y, Columns[column].Width, bounds.Height);

        protected int ColumnAt(int x)
        {
            for (var i = 0; i < Columns.Count; i++)
                if ((x -= Columns[i].Width) < 0) return i;
            return -1;
        }

        protected int RowAt(Point point) => VirtualListSize == 0 ? -1 : GetItemAt(Math.Min(point.X, this.Px(8)), point.Y)?.Index ?? -1;

        protected bool IsHot(int index) => index == _hot && Enabled;

        /// <summary>
        /// Whether a row shows that it has the keyboard. A click with the mouse shows no ring anywhere else, so it doesn't
        /// here. Windows alone would leave it out after F6.
        /// </summary>
        protected bool HasRing(ListViewItem item) => Focused && item.Focused && (_isByKey || ShowFocusCues);

        private bool _isByKey;

        private void SetByKey(bool isByKey)
        {
            if (isByKey == _isByKey) return;
            _isByKey = isByKey;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            SetByKey(true);
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            SetByKey(false);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Heat(RowAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Heat(-1);
        }

        private void Heat(int index)
        {
            if (index == _hot) return;
            var before = _hot;
            _hot = index;
            foreach (var row in new[] { before, index })
                if (row >= 0 && row < VirtualListSize) RedrawItems(row, row, true);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _isByKey = MouseButtons == MouseButtons.None;
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _tip.Hide(this);
            Invalidate();
        }

        // Hovering shows the full text by itself, moving with the keyboard doesn't.
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down && e.KeyCode != Keys.PageUp && e.KeyCode != Keys.PageDown && e.KeyCode != Keys.Home && e.KeyCode != Keys.End) return;
            _tip.Hide(this);
            var index = FocusedIndex;
            // The key can still arrive after the rows are gone.
            if (index < 0 || index >= RowCount || !IsCut(index)) return;
            var bounds = GetItemRect(index);
            _tip.Show(FullText(index), this, bounds.Left + bounds.Height, bounds.Bottom, 5000);
        }

        protected abstract bool IsCut(int index);

        // Typing the first letters goes to the row. Windows leaves the search to a virtual list.
        protected override void OnSearchForVirtualItem(SearchForVirtualItemEventArgs e)
        {
            base.OnSearchForVirtualItem(e);
            for (var i = 0; i < RowCount; i++)
            {
                var index = (Math.Max(0, e.StartIndex) + i) % RowCount;
                if (!NameOf(index).StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase)) continue;
                e.Index = index;
                return;
            }
        }

        protected abstract string NameOf(int index);

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e) => Look.Fill(e.Graphics, Ground, e.Bounds);
    }

    /// <summary>A list with columns, each of which sorts it.</summary>
    internal abstract class ColumnList : RowList
    {
        private bool _isSized;

        protected ColumnList(MirrorModel model, Side side)
        {
            Mirror = model;
            Side = side;
            MultiSelect = true;
        }

        protected MirrorModel Mirror { get; }

        protected Side Side { get; }

        protected List<Column> ShownColumns { get; private set; } = new List<Column>();

        /// <summary>The widths are being set, but not by the user.</summary>
        protected bool IsFitting { get; private set; }

        /// <summary>The order or what is folded has changed.</summary>
        public event EventHandler Arranged;

        protected void OnArranged() => Arranged?.Invoke(this, EventArgs.Empty);

        /// <summary>The same rows in another order.</summary>
        protected abstract void Refill();

        /// <summary>What the column of the name gets before the others do.</summary>
        protected abstract int LeastName(int room);

        protected void SetColumns(List<Column> columns)
        {
            string HeaderOf(Column column) => column.Kind == ColumnKind.Turn ? "Other way round"
                : IsSorted(column) ? $"{column.Header} (sorted {(Mirror.IsSortedDown(Side) ? "down" : "up")})" : column.Header;
            if (!columns.Select(column => column.Kind).SequenceEqual(ShownColumns.Select(column => column.Kind)) || Columns.Count == 0)
            {
                IsFitting = true;
                Columns.Clear();
                foreach (var column in columns) Columns.Add(HeaderOf(column), 40, column.IsNumber ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                IsFitting = false;
                _isSized = false;
            }
            ShownColumns = columns;
            for (var i = 0; i < columns.Count; i++) Columns[i].Text = HeaderOf(columns[i]);
            Fit();
        }

        /// <summary>Sorted by a column that is gone from a narrow list, it goes by name.</summary>
        protected bool IsSorted(Column column) => column.Kind == Mirror.SortColumn(Side).Kind;

        protected void Fit()
        {
            // From then on the widths are the user's.
            if (_isSized || ShownColumns.Count == 0 || Columns.Count != ShownColumns.Count) return;
            var room = Width - SystemInformation.VerticalScrollBarWidth - 4;
            var widths = ShownColumns.Select(column => column.Width < 0 ? room * -column.Width / 100 : this.Px(column.Width)).ToArray();
            widths[0] = room - widths.Sum();
            // The name says most, so the others give way: the longest text first.
            for (var least = LeastName(room); widths[0] < least;)
            {
                var widest = Enumerable.Range(1, widths.Length - 1).OrderByDescending(i => widths[i]).First();
                var given = Math.Min(least - widths[0], widths[widest] - this.Px(60));
                if (given <= 0) break;
                given = Math.Min(given, Math.Max(1, this.Px(10)));
                widths[widest] -= given;
                widths[0] += given;
            }
            widths[0] = Math.Max(this.Px(90), widths[0]);
            IsFitting = true;
            for (var i = 0; i < widths.Length; i++)
                if (Columns[i].Width != widths[i]) Columns[i].Width = widths[i];
            IsFitting = false;
            base.Redraw();
        }

        protected override void OnColumnWidthChanging(ColumnWidthChangingEventArgs e)
        {
            base.OnColumnWidthChanging(e);
            if (!IsFitting) _isSized = true;
        }

        protected override void OnColumnWidthChanged(ColumnWidthChangedEventArgs e)
        {
            base.OnColumnWidthChanged(e);
            // Something else can be cut off now.
            if (!IsFitting) base.Redraw();
        }

        protected override void OnColumnClick(ColumnClickEventArgs e)
        {
            base.OnColumnClick(e);
            if (ShownColumns[e.Column].Kind != ColumnKind.Turn) Sort(ShownColumns[e.Column]);
        }

        protected void Sort(Column column)
        {
            Mirror.Sort(Side, column.Kind);
            Refill();
            OnArranged();
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            base.OnDrawColumnHeader(e);
            if (e.ColumnIndex >= ShownColumns.Count) return;
            Look.Rule(e.Graphics, e.Bounds);
            var column = ShownColumns[e.ColumnIndex];
            var isSorted = IsSorted(column);
            var isFirst = e.ColumnIndex == 0;
            var room = isSorted ? this.Px(16) : 0;
            var bounds = new Rectangle(e.Bounds.X + this.Px(isFirst ? 14 : 8), e.Bounds.Y, e.Bounds.Width - this.Px(isFirst ? 18 : 12) - room, e.Bounds.Height);
            var font = isSorted || isFirst ? Look.Strong : Look.Body;
            Look.Text(e.Graphics, column.Header, font, isSorted || isFirst ? Look.Ink : Look.InkMuted, bounds, column.IsNumber ? TextFormatFlags.Right : TextFormatFlags.Left);
            if (isSorted) Draw.Caret(e.Graphics, new Point(column.IsNumber ? bounds.Right + this.Px(9) : Math.Min(bounds.Right, bounds.X + Draw.WidthOf(column.Header, font)) + this.Px(9), bounds.Y + bounds.Height / 2), Mirror.IsSortedDown(Side), Look.Ink, !Mirror.IsSortedDown(Side));
        }
    }

    /// <summary>The side that is picked from. What is selected in the list is what is picked.</summary>
    internal sealed class ChoiceList : ColumnList
    {
        private List<Line> _lines = new List<Line>();
        private bool _isSyncing;
        private bool _isWaiting;

        public ChoiceList(MirrorModel model, Side side) : base(model, side)
        {
        }

        /// <summary>The user picked something else.</summary>
        public event EventHandler Picked;

        // While the other list of this side takes over, Windows can still ask this one, and its rows make no sense any more.
        protected override int RowCount => Mirror.HasTicks(Side) ? 0 : _lines.Count;

        public void Fill()
        {
            _isSyncing = true;
            Swap(() =>
            {
                _lines = Mirror.HasTicks(Side) ? new List<Line>() : Mirror.Lines(Side);
                if (!Mirror.HasTicks(Side)) SetColumns(Mirror.Columns(Side));
            }, keepsPlace: false);
            _isSyncing = false;
            ShowPicked();
        }

        protected override void Refill() => Fill();

        protected override int LeastName(int room) => room * 44 / 100;

        /// <summary>Selects what the model says is picked.</summary>
        public void ShowPicked()
        {
            if (!IsHandleCreated) return;
            _isSyncing = true;
            SelectedIndices.Clear();
            var isOwn = Mirror.Lead == Side;
            var first = -1;
            for (var i = 0; isOwn && i < _lines.Count; i++)
            {
                if (!Mirror.IsPicked(_lines[i].Item)) continue;
                SelectedIndices.Add(i);
                if (first < 0) first = i;
            }
            if (_lines.Count > 0) Items[Math.Max(0, first)].Focused = true;
            if (first >= 0) EnsureVisible(first);
            _isSyncing = false;
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ShowPicked();
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Wait();
        }

        // At first a row has the keyboard, but nothing is picked. Windows would go to the second one, or nowhere in a list of one.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || SelectedIndices.Count > 0 || FocusedIndex < 0) return;
            if (e.KeyData != Keys.Down && e.KeyData != Keys.Up && e.KeyData != Keys.Space && e.KeyData != Keys.Enter) return;
            FocusRow(FocusedIndex);
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void OnVirtualItemsSelectionRangeChanged(ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            base.OnVirtualItemsSelectionRangeChanged(e);
            Wait();
        }

        // Windows reports each row by itself, and first that nothing is selected any more.
        private void Wait()
        {
            if (_isSyncing || _isWaiting) return;
            _isWaiting = true;
            BeginInvoke(new MethodInvoker(() =>
            {
                _isWaiting = false;
                if (IsDisposed || !Visible) return;
                var items = SelectedIndices.Cast<int>().Where(index => index < _lines.Count).Select(index => _lines[index].Item).ToList();
                // A click beside the rows would throw away what the whole screen is about.
                if (items.Count == 0) ShowPicked();
                else if (Mirror.Lead != Side || items.Count != Mirror.Picked.Count || !items.All(Mirror.IsPicked))
                {
                    Mirror.Pick(Side, items, FocusedIndex >= 0 && FocusedIndex < _lines.Count ? _lines[FocusedIndex].Item : null);
                    // Not all of them can always be picked together.
                    if (Mirror.Picked.Count != items.Count) ShowPicked();
                    Picked?.Invoke(this, EventArgs.Empty);
                }
            }));
        }

        protected override string NameOf(int index) => _lines[index].Name;

        private string CellOf(int index, int column) => Mirror.Cell(_lines[index], ShownColumns[column].Kind);

        protected override string FullText(int index) => string.Join("\n", Enumerable.Range(0, ShownColumns.Count).Select(i => CellOf(index, i)).Concat(new[] { _lines[index].Item.Remark }).Where(text => text.Length > 0).Distinct());

        protected override ListViewItem MakeItem(int index)
        {
            var item = new ListViewItem(Mirror.Spoken(Side, _lines[index]));
            for (var i = 1; i < ShownColumns.Count; i++) item.SubItems.Add(CellOf(index, i));
            return item;
        }

        protected override bool IsCut(int index) => Enumerable.Range(0, ShownColumns.Count).Any(i => Draw.WidthOf(CellOf(index, i), i == 0 ? Look.Strong : Look.Small)
            + (i > 0 || _lines[index].Item.Remark.Length == 0 ? 0 : Draw.WidthOf(_lines[index].Item.Remark, Look.Small) + this.Px(8)) + this.Px(i == 0 ? 22 : 14) > Columns[i].Width);

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.ItemIndex >= RowCount || e.ColumnIndex >= ShownColumns.Count) return;
            var g = e.Graphics;
            var item = _lines[e.ItemIndex].Item;
            var isPicked = Mirror.Lead == Side && Mirror.IsPicked(item);
            var row = RowBounds(e.Bounds);
            var cell = CellBounds(e.ColumnIndex, e.Bounds);
            Draw.Within(g, cell, () => Draw.ChoiceRow(g, row, Ground, isPicked, HasRing(e.Item), IsHot(e.ItemIndex)));
            var search = Mirror.FindOf(Side);
            if (e.ColumnIndex > 0)
            {
                // The business unit tells rows of the same name apart, so it is as dark as the name.
                var ink = isPicked ? Look.OnLead : ShownColumns[e.ColumnIndex].Kind == ColumnKind.From ? Look.Ink : Look.InkMuted;
                Draw.Marked(g, e.SubItem.Text, Look.Small, ink, new Rectangle(cell.X + this.Px(8), cell.Y, cell.Width - this.Px(14), cell.Height), search, isOnLead: isPicked);
                return;
            }
            var inner = new Rectangle(cell.X + this.Px(14), cell.Y, cell.Width - this.Px(18), cell.Height);
            var isSame = item.From.Length > 0 && e.ItemIndex > 0 && _lines[e.ItemIndex - 1].Name == item.Name;
            var font = isPicked ? Look.Strong : Look.Body;
            int dot = Mirror.HasChanges(Side, item) ? this.Px(7) : 0, remark = item.Remark.Length > 0 ? Math.Min(Draw.WidthOf(item.Remark, Look.Small) + 1, inner.Width / 2) : 0;
            var width = Math.Min(Draw.WidthOf(item.Name, font) + 1, inner.Width - (dot > 0 ? dot + this.Px(8) : 0) - (remark > 0 ? remark + this.Px(8) : 0));
            Draw.Marked(g, item.Name, font, isPicked ? Look.OnLead : isSame ? Look.InkMuted : Look.Ink, new Rectangle(inner.X, inner.Y, width, inner.Height), search, isOnLead: isPicked);
            var left = inner.X + width + this.Px(8);
            if (remark > 0)
            {
                Look.Text(g, item.Remark, Look.Small, isPicked ? Look.OnLead : item.Mark.Length > 0 ? Look.Loss : Look.InkMuted, new Rectangle(left, inner.Y, remark, inner.Height));
                left += remark + this.Px(8);
            }
            if (dot > 0) Look.Shape(g, new Rectangle(left, inner.Y + (inner.Height - dot) / 2, dot, dot), dot / 2f - .5f, isPicked ? Look.OnLead : Look.Gain, isPicked ? Look.OnLead : Look.Gain);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Fit();
        }
    }

    /// <summary>The side that answers: rows with a tick, in groups or as a tree.</summary>
    internal sealed class TickList : ColumnList
    {
        private readonly Dictionary<Item, Fact> _facts = new Dictionary<Item, Fact>();
        private List<Line> _lines = new List<Line>();

        public TickList(MirrorModel model, Side side) : base(model, side)
        {
            CheckBoxes = true;
        }

        /// <summary>A tick was changed.</summary>
        public event EventHandler Ticked;

        /// <summary>Asks to pick this row instead.</summary>
        public event Action<Item> Turned;

        // As in the other one.
        protected override int RowCount => Mirror.HasTicks(Side) ? _lines.Count : 0;

        public int TickCount => _lines.Count(line => line.Kind == LineKind.Tick);

        /// <summary>Every row with a tick once, also when it stands below several apps or in a closed branch.</summary>
        public List<Item> AllShown() => _lines.SelectMany(line => line.Item != null ? new[] { line.Item }.Concat(line.Inside) : line.Inside).Distinct().ToList();

        public void Fill(bool keepsPlace = false)
        {
            Swap(() =>
            {
                _facts.Clear();
                Mirror.IsNarrow = IsNarrow;
                _lines = Mirror.HasTicks(Side) ? Mirror.Lines(Side) : new List<Line>();
                if (Mirror.HasTicks(Side)) SetColumns(Mirror.Columns(Side));
            }, keepsPlace);
        }

        protected override void Refill() => Fill();

        protected override int LeastName(int room) => Math.Max(this.Px(190), room * 34 / 100);

        /// <summary>The row with the keyboard keeps it, also if it stands in the other group now.</summary>
        public void FillAgain()
        {
            var line = LineAt(FocusedIndex);
            Fill(keepsPlace: true);
            var index = line == null ? -1 : _lines.FindIndex(now => now.Item == line.Item && now.Name == line.Name && now.Level == line.Level);
            if (index >= 0) FocusRow(index);
        }

        public new void Redraw()
        {
            _facts.Clear();
            base.Redraw();
        }

        // Then the columns that only add something make room for the others.
        private bool IsNarrow => Width < this.Px(600);

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (ShownColumns.Count > 0 && Mirror.HasTicks(Side) && Mirror.IsNarrow != IsNarrow) Fill(keepsPlace: true);
            Fit();
        }

        private Fact FactOf(Item item) => _facts.TryGetValue(item, out var fact) ? fact : _facts[item] = Mirror.FactOf(item);

        protected override string NameOf(int index) => _lines[index].Name;

        // Only what is cut off, or it would cover the next row for nothing.
        protected override string FullText(int index) => string.Join("\n", ShownColumns.Where((column, i) => IsCut(_lines[index], i)).Select(column => Mirror.Cell(_lines[index], column.Kind)).Distinct());

        protected override bool IsCut(int index) => ShownColumns.Where((column, i) => IsCut(_lines[index], i)).Any();

        private bool IsCut(Line line, int column)
        {
            var text = Mirror.Cell(line, ShownColumns[column].Kind);
            if (column > 0) return Draw.WidthOf(text, Look.Body) + this.Px(ShownColumns[column].Kind == ColumnKind.Parts ? 30 : 12) > Columns[column].Width;
            var word = line.Kind == LineKind.Tick ? Mirror.WordOf(FactOf(line.Item)).Text : line.Note;
            return Draw.WidthOf(text, Look.Strong) + Draw.WidthOf(word, Look.Strong) + this.Px((line.Kind == LineKind.Tick ? 56 : 24) + (line.Level > 0 ? 26 * line.Level - 8 : 0)) > Columns[0].Width;
        }

        protected override ListViewItem MakeItem(int index)
        {
            var line = _lines[index];
            var item = new ListViewItem(Mirror.Spoken(Side, line));
            // Without a state there is no box, as it should be for a heading. One that was never ticked has none either unless told so.
            item.Checked = line.Kind == LineKind.Tick && FactOf(line.Item).On == Mirror.Picked.Count;
            item.StateImageIndex = line.Kind != LineKind.Tick ? -1 : item.Checked ? 1 : 0;
            foreach (var column in ShownColumns.Skip(1)) item.SubItems.Add(Mirror.Cell(line, column.Kind));
            return item;
        }

        /* ---- mouse and keyboard ---- */

        private Line LineAt(int index) => index >= 0 && index < RowCount ? _lines[index] : null;

        /// <summary>Where the arrow of a branch ends. With a box behind it only the arrow opens and closes.</summary>
        private int FoldEnd(Line line) => this.Px(line.Level == 2 ? 48 : 24);

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var index = RowAt(e.Location);
            var line = LineAt(index);
            if (line == null) return;
            if (e.Button == MouseButtons.Right) OpenMenu(index, e.Location);
            // Ctrl and Shift select several, which Space then ticks.
            if (e.Button != MouseButtons.Left || ModifierKeys != Keys.None) return;
            var column = ColumnAt(e.X);
            var kind = column < 0 ? ColumnKind.Name : ShownColumns[column].Kind;
            if (line.FoldKey != null && (line.Kind == LineKind.Node || kind == ColumnKind.Name && e.X < FoldEnd(line))) Fold(line);
            else if (line.Kind != LineKind.Tick) return;
            else if (kind == ColumnKind.Turn) Turned?.Invoke(line.Item);
            else if (kind == ColumnKind.Parts && FactOf(line.Item).On > 0) OpenParts(index, column);
            else Tick(new[] { index });
        }

        private void Fold(Line line)
        {
            Mirror.Fold(line.FoldKey);
            Fill(keepsPlace: true);
            OnArranged();
        }

        private void Tick(IReadOnlyCollection<int> indices)
        {
            var items = indices.Select(LineAt).Where(line => line?.Kind == LineKind.Tick).Select(line => line.Item).Distinct().ToList();
            if (items.Count == 0) return;
            Mirror.Toggle(items);
            Changed(indices);
        }

        public void TickAllShown()
        {
            Mirror.ToggleAll(AllShown());
            Changed(new int[0]);
        }

        private void Changed(IReadOnlyCollection<int> indices)
        {
            Redraw();
            // Windows doesn't know the ticks of a virtual list, so it can't tell a screen reader about them.
            foreach (var index in indices.Take(20)) AccessibilityNotifyClients(AccessibleEvents.StateChange, index);
            Ticked?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var index = FocusedIndex;
            var line = LineAt(index);
            if (line == null || e.Handled) return;
            e.Handled = true;
            if (e.KeyData == Keys.Space || e.KeyData == (Keys.Space | Keys.Control))
            {
                var selected = SelectedIndices.Cast<int>().ToList();
                if (line.Kind == LineKind.Node && selected.Count < 2) Fold(line);
                else Tick(selected.Count > 0 ? selected : new List<int> { index });
            }
            else if (e.KeyData == Keys.Enter && line.Kind == LineKind.Tick) Turned?.Invoke(line.Item);
            else if (e.KeyData == Keys.Enter && line.FoldKey != null) Fold(line);
            else if (line.FoldKey != null && (e.KeyData == Keys.Right && !line.IsOpen || e.KeyData == Keys.Left && line.IsOpen)) Fold(line);
            else if (e.KeyData == Keys.Left && line.Level > 1) FocusRow(_lines.FindLastIndex(index, above => above.Level < line.Level));
            else if (e.KeyData == Keys.Apps || e.KeyData == (Keys.F10 | Keys.Shift)) OpenMenu(index, new Point(this.Px(40), GetItemRect(index).Bottom));
            else e.Handled = false;
            // Or Windows beeps, because no row starts with it.
            if (e.Handled) e.SuppressKeyPress = true;
        }

        /* ---- menus ---- */

        /// <summary>Everything that a mouse can do with this row and the heads of the columns.</summary>
        private void OpenMenu(int index, Point at)
        {
            var line = _lines[index];
            var menu = new Menu();
            if (line.Kind == LineKind.Tick)
            {
                var fact = FactOf(line.Item);
                menu.Add(fact.On < Mirror.Picked.Count ? "Tick" : "Untick", () => Tick(new[] { index }), "Space");
                menu.Add(Side == Side.Who ? $"Show all {Count.Many(Mirror.WhatOne)} of {line.Name}" : $"Go to {line.Item.FullName}", () => Turned?.Invoke(line.Item), "Enter");
                var parts = ShownColumns.FindIndex(column => column.Kind == ColumnKind.Parts);
                if (parts >= 0 && fact.On > 0) menu.Add(Mirror.Parts.Title + "...", () => OpenParts(index, parts));
            }
            else if (line.Inside.Count > 0 && line.Kind != LineKind.Heading)
                menu.Add($"{(Mirror.IsFull(line.Inside) ? "Untick" : "Tick")} all {line.Inside.Count:N0} in {line.Name}", () =>
                {
                    Mirror.ToggleAll(line.Inside);
                    Changed(new int[0]);
                });
            if (line.FoldKey != null) menu.Add(line.IsOpen ? "Collapse" : "Expand", () => Fold(line));
            menu.AddLine();
            foreach (var column in ShownColumns.Where(column => column.Kind != ColumnKind.Turn))
                menu.Add("Sort by " + column.Header.ToLower(), () => Sort(column), isChecked: IsSorted(column));
            menu.Show(this, at);
        }

        /// <summary>Where the ticked row comes from, such as its business unit.</summary>
        private void OpenParts(int index, int column)
        {
            var item = _lines[index].Item;
            var menu = new Menu { KeepsOpen = true };
            menu.AddTitle(Mirror.Parts.Title);
            foreach (var part in Mirror.PartsFor(item))
            {
                ToolStripMenuItem entry = null;
                entry = menu.Add(part.Name, () =>
                {
                    Mirror.SetPart(item, part.Id, !entry.Checked);
                    Changed(new[] { index });
                    // Without any part the tick is gone, and with it this menu.
                    var now = Mirror.PartsFor(item);
                    if (now.Count == 0) menu.Close();
                    else entry.Checked = now.Any(one => one.Id == part.Id && one.IsOn);
                }, isChecked: part.IsOn);
            }
            var row = GetItemRect(index);
            menu.Show(this, new Point(CellBounds(column, row).X, row.Bottom));
        }

        /* ---- drawing ---- */

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            var line = LineAt(e.ItemIndex);
            if (line == null || e.ColumnIndex >= ShownColumns.Count) return;
            var g = e.Graphics;
            var cell = CellBounds(e.ColumnIndex, e.Bounds);
            var fact = line.Kind == LineKind.Tick ? FactOf(line.Item) : null;
            Draw.Within(g, cell, () => DrawRow(g, RowBounds(e.Bounds), e.Item, fact));
            var kind = ShownColumns[e.ColumnIndex].Kind;
            var isHot = IsHot(e.ItemIndex) || HasRing(e.Item);
            var middle = cell.Y + cell.Height / 2;
            var inner = new Rectangle(cell.X + this.Px(8), cell.Y, cell.Width - this.Px(14), cell.Height);
            var search = Mirror.FindOf(Side);
            if (kind == ColumnKind.Name) DrawName(g, cell, line, fact, search);
            else if (kind == ColumnKind.Turn)
            {
                if (fact != null) Draw.Arrow(g, new Point(cell.X + cell.Width / 2, middle), Side == Side.Who, isHot ? Look.Ink : Look.LineStrong);
            }
            else if (kind == ColumnKind.Parts)
            {
                var text = e.SubItem.Text;
                if (fact == null || fact.On == 0) return;
                var width = Math.Min(Draw.WidthOf(text, Look.Body), inner.Width - this.Px(14));
                Look.Text(g, text, Look.Body, isHot ? Look.Ink : Look.InkMuted, new Rectangle(inner.X, inner.Y, width + 1, inner.Height));
                Draw.Caret(g, new Point(inner.X + width + this.Px(10), middle), true, isHot ? Look.Ink : Look.InkMuted);
            }
            else Draw.Marked(g, e.SubItem.Text, Look.Body, Look.InkMuted, inner, search, ShownColumns[e.ColumnIndex].IsNumber ? TextFormatFlags.Right : TextFormatFlags.Left);
        }

        private Tint TintAt(int index) => LineAt(index) is Line line && line.Kind == LineKind.Tick ? MirrorModel.TintOf(FactOf(line.Item)) : Tint.Plain;

        /// <summary>The ground of a row. Changed rows below each other become one shape.</summary>
        private void DrawRow(Graphics g, Rectangle row, ListViewItem item, Fact fact)
        {
            Look.Fill(g, Ground, row);
            var shape = new Rectangle(row.X + this.Px(2), row.Y, row.Width - this.Px(4), row.Height);
            var tint = fact == null ? Tint.Plain : MirrorModel.TintOf(fact);
            var radius = this.Px(7);
            if (tint != Tint.Plain)
            {
                int above = TintAt(item.Index - 1) == tint ? 2 * radius : 0, below = TintAt(item.Index + 1) == tint ? 2 * radius : 0;
                var color = tint == Tint.Gain ? Look.GainTint : Look.LossTint;
                Look.Shape(g, new Rectangle(shape.X, shape.Y - above, shape.Width, shape.Height + above + below - (below > 0 ? 0 : 1)), radius, color, color);
            }
            else if (item.Selected && Focused && SelectedIndices.Count > 1) Look.Shape(g, shape, radius, Look.AccentTint, Look.AccentTint);
            else if (IsHot(item.Index)) Look.Shape(g, shape, radius, Look.Header, Look.Header);
            if (HasRing(item)) Look.Ring(g, new Rectangle(shape.X, shape.Y, shape.Width, shape.Height - 1), radius, Look.Accent);
        }

        private void DrawName(Graphics g, Rectangle cell, Line line, Fact fact, string search)
        {
            var middle = cell.Y + cell.Height / 2;
            var left = cell.X + this.Px(line.Level == 0 ? 14 : line.Level == 1 ? 30 : line.Level == 2 ? 56 : 82);
            if (line.FoldKey != null) Draw.Caret(g, new Point(cell.X + this.Px(line.Level == 2 ? 38 : 14), middle), line.IsOpen, Look.InkMuted);
            var tint = fact == null ? Tint.Plain : MirrorModel.TintOf(fact);
            if (fact != null)
            {
                var side = this.Px(17);
                DrawBox(g, new Rectangle(left, middle - side / 2, side, side), fact, tint);
                left += side + this.Px(11);
            }
            // What happens to it stands behind the name, and is never cut off as long as there is room for a few letters of the name.
            var word = fact != null ? Mirror.WordOf(fact) : new Run(line.Kind == LineKind.Heading ? line.Inside.Count.ToString("N0") : line.Note);
            var wordFont = tint != Tint.Plain ? Look.Strong : Look.Body;
            // The table tells forms of the same name apart, so it stays beside what happens to them.
            var note = fact == null || line.Note.Length == 0 ? 0 : Math.Min(Draw.WidthOf(line.Note, Look.Small) + 1, (cell.Right - left) / 3);
            var font = tint == Tint.Loss ? Draw.Struck : fact != null && line.Level == 3 && tint == Tint.Plain ? Look.Body : Look.Strong;
            var room = cell.Right - left - this.Px(6) - (note > 0 ? note + this.Px(8) : 0);
            var wordWidth = word.Text.Length == 0 ? 0 : Math.Min(Draw.WidthOf(word.Text, wordFont) + 1, Math.Max(0, room - this.Px(70)));
            var nameWidth = Math.Min(Draw.WidthOf(line.Name, font) + 1, room - (wordWidth > 0 ? wordWidth + this.Px(12) : 0));
            Draw.Marked(g, line.Name, font, Look.Ink, new Rectangle(left, cell.Y, nameWidth, cell.Height), search);
            if (note > 0)
            {
                Look.Text(g, line.Note, Look.Small, Look.InkMuted, new Rectangle(left + nameWidth + this.Px(8), cell.Y, note, cell.Height));
                nameWidth += note + this.Px(8);
            }
            if (wordWidth > 0)
                Look.Text(g, word.Text, wordFont, word.Tint == Tint.Gain ? Look.Gain : word.Tint == Tint.Loss ? Look.Loss : Look.InkMuted, new Rectangle(left + nameWidth + this.Px(line.Kind == LineKind.Heading ? 6 : 12), cell.Y, wordWidth, cell.Height));
        }

        private void DrawBox(Graphics g, Rectangle box, Fact fact, Tint tint)
        {
            var on = tint == Tint.Gain ? Look.Gain : Look.Accent;
            var isMixed = fact.On > 0 && fact.On < Mirror.Picked.Count;
            if (!isMixed)
            {
                Look.Box(g, box, fact.On > 0, on, Look.OnAccent, Look.LineStrong, Look.Surface);
                return;
            }
            Look.Shape(g, box, this.Px(4), on, on);
            Look.Fill(g, Look.OnAccent, new Rectangle(box.X + box.Width / 4, box.Y + box.Height / 2 - this.Px(1), box.Width - 2 * (box.Width / 4), this.Px(2)));
        }
    }

    /// <summary>A menu that looks like the rest. It is gone once it was closed.</summary>
    internal sealed class Menu : ContextMenuStrip
    {
        /// <summary>For several choices at once. Escape or a click beside it closes it.</summary>
        public bool KeepsOpen { get; set; }

        public Menu()
        {
            Font = Look.Body;
            if (Look.IsOn) Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };
            Closing += (s, e) => e.Cancel = KeepsOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
            // Not at once: the click on an entry comes after it.
            Closed += (s, e) => { if (!IsDisposed && IsHandleCreated) BeginInvoke(new MethodInvoker(Dispose)); };
        }

        public ToolStripMenuItem Add(string text, Action action, string keys = null, bool isChecked = false)
        {
            // A name can have an ampersand in it.
            var item = new ToolStripMenuItem(text.Replace("&", "&&")) { Checked = isChecked, ShortcutKeyDisplayString = keys, Padding = new Padding(0, this.Px(3), 0, this.Px(3)) };
            item.Click += (s, e) => action();
            Items.Add(item);
            return item;
        }

        public void AddTitle(string text) => Items.Add(new ToolStripLabel(text) { ForeColor = Look.IsOn ? Look.InkMuted : SystemColors.WindowText, Padding = new Padding(this.Px(4), this.Px(3), 0, this.Px(3)) });

        public void AddLine()
        {
            if (Items.Count > 0) Items.Add(new ToolStripSeparator());
        }

        private sealed class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Look.Surface;
            public override Color ImageMarginGradientBegin => Look.Surface;
            public override Color ImageMarginGradientMiddle => Look.Surface;
            public override Color ImageMarginGradientEnd => Look.Surface;
            public override Color MenuBorder => Look.LineStrong;
            public override Color MenuItemBorder => Look.Accent;
            public override Color MenuItemSelected => Look.AccentTint;
            public override Color CheckBackground => Look.AccentTint;
            public override Color CheckSelectedBackground => Look.AccentTint;
            public override Color CheckPressedBackground => Look.AccentTint;
            public override Color ButtonSelectedBorder => Look.Accent;
            public override Color SeparatorDark => Look.Line;
            public override Color SeparatorLight => Look.Surface;
        }
    }
}
