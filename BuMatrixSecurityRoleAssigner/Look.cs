using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Forms.Automation;

namespace AddonLook
{
    /// <summary>
    /// The shared look of all add-ons, for XrmToolBox. Same values as in Power Platform ToolBox: change them in the
    /// design system and generate this part again. With a Windows contrast theme everything here steps aside and the
    /// system draws the controls.
    /// </summary>
    internal static class Look
    {
        public static readonly Color Ground = Color.FromArgb(235, 237, 242);
        public static readonly Color Surface = Color.FromArgb(255, 255, 255);
        public static readonly Color Header = Color.FromArgb(243, 245, 249);
        public static readonly Color Line = Color.FromArgb(220, 223, 230);
        public static readonly Color LineStrong = Color.FromArgb(128, 133, 145);
        public static readonly Color Ink = Color.FromArgb(20, 22, 27);
        public static readonly Color InkMuted = Color.FromArgb(87, 91, 102);
        public static readonly Color Accent = Color.FromArgb(36, 80, 224);
        public static readonly Color AccentHover = Color.FromArgb(28, 64, 185);
        public static readonly Color OnAccent = Color.FromArgb(255, 255, 255);
        public static readonly Color AccentTint = Color.FromArgb(233, 238, 253);
        public static readonly Color Bar = Color.FromArgb(20, 22, 27);
        public static readonly Color BarProduction = Color.FromArgb(179, 35, 26);
        public static readonly Color OnBar = Color.FromArgb(255, 255, 255);
        public static readonly Color OnBarMuted = Color.FromArgb(214, 217, 225);
        public static readonly Color OnBarButton = Color.FromArgb(20, 22, 27);
        public static readonly Color Gain = Color.FromArgb(12, 106, 60);
        public static readonly Color GainTint = Color.FromArgb(230, 246, 237);
        public static readonly Color Loss = Color.FromArgb(179, 35, 26);
        public static readonly Color LossHover = Color.FromArgb(146, 27, 20);
        public static readonly Color LossTint = Color.FromArgb(253, 236, 235);
        public static readonly Color Warning = Color.FromArgb(110, 74, 0);
        public static readonly Color WarningTint = Color.FromArgb(255, 243, 214);
        public static readonly Color Error = Color.FromArgb(179, 35, 26);
        public static readonly Color ErrorTint = Color.FromArgb(253, 236, 235);
        public static readonly Color Done = Color.FromArgb(12, 106, 60);
        public static readonly Color DoneTint = Color.FromArgb(230, 246, 237);

        /// <summary>What is picked, and the one button for the next step.</summary>
        public static readonly Color Lead = Ink, LeadHover = Color.FromArgb(52, 56, 66), OnLead = Surface;
        /// <summary>A search box or filter on white.</summary>
        public static readonly Color Field = Color.FromArgb(239, 241, 245);
        /// <summary>Behind a match of the search.</summary>
        public static readonly Color Mark = Color.FromArgb(255, 229, 138), MarkOnLead = Color.FromArgb(107, 82, 0);

        /// <summary>A row under the mouse. On the ground a little darker, on a white sheet the colour of a header.</summary>
        public static Color HoverOn(Color ground) => ground == Ground ? Color.FromArgb(226, 228, 234) : Header;

        public const string Family = "Segoe UI", StrongFamily = "Segoe UI Semibold";
        public static readonly Font Body = new Font(Family, 9.75f), Strong = new Font(StrongFamily, 9.75f), Small = new Font(Family, 9f);
        public static readonly Font Section = new Font(StrongFamily, 10.5f), Title = new Font(StrongFamily, 13.5f), TabFont = new Font(Family, 10.5f), Headline = new Font(StrongFamily, 18f);

        public static bool IsOn => !SystemInformation.HighContrast;

