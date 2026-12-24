using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace AddonLook
{
    /// <summary>
    /// The shared look of all add-ons, for XrmToolBox. Same values as in Power Platform ToolBox: change them in the
    /// design system and generate this part again. With a Windows contrast theme everything here steps aside and the
    /// system draws the controls.
    /// </summary>
    internal static class Look
    {
        public static readonly Color Ground = Color.FromArgb(243, 246, 246);
        public static readonly Color Surface = Color.FromArgb(255, 255, 255);
        public static readonly Color Header = Color.FromArgb(232, 238, 238);
        public static readonly Color Line = Color.FromArgb(211, 220, 220);
        public static readonly Color LineStrong = Color.FromArgb(118, 135, 137);
        public static readonly Color Ink = Color.FromArgb(22, 40, 43);
        public static readonly Color InkMuted = Color.FromArgb(77, 96, 99);
        public static readonly Color Accent = Color.FromArgb(11, 105, 112);
        public static readonly Color AccentHover = Color.FromArgb(8, 84, 89);
        public static readonly Color OnAccent = Color.FromArgb(255, 255, 255);
        public static readonly Color AccentTint = Color.FromArgb(220, 239, 239);
        public static readonly Color Bar = Color.FromArgb(18, 53, 58);
        public static readonly Color BarProduction = Color.FromArgb(112, 26, 32);
        public static readonly Color OnBar = Color.FromArgb(255, 255, 255);
        public static readonly Color OnBarMuted = Color.FromArgb(201, 217, 219);
        public static readonly Color OnBarButton = Color.FromArgb(18, 53, 58);
        public static readonly Color Gain = Color.FromArgb(29, 90, 158);
        public static readonly Color GainTint = Color.FromArgb(227, 237, 249);
        public static readonly Color Loss = Color.FromArgb(156, 63, 10);
        public static readonly Color LossTint = Color.FromArgb(251, 234, 223);
        public static readonly Color Warning = Color.FromArgb(94, 66, 0);
        public static readonly Color WarningTint = Color.FromArgb(255, 241, 204);
        public static readonly Color Error = Color.FromArgb(160, 37, 43);
        public static readonly Color ErrorTint = Color.FromArgb(251, 230, 230);
        public static readonly Color Done = Color.FromArgb(26, 102, 58);
        public static readonly Color DoneTint = Color.FromArgb(224, 242, 230);

        public const string Family = "Segoe UI", StrongFamily = "Segoe UI Semibold";
        public static readonly Font Body = new Font(Family, 9.75f), Strong = new Font(StrongFamily, 9.75f), Small = new Font(Family, 9f);
        public static readonly Font Section = new Font(StrongFamily, 10.5f), Title = new Font(StrongFamily, 13.5f), TabFont = new Font(Family, 10.5f);

        public static bool IsOn => !SystemInformation.HighContrast;

        private static readonly float Scale = GetScale();

        /// <summary>Pixels at 100% scaling to pixels on this screen. XrmToolBox runs with one scaling for all screens.</summary>
        public static int Px(this Control control, int pixels) => Px(pixels);

        /// <summary>The same for what is no control, such as a button of a tool strip.</summary>
        public static int Px(int pixels) => (int)(pixels * Scale);

        private static float GetScale()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96;
        }

        /// <summary>The toolbar, or the strip above a list. Call it after the items are added.</summary>
        public static void Style(ToolStrip strip, bool isToolbar = false)
        {
            strip.Font = Body;
            strip.GripStyle = ToolStripGripStyle.Hidden;
            strip.AutoSize = false;
            strip.Height = strip.Px(isToolbar ? 44 : 38);
            strip.Padding = new Padding(strip.Px(12), 0, strip.Px(12), 0);
            foreach (var host in strip.Items.OfType<ToolStripControlHost>())
            {
                host.Control.Font = Body;
                host.AutoSize = false;
                host.Margin = new Padding(strip.Px(10), 0, 0, 0);
                host.Size = new Size(TextRenderer.MeasureText(host.Control.Text, Body).Width + strip.Px(32), strip.Px(24));
            }
            if (!IsOn) return;
            strip.BackColor = Ground;
            strip.ForeColor = Ink;
            strip.Renderer = new StripRenderer(isToolbar);
        }

        /// <summary>Marks the one button that reads the data.</summary>
        public static void Primary(ToolStripButton button)
        {
            button.Tag = typeof(StripRenderer);
            button.DisplayStyle = ToolStripItemDisplayStyle.Text;
            button.AutoSize = false;
            button.Font = Strong;
            button.Margin = Padding.Empty;
            // As high as the toolbar. The renderer draws the button in the middle of it.
            button.Size = new Size(TextRenderer.MeasureText(button.Text, Strong).Width + Px(16), Px(43));
        }

        /// <summary>A tab above a list. Only the open one carries the number of rows.</summary>
        public static void Tab(ToolStripButton button, string name, string count)
        {
            button.Tag = typeof(Look);
            button.DisplayStyle = ToolStripItemDisplayStyle.Text;
            button.CheckOnClick = false;
            button.AutoSize = false;
            button.Font = button.Checked ? Section : TabFont;
            button.Text = button.Checked && count.Length > 0 ? name + "  " + count : name;
            button.AccessibleName = name;
            button.Size = new Size(TextRenderer.MeasureText(button.Text, button.Font).Width + Px(18), Px(36));
            button.Margin = new Padding(0, 1, Px(6), 1);
            button.Owner?.PerformLayout();
        }

        /// <summary>Draws a list. The rows and checks stay with whoever fills it.</summary>
        /// <param name="isRepeated">Whether the row above has the same name. Then the name is drawn lighter.</param>
        public static void Style(ListView list, Func<int, bool> isRepeated)
        {
            list.Font = Body;
            // The only way to set the height of a row.
            list.SmallImageList = new ImageList { ImageSize = new Size(1, list.Px(23)) };
            if (!IsOn) return;
            list.BorderStyle = BorderStyle.None;
            list.BackColor = Surface;
            list.ForeColor = Ink;
            list.OwnerDraw = true;
            // Protected, and without it a list flickers while it scrolls.
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(list, true);
            list.DrawColumnHeader += (s, e) =>
            {
                // A hidden column. Text without room would be drawn over the edge.
                if (e.Header.Width == 0) return;
                Fill(e.Graphics, Header, e.Bounds);
                Text(e.Graphics, e.Header.Text, Strong, Ink, Cell(list, e.Bounds, e.ColumnIndex, list.CheckBoxes), Align(e.Header));
                Rule(e.Graphics, e.Bounds);
            };
            // Nothing in DrawItem: Windows sometimes sends it alone, and a background painted there would wipe the text.
            list.DrawSubItem += (s, e) =>
            {
                if (e.Header.Width == 0) return;
                var bounds = e.Bounds;
                // For the first column Windows gives the whole row.
                if (e.ColumnIndex == 0) bounds.Width = list.Columns[0].Width;
                var on = list.CheckBoxes ? e.Item.Checked : e.Item.Selected;
                Fill(e.Graphics, on ? AccentTint : Surface, bounds);
                var isName = e.ColumnIndex == 0;
                if (isName && list.CheckBoxes) Box(e.Graphics, new Rectangle(bounds.X + list.Px(12), bounds.Y + (bounds.Height - list.Px(16)) / 2, list.Px(16), list.Px(16)), e.Item.Checked, Accent, OnAccent, LineStrong, Surface);
                Text(e.Graphics, e.SubItem.Text, isName && on ? Strong : Body, isName && (on || !isRepeated(e.ItemIndex)) ? Ink : InkMuted, Cell(list, bounds, e.ColumnIndex, list.CheckBoxes), Align(e.Header));
                Rule(e.Graphics, bounds);
                if (isName && list.Focused && e.Item.Focused) Frame(e.Graphics, new Rectangle(e.Bounds.X, e.Bounds.Y, list.Columns.Cast<ColumnHeader>().Sum(c => c.Width), e.Bounds.Height), Accent);
            };
            list.GotFocus += (s, e) => list.Invalidate();
            list.LostFocus += (s, e) => list.Invalidate();
        }

        // Numbers stand on the right.
        private static TextFormatFlags Align(ColumnHeader column) => column.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;

        /// <summary>Draws a read-only table like a list.</summary>
        public static void Style(DataGridView grid)
        {
            grid.Font = Body;
            grid.RowTemplate.Height = Px(24);
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Px(28);
            grid.ColumnHeadersDefaultCellStyle.Font = Strong;
            if (!IsOn) return;
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Surface;
            grid.GridColor = Line;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Header;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ink;
            grid.DefaultCellStyle.BackColor = Surface;
            grid.DefaultCellStyle.ForeColor = InkMuted;
            grid.DefaultCellStyle.SelectionBackColor = AccentTint;
            grid.DefaultCellStyle.SelectionForeColor = Ink;
        }

        private static Rectangle Cell(Control list, Rectangle bounds, int column, bool hasBoxes)
        {
            var left = list.Px(column > 0 ? 6 : hasBoxes ? 36 : 12);
            return new Rectangle(bounds.X + left, bounds.Y, Math.Max(0, bounds.Width - left - list.Px(4)), bounds.Height);
        }

        public static void Fill(Graphics g, Color color, Rectangle bounds)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, bounds);
        }

        public static void Rule(Graphics g, Rectangle bounds)
        {
            using (var pen = new Pen(Line)) g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        }

        private static void Frame(Graphics g, Rectangle bounds, Color color)
        {
            using (var pen = new Pen(color, 2)) g.DrawRectangle(pen, bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3);
        }

        public static void Text(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags align = TextFormatFlags.Left) =>
            TextRenderer.DrawText(g, text, font, bounds, color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Shape(Graphics g, Rectangle bounds, float radius, Color fill, Color border)
        {
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(new RectangleF(bounds.X + .5f, bounds.Y + .5f, bounds.Width - 1, bounds.Height - 1), radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            g.SmoothingMode = before;
        }

        public static void Box(Graphics g, Rectangle r, bool isChecked, Color on, Color tick, Color border, Color off)
        {
            Shape(g, r, 3, isChecked ? on : off, isChecked ? on : border);
            if (!isChecked) return;
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(tick, r.Width / 8f)) g.DrawLines(pen, new[] { new PointF(r.X + r.Width * .24f, r.Y + r.Height * .52f), new PointF(r.X + r.Width * .43f, r.Y + r.Height * .71f), new PointF(r.X + r.Width * .77f, r.Y + r.Height * .32f) });
            g.SmoothingMode = before;
        }
    }

    internal sealed class StripRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool _hasLine;

        public StripRenderer(bool hasLine) => _hasLine = hasLine;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => Look.Fill(e.Graphics, Look.Ground, e.AffectedBounds);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (_hasLine) Look.Rule(e.Graphics, new Rectangle(Point.Empty, e.ToolStrip.Size));
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            var all = new Rectangle(Point.Empty, e.Item.Size);
            if (IsPrimary(e.Item)) Look.Shape(e.Graphics, new Rectangle(0, (all.Height - Look.Px(28)) / 2, all.Width, Look.Px(28)), 4, !e.Item.Enabled ? Look.Header : e.Item.Selected ? Look.AccentHover : Look.Accent, e.Item.Enabled ? Look.Accent : Look.Line);
            // A chosen tab.
            else if (((ToolStripButton)e.Item).Checked) Look.Fill(e.Graphics, Look.Accent, new Rectangle(0, all.Bottom - Look.Px(3), all.Width, Look.Px(3)));
            else if (e.Item.Selected) Look.Shape(e.Graphics, all, 4, Look.Header, Look.Header);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Look.InkMuted
                : IsPrimary(e.Item) ? Look.OnAccent
                : e.Item is ToolStripButton button && !button.Checked && !button.CheckOnClick ? (ReferenceEquals(button.Tag, typeof(Look)) ? Look.InkMuted : Look.Accent)
                : Look.Ink;
            base.OnRenderItemText(e);
        }

        private static bool IsPrimary(ToolStripItem item) => ReferenceEquals(item.Tag, typeof(StripRenderer));
    }

    /// <summary>A text box in a frame, with the hint inside. A picker that narrows the same list stands before it.</summary>
    internal sealed class SearchBox : Panel
    {
        private readonly TextBox _text;
        private int _left;

        public SearchBox(TextBox text, ComboBox picker = null)
        {
            _text = text;
            text.BorderStyle = BorderStyle.None;
            text.Font = Look.Body;
            text.Dock = DockStyle.None;
            Dock = DockStyle.Top;
            Height = this.Px(38);
            if (picker != null)
            {
                picker.Font = Look.Body;
                picker.Dock = DockStyle.None;
                picker.TabIndex = 0;
                text.TabIndex = 1;
                Controls.Add(picker);
            }
            Controls.Add(text);
            if (Look.IsOn)
            {
                BackColor = Look.Ground;
                text.BackColor = Look.Surface;
                text.ForeColor = Look.Ink;
            }
            Resize += (s, e) =>
            {
                _left = this.Px(12);
                if (picker != null)
                {
                    var width = Math.Min(this.Px(190), Width / 2 - _left);
                    picker.SetBounds(_left, this.Px(17) - picker.PreferredHeight / 2, width, picker.PreferredHeight);
                    _left += width + this.Px(8);
                }
                text.SetBounds(_left + this.Px(9), this.Px(8), Width - _left - this.Px(30), text.PreferredHeight);
                Invalidate();
            };
            Click += (s, e) => text.Focus();
            text.GotFocus += (s, e) => Invalidate();
            text.LostFocus += (s, e) => Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Look.Shape(e.Graphics, new Rectangle(_left, this.Px(3), Width - _left - this.Px(12), this.Px(28)), 4, Look.IsOn ? Look.Surface : SystemColors.Window, !Look.IsOn ? SystemColors.WindowText : _text.Focused ? Look.Accent : Look.LineStrong);
        }
    }

    internal enum Glyph { None, Plus, Minus }

    /// <summary>A button of the action bar or of a dialog. Everything but the drawing is a standard button.</summary>
    internal sealed class LookButton : Button
    {
        private bool _isHot;

        [DefaultValue(Glyph.None)] public Glyph Glyph { get; set; }

        /// <summary>Filled with the accent. For the verb of a dialog.</summary>
        public bool IsPrimary { get; set; }

        /// <summary>On the bar, only an outline: it changes nothing.</summary>
        public bool IsQuiet { get; set; }

        public LookButton()
        {
            Font = Look.Strong;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public Size Wanted => new Size(TextRenderer.MeasureText(Text.Replace("&", ""), Font).Width + this.Px(Glyph == Glyph.None ? 24 : 42), this.Px(34));

        protected override void OnMouseEnter(EventArgs e) { _isHot = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e) { _isHot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Look.IsOn) { base.OnPaint(e); return; }
            var back = Parent?.BackColor ?? Look.Ground;
            var onBar = Parent is ActionBar;
            Color fill, ink, border;
            if (onBar) (fill, ink, border) = !Enabled ? (back, Look.OnBarMuted, Look.OnBarMuted) : IsQuiet ? (back, Look.OnBar, Look.OnBar) : (_isHot ? Look.OnBarMuted : Look.OnBar, Look.OnBarButton, Look.OnBar);
            else (fill, ink, border) = !Enabled ? (back, Look.InkMuted, Look.Line) : IsPrimary ? (_isHot ? Look.AccentHover : Look.Accent, Look.OnAccent, Look.Accent) : (_isHot ? Look.Header : Look.Surface, Look.Ink, Look.LineStrong);
            Look.Fill(e.Graphics, back, ClientRectangle);
            Look.Shape(e.Graphics, ClientRectangle, 4, fill, border);
            var left = this.Px(12);
            if (Glyph != Glyph.None)
            {
                var size = this.Px(10);
                var middle = Height / 2;
                using (var pen = new Pen(ink, this.Px(2)))
                {
                    e.Graphics.DrawLine(pen, left, middle, left + size, middle);
                    if (Glyph == Glyph.Plus) e.Graphics.DrawLine(pen, left + size / 2, middle - size / 2, left + size / 2, middle + size / 2);
                }
                left += this.Px(18);
            }
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | (ShowKeyboardCues ? 0 : TextFormatFlags.HidePrefix) | (Glyph == Glyph.None ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, Text, Font, Glyph == Glyph.None ? ClientRectangle : new Rectangle(left, 0, Width - left, Height), ink, flags);
            if (!Focused || !ShowFocusCues) return;
            using (var pen = new Pen(ink, 2)) e.Graphics.DrawRectangle(pen, 4, 4, Width - 8, Height - 8);
        }
    }

    /// <summary>A checkbox on the action bar.</summary>
    internal sealed class BarCheckBox : CheckBox
    {
        public BarCheckBox()
        {
            Font = Look.Small;
            AutoSize = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Look.IsOn) { base.OnPaint(e); return; }
            var back = Parent?.BackColor ?? Look.Bar;
            Look.Fill(e.Graphics, back, ClientRectangle);
            var side = this.Px(16);
            Look.Box(e.Graphics, new Rectangle(1, (Height - side) / 2, side, side), Checked, Look.OnBar, Look.OnBarButton, Look.OnBar, back);
            var area = new Rectangle(side + this.Px(8), 0, Width - side - this.Px(8), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, area, Enabled ? Look.OnBar : Look.OnBarMuted, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) using (var pen = new Pen(Look.OnBar)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>A warning below the toolbar that stays as long as it is true, with at most one button.</summary>
    internal sealed class MessageLine : Panel
    {
        private readonly Label _label = new Label { AutoSize = false, UseMnemonic = false };
        private readonly LookButton _button;

        public MessageLine(LookButton button = null)
        {
            Dock = DockStyle.Top;
            Visible = false;
            _label.Font = Look.Body;
            Controls.Add(_label);
            _button = button;
            if (button != null) Controls.Add(button);
            if (!Look.IsOn) return;
            BackColor = Look.WarningTint;
            _label.ForeColor = Look.Warning;
        }

        public override string Text
        {
            get => _label.Text;
            set { _label.Text = value; AccessibleName = value; Arrange(); }
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        private void Arrange()
        {
            if (Width == 0) return;
            var edge = this.Px(12);
            var button = _button?.Wanted ?? Size.Empty;
            var room = Width - 2 * edge - (_button == null ? 0 : button.Width + edge);
            // The label breaks its lines a little earlier than MeasureText does.
            var text = TextRenderer.MeasureText(_label.Text, _label.Font, new Size(room - this.Px(8), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var height = Math.Max(text.Height + this.Px(12), _button == null ? 0 : button.Height + this.Px(8));
            _label.SetBounds(edge, (height - text.Height) / 2, room, text.Height);
            _button?.SetBounds(Width - edge - button.Width, (height - button.Height) / 2, button.Width, button.Height);
            if (Height != height) Height = height;
        }
    }

    /// <summary>Text on the bar that can still be read while the bar is switched off. Windows would draw it embossed in grey.</summary>
    internal sealed class BarText : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || !Look.IsOn) base.OnPaint(e);
            else Look.Text(e.Graphics, Text, Font, Look.OnBarMuted, new Rectangle(this.Px(3), 0, Width - this.Px(3), Height));
        }
    }

    /// <summary>
    /// The bar at the bottom of every tool: what is checked, where, and what can be done with it.
    /// Dark, and deep red when the connection is marked as Production.
    /// </summary>
    internal sealed class ActionBar : Panel
    {
        private readonly Label _headline = new BarText { AutoSize = false, UseMnemonic = false, AutoEllipsis = true };
        private readonly Label _detail = new BarText { AutoSize = false, UseMnemonic = false, AutoEllipsis = true };
        private Control[] _actions = new Control[0];
        private bool _isProduction;

        public ActionBar()
        {
            Dock = DockStyle.Bottom;
            Controls.Add(_headline);
            Controls.Add(_detail);
            Colour();
            _headline.Font = Look.Section;
            _detail.Font = Look.Small;
        }

        /// <param name="actions">From left to right. The last one stands in the corner.</param>
        public void SetActions(params Control[] actions)
        {
            _actions = actions;
            Controls.AddRange(actions);
            Colour();
        }

        public void Say(string headline, string detail, bool isProduction)
        {
            _headline.Text = headline;
            _detail.Text = isProduction ? "Production: " + detail : detail;
            AccessibleName = headline + ". " + _detail.Text;
            if (_isProduction == isProduction) return;
            _isProduction = isProduction;
            Colour();
        }

        private void Colour()
        {
            if (!Look.IsOn) return;
            BackColor = _isProduction ? Look.BarProduction : Look.Bar;
            foreach (Control child in Controls) child.BackColor = BackColor;
            _headline.ForeColor = Look.OnBar;
            _detail.ForeColor = Look.OnBarMuted;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Arrange(); }

        /// <summary>Puts the actions beside the text, or below it if there is too little room.</summary>
        public void Arrange()
        {
            if (_actions.Length == 0 || Width == 0) return;
            int gap = this.Px(8), edge = this.Px(16), row = this.Px(34);
            var widths = _actions.Select(a => a is LookButton b ? b.Wanted.Width : this.Px(200)).ToArray();
            var needed = widths.Sum() + gap * _actions.Length;
            var isStacked = Width - needed - 2 * edge < this.Px(280);
            var height = this.Px(isStacked ? 98 : 60);
            if (Height != height) Height = height;
            var room = isStacked ? Width - 2 * edge : Width - needed - 2 * edge;
            _headline.SetBounds(edge - 3, this.Px(10), room, this.Px(20));
            _detail.SetBounds(edge - 3, this.Px(31), room, this.Px(18));
            var top = isStacked ? this.Px(54) : (height - row) / 2;
            var right = Width - this.Px(12);
            for (var i = _actions.Length - 1; i >= 0; i--)
            {
                right -= widths[i];
                _actions[i].SetBounds(right, top, widths[i], row);
                right -= gap;
            }
        }
    }
}