        /// <summary>
        /// Whether the text that a connection is marked with says Production. "Not production", "Pre-prod" and "Products"
        /// don't. Bar and dialog both ask this, so that they never disagree.
        /// </summary>
        public static bool IsProduction(string mark) =>
            Regex.IsMatch(mark ?? "", @"(?<!\b(no|non|not|pre|kein|keine|nicht|vor)[\s_-]*)(prod|prd|production|productive|produktion|produktiv)(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Does it now, and again when the user turns a contrast theme on or off.</summary>
        public static void Follow(Control control, Action colour)
        {
            colour();
            control.SystemColorsChanged += (s, e) =>
            {
                colour();
                control.Invalidate(true);
            };
        }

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
            foreach (var label in strip.Items.OfType<ToolStripLabel>().Where(i => i.Alignment == ToolStripItemAlignment.Right)) KeepShown(strip, label);
            Follow(strip, () =>
            {
                strip.BackColor = IsOn ? Ground : Color.Empty;
                strip.ForeColor = IsOn ? Ink : Color.Empty;
                if (IsOn) strip.Renderer = new StripRenderer(isToolbar);
                else strip.RenderMode = ToolStripRenderMode.System;
            });
        }

        /// <summary>A strip leaves out an item that doesn't fit. The environment must stay, so it is cut off instead.</summary>
        private static void KeepShown(ToolStrip strip, ToolStripLabel label)
        {
            label.AutoSize = false;
            label.Overflow = ToolStripItemOverflow.Never;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Margin = Padding.Empty;
            void Fit()
            {
                var others = strip.Items.Cast<ToolStripItem>().Where(i => i != label && i.Available).Sum(i => (i.AutoSize ? TextRenderer.MeasureText(i.Text, i.Font).Width + Px(8) : i.Width) + i.Margin.Horizontal);
                var room = strip.Width - strip.Padding.Horizontal - others - label.Margin.Horizontal - Px(8);
                // As high as the strip, so that the text stands in the middle. With too little room the other items go to the overflow menu.
                label.Size = new Size(Math.Min(TextRenderer.MeasureText(label.Text, strip.Font).Width + Px(4), Math.Max(Px(140), room)), strip.Height - 1);
            }
            strip.SizeChanged += (s, e) => Fit();
            foreach (ToolStripItem item in strip.Items) item.TextChanged += (s, e) => Fit();
            Fit();
        }

        /// <summary>Marks the one button that reads the data.</summary>
        public static void Primary(ToolStripButton button)
        {
            button.Tag = typeof(StripRenderer);
            button.DisplayStyle = ToolStripItemDisplayStyle.Text;
            button.AutoSize = false;
            button.Font = Strong;
            button.Margin = Padding.Empty;
            button.Overflow = ToolStripItemOverflow.Never;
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
            var height = new ImageList { ImageSize = new Size(1, list.Px(19)) };
            list.SmallImageList = height;
            list.Disposed += (s, e) => height.Dispose();
            Follow(list, () =>
            {
                list.BorderStyle = IsOn ? BorderStyle.None : BorderStyle.FixedSingle;
                list.BackColor = IsOn ? Surface : SystemColors.Window;
                list.ForeColor = IsOn ? Ink : SystemColors.WindowText;
                list.OwnerDraw = IsOn;
            });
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
                // Space changes every selected row, so a selected one must show before it is checked.
                Fill(e.Graphics, on ? AccentTint : e.Item.Selected && list.Focused ? Header : Surface, bounds);
                var isName = e.ColumnIndex == 0;
                if (isName && list.CheckBoxes) Box(e.Graphics, new Rectangle(bounds.X + list.Px(12), bounds.Y + (bounds.Height - list.Px(16)) / 2, list.Px(16), list.Px(16)), e.Item.Checked, Accent, OnAccent, LineStrong, Surface);
                Text(e.Graphics, e.SubItem.Text, isName && on ? Strong : Body, isName && (on || !isRepeated(e.ItemIndex)) ? Ink : InkMuted, Cell(list, bounds, e.ColumnIndex, list.CheckBoxes), Align(e.Header));
                Rule(e.Graphics, bounds);
                if (list.Focused && e.Item.Focused) FramePart(e.Graphics, bounds, isName, e.Header.DisplayIndex == list.Columns.Cast<ColumnHeader>().Where(c => c.Width > 0).Max(c => c.DisplayIndex));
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
            grid.RowTemplate.Height = Px(20);
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Px(24);
            grid.ColumnHeadersDefaultCellStyle.Font = Strong;
            grid.DefaultCellStyle.Font = Body;
            grid.ColumnHeadersDefaultCellStyle.Padding = grid.DefaultCellStyle.Padding = new Padding(Px(6), 0, 0, 0);
            // A grid selects its first row when it is filled, which looks as if someone chose it.
            grid.SelectionChanged += (s, e) =>
            {
                if (!grid.Focused) grid.ClearSelection();
            };
            Follow(grid, () => Colour(grid));
        }

        private static void Colour(DataGridView grid)
        {
            grid.EnableHeadersVisualStyles = !IsOn;
            if (!IsOn)
            {
                grid.BackgroundColor = SystemColors.Window;
                grid.GridColor = SystemColors.WindowText;
                foreach (var style in new[] { grid.ColumnHeadersDefaultCellStyle, grid.DefaultCellStyle })
                {
                    style.BackColor = SystemColors.Window;
                    style.ForeColor = SystemColors.WindowText;
                    style.SelectionBackColor = SystemColors.Highlight;
                    style.SelectionForeColor = SystemColors.HighlightText;
                }
                return;
            }
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Surface;
            grid.GridColor = Line;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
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

        /// <summary>What can't be used yet, on the bar: only a little lighter than the bar.</summary>
        public static Color Faint(Color bar) => Color.FromArgb(bar.R + (255 - bar.R) * 9 / 100, bar.G + (255 - bar.G) * 9 / 100, bar.B + (255 - bar.B) * 9 / 100);

        public static void Rule(Graphics g, Rectangle bounds)
        {
            using (var pen = new Pen(Line)) g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        }

        public static void Frame(Graphics g, Rectangle bounds, Color color)
        {
            using (var pen = new Pen(color, 2)) g.DrawRectangle(pen, bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2);
        }

        // A row is drawn cell by cell, so each cell draws its part of the frame around the row.
        private static void FramePart(Graphics g, Rectangle cell, bool isFirst, bool isLast)
        {
            Fill(g, Accent, new Rectangle(cell.X, cell.Y, cell.Width, 2));
            Fill(g, Accent, new Rectangle(cell.X, cell.Bottom - 2, cell.Width, 2));
            if (isFirst) Fill(g, Accent, new Rectangle(cell.X, cell.Y, 2, cell.Height));
            if (isLast) Fill(g, Accent, new Rectangle(cell.Right - 2, cell.Y, 2, cell.Height));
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

        /// <summary>Around what has the keyboard.</summary>
        public static void Ring(Graphics g, Rectangle bounds, float radius, Color color)
        {
            var before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(new RectangleF(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2), radius))
            using (var pen = new Pen(color, 2)) g.DrawPath(pen, path);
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
            if (IsPrimary(e.Item)) Look.Shape(e.Graphics, new Rectangle(0, (all.Height - Look.Px(28)) / 2, all.Width, Look.Px(28)), Look.Px(7), !e.Item.Enabled ? Look.Header : e.Item.Selected ? Look.LeadHover : Look.Lead, e.Item.Enabled ? Look.Lead : Look.Line);
            // A chosen tab.
            else if (((ToolStripButton)e.Item).Checked) Look.Fill(e.Graphics, Look.Accent, new Rectangle(0, all.Bottom - Look.Px(3), all.Width, Look.Px(3)));
            else if (e.Item.Selected) Look.Shape(e.Graphics, all, Look.Px(6), Look.Header, Look.Header);
            // Selected is also what the mouse is over. Only the keyboard gives the strip the focus.
            if (e.Item.Selected && e.ToolStrip.ContainsFocus) Look.Frame(e.Graphics, all, Look.Ink);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Look.InkMuted
                : IsPrimary(e.Item) ? Look.OnAccent
                : e.Item is ToolStripButton button && !button.Checked && !button.CheckOnClick ? (ReferenceEquals(button.Tag, typeof(Look)) ? Look.InkMuted : Look.Accent)
                : Look.Ink;
            if (e.Item is ToolStripLabel) e.TextFormat |= TextFormatFlags.EndEllipsis;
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
            Colour();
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

        protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); Colour(); }

        private void Colour()
        {
            BackColor = Look.IsOn ? Look.Ground : Color.Empty;
            _text.BackColor = Look.IsOn ? Look.Surface : SystemColors.Window;
            _text.ForeColor = Look.IsOn ? Look.Ink : SystemColors.WindowText;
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

        /// <summary>With IsPrimary: takes access away. Orange-brown instead of the accent, as everything that is lost.</summary>
        public bool IsLoss { get; set; }

        /// <summary>It changes nothing. On the bar only an outline, elsewhere only text.</summary>
        public bool IsQuiet { get; set; }

        /// <summary>
        /// False while something is missing, such as a checked row. It looks switched off, but can be pressed, also with
        /// the keyboard, and then says what is missing.
        /// </summary>
        public bool IsReady
        {
            get => _isReady;
            set
            {
                if (_isReady == value) return;
                _isReady = value;
                AccessibleDescription = value ? null : "Not ready yet. Press it to hear what is missing.";
                Invalidate();
            }
        }

        private bool _isReady = true;

        public LookButton()
        {
            Font = Look.Strong;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public Size Wanted => new Size(TextRenderer.MeasureText(Text.Replace("&", ""), Font).Width + this.Px(Glyph == Glyph.None ? 24 : 42), this.Px(34));

        public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(Wanted.Width, MinimumSize.Width), Math.Max(Wanted.Height, MinimumSize.Height));

        protected override void OnMouseEnter(EventArgs e) { _isHot = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e) { _isHot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Look.IsOn) { base.OnPaint(e); return; }
            var back = Parent?.BackColor ?? Look.Ground;
            var onBar = Parent is ActionBar;
            Color fill, ink, border;
            if (onBar) (fill, ink, border) = !Enabled || !IsReady ? (Look.Faint(back), Look.OnBarMuted, Look.Faint(back)) : IsQuiet ? (back, Look.OnBar, Look.OnBar) : (_isHot ? Look.OnBarMuted : Look.OnBar, Look.OnBarButton, Look.OnBar);
            else (fill, ink, border) = !Enabled ? (back, Look.InkMuted, IsQuiet ? back : Look.Line) : IsPrimary && IsLoss ? (_isHot ? Look.LossHover : Look.Loss, Look.OnAccent, Look.Loss) : !IsReady ? (Look.Line, Look.InkMuted, Look.Line) : IsPrimary ? (_isHot ? Look.LeadHover : Look.Lead, Look.OnLead, Look.Lead) : IsQuiet ? (_isHot ? Look.Header : back, Look.InkMuted, back) : (_isHot ? Look.Header : Look.Surface, Look.Ink, Look.Line);
            Look.Fill(e.Graphics, back, ClientRectangle);
            Look.Shape(e.Graphics, ClientRectangle, this.Px(8), fill, border);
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
            // What Enter does in a dialog, also before the keyboard was used.
            if (!onBar && !IsPrimary && IsDefault && Enabled) Look.Frame(e.Graphics, ClientRectangle, Look.Accent);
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

    /// <summary>The red band on top of every tool that can write, as long as it is connected to Production.</summary>
    internal sealed class ProductionBand : Label
    {
        public ProductionBand()
        {
            Dock = DockStyle.Top;
            AutoSize = false;
            AutoEllipsis = true;
            UseMnemonic = false;
            Visible = false;
            Height = this.Px(28);
            Font = Look.Strong;
            TextAlign = ContentAlignment.MiddleCenter;
            Look.Follow(this, () =>
            {
                BackColor = Look.IsOn ? Look.BarProduction : SystemColors.Highlight;
                ForeColor = Look.IsOn ? Look.OnBar : SystemColors.HighlightText;
            });
        }

        public void Say(bool isProduction, string environment)
        {
            Text = "PRODUCTION, " + environment;
            Visible = isProduction;
        }
    }

    /// <summary>Error: it failed. Warning: it can go wrong. Done: something was changed. Info: nothing was wrong and nothing was changed.</summary>
    internal enum Tone { Warning, Error, Done, Info }

    /// <summary>
    /// One sentence about the whole tool, below the toolbar, with at most one button. A warning stays as long as it is
    /// true, a result until the next change or load. A sentence that needs no decision stands here and not in a message box.
    /// </summary>
    internal sealed class MessageLine : Panel
    {
        // Narrator and NVDA read a new text of a live region out.
        private readonly Label _label = new Label { AutoSize = false, UseMnemonic = false, LiveSetting = AutomationLiveSetting.Polite };
        private readonly LookButton _button;
        private Tone _tone;
        private bool _hidesButton;

        /// <summary>Not Visible: that is false as long as the whole tool is hidden.</summary>
        public bool IsShown { get; private set; }

        protected override void SetVisibleCore(bool value)
        {
            IsShown = value;
            base.SetVisibleCore(value);
        }

        // Not Visible: that is false as long as the line itself is hidden.
        private bool HasButton => _button != null && !_hidesButton;

        public MessageLine(LookButton button = null)
        {
            Dock = DockStyle.Top;
            Visible = false;
            _label.Font = Look.Body;
            Controls.Add(_label);
            _button = button;
            if (button != null) Controls.Add(button);
            Colour();
        }

        public override string Text
        {
            get => _label.Text;
            set { _label.Text = value; AccessibleName = value; Arrange(); }
        }

        /// <summary>Shows it. Colour is never the only sign, so an error and a warning say what they are.</summary>
        /// <param name="hasButton">Whether the button belongs to this sentence.</param>
        public void Say(Tone tone, string text, bool hasButton = false)
        {
            _tone = tone;
            _hidesButton = !hasButton;
            if (_button != null) _button.Visible = hasButton;
            Colour();
            Visible = true;
            Text = (tone == Tone.Error ? "Error: " : tone == Tone.Warning ? "Warning: " : "") + text;
        }

        protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); Colour(); }

        private void Colour()
        {
            BackColor = !Look.IsOn ? Color.Empty : _tone == Tone.Error ? Look.ErrorTint : _tone == Tone.Done ? Look.DoneTint : _tone == Tone.Info ? Look.Header : Look.WarningTint;
            _label.ForeColor = !Look.IsOn ? Color.Empty : _tone == Tone.Error ? Look.Error : _tone == Tone.Done ? Look.Done : _tone == Tone.Info ? Look.Ink : Look.Warning;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        private void Arrange()
        {
            if (Width == 0) return;
            var edge = this.Px(12);
            var button = HasButton ? _button.Wanted : Size.Empty;
            var room = Width - 2 * edge - (HasButton ? button.Width + edge : 0);
            // The label breaks its lines a little earlier than MeasureText does.
            var text = TextRenderer.MeasureText(_label.Text, _label.Font, new Size(room - this.Px(8), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var height = Math.Max(text.Height + this.Px(12), HasButton ? button.Height + this.Px(8) : 0);
            _label.SetBounds(edge, (height - text.Height) / 2, room, text.Height);
            if (HasButton) _button.SetBounds(Width - edge - button.Width, (height - button.Height) / 2, button.Width, button.Height);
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
    /// Dark. In Production deep red and with the word in white, because colour alone is not enough.
    /// </summary>
    internal sealed class ActionBar : Panel
    {
        private readonly Label _mark = new Label { Text = "Production", TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        private readonly Label _headline = new BarText { AutoSize = false, UseMnemonic = false, AutoEllipsis = true, LiveSetting = AutomationLiveSetting.Polite };
        private readonly Label _detail = new BarText { AutoSize = false, UseMnemonic = false, AutoEllipsis = true };
        private Control[] _actions = new Control[0];
        private bool _isProduction;

        public ActionBar()
        {
            Dock = DockStyle.Bottom;
            Controls.Add(_mark);
            Controls.Add(_headline);
            Controls.Add(_detail);
            Colour();
            _mark.Font = new Font(Look.StrongFamily, 9f);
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

        /// <param name="isProduction">Whether something in Production can be changed here. False in a tool that only reads.</param>
        public void Say(string headline, string detail, bool isProduction)
        {
            _headline.Text = headline;
            _detail.Text = detail;
            AccessibleName = (isProduction ? "Production. " : "") + headline + ". " + detail;
            if (_isProduction == isProduction) return;
            _isProduction = isProduction;
            _mark.Visible = isProduction;
            Colour();
            Arrange();
        }

        protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); Colour(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // A contrast theme gives bar and lists the same ground.
            if (!Look.IsOn) e.Graphics.DrawLine(SystemPens.WindowText, 0, 0, Width, 0);
        }

        private void Colour()
        {
            BackColor = !Look.IsOn ? Color.Empty : _isProduction ? Look.BarProduction : Look.Bar;
            foreach (Control child in Controls) child.BackColor = Look.IsOn ? BackColor : Color.Empty;
            _headline.ForeColor = Look.IsOn ? Look.OnBar : Color.Empty;
            _detail.ForeColor = Look.IsOn ? Look.OnBarMuted : Color.Empty;
            _mark.BackColor = Look.IsOn ? Look.OnBar : SystemColors.Highlight;
            _mark.ForeColor = Look.IsOn ? Look.BarProduction : SystemColors.HighlightText;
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
            // In a very narrow window the actions take more than one row, the last one always in the corner.
            var rows = new List<int[]>();
            var rest = Enumerable.Range(0, _actions.Length).ToList();
            while (rest.Count > 0)
            {
                var used = 0;
                var count = rest.AsEnumerable().Reverse().TakeWhile(i => (used += widths[i] + gap) <= Width - this.Px(12) || !isStacked).Count();
                rows.Insert(0, rest.Skip(rest.Count - Math.Max(1, count)).ToArray());
                rest.RemoveRange(rest.Count - Math.Max(1, count), Math.Max(1, count));
            }
            var height = isStacked ? this.Px(56) + rows.Count * (row + this.Px(8)) : this.Px(60);
            if (Height != height) Height = height;
            var room = isStacked ? Width - 2 * edge : Width - needed - 2 * edge;
            var mark = _isProduction ? TextRenderer.MeasureText(_mark.Text, _mark.Font).Width + this.Px(8) : 0;
            _mark.SetBounds(edge, this.Px(11), mark, this.Px(18));
            if (mark > 0) mark += this.Px(8);
            _headline.SetBounds(edge - 3 + mark, this.Px(10), room - mark, this.Px(20));
            _detail.SetBounds(edge - 3, this.Px(31), room, this.Px(18));
            var top = isStacked ? this.Px(54) : (height - row) / 2;
            foreach (var line in rows)
            {
                var right = Width - this.Px(12);
                foreach (var i in line.AsEnumerable().Reverse())
                {
                    var width = Math.Min(widths[i], right - this.Px(4));
                    right -= width;
                    _actions[i].SetBounds(right, top, width, row);
                    right -= gap;
                }
                top += row + this.Px(8);
            }
        }
    }
}
