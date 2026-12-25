using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using AddonLook;
using McTools.Xrm.Connection;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>
    /// Asks before a change and shows what came of it. A MessageBox can neither scroll nor name its
    /// buttons after the action. Everything is a standard control, so keyboard, screen reader and contrast
    /// themes work as everywhere else.
    /// </summary>
    internal sealed class MessageDialog : Form
    {
        private readonly TableLayoutPanel _layout;
        private readonly List<Label> _labels = new List<Label>();
        private readonly RichTextBox _details;
        private readonly string _text, _fullText;
        private readonly int _leastUseful;

        /// <summary>Cancel is the default, also for Enter: a stray key must not change who has access.</summary>
        /// <param name="loss">Who loses something, right below the question. Empty if nobody does.</param>
        /// <param name="verb">What the button does, for example "Add roles".</param>
        public static bool Ask(IWin32Window owner, string question, string loss, DialogEnvironment environment, IReadOnlyCollection<string> warnings, string details, string verb)
        {
            using (var dialog = new MessageDialog("Review", question, loss, environment, warnings, details, verb, "Back"))
                return dialog.ShowOver(owner) == DialogResult.OK;
        }

        public static void Tell(IWin32Window owner, string title, string headline, DialogEnvironment environment, string details)
        {
            using (var dialog = new MessageDialog(title, headline, "", environment, new string[0], details, null, "Close"))
                dialog.ShowOver(owner);
        }

        /// <summary>Not much higher than the tool, and never higher than the screen, or the buttons would be below it.</summary>
        private DialogResult ShowOver(IWin32Window owner)
        {
            var host = (owner as Control)?.FindForm();
            if (host != null)
                Height = Math.Min(Height, Math.Min(Screen.FromControl(host).WorkingArea.Height, Math.Max(_leastUseful, host.Height * 9 / 10)));
            return ShowDialog(owner);
        }

        private MessageDialog(string title, string headline, string loss, DialogEnvironment environment, IReadOnlyCollection<string> warnings, string details, string verb, string close)
        {
            // A multi-line TextBox shows a bare \n as nothing.
            details = details.Replace("\r\n", "\n").Replace("\n", "\r\n");
            var intro = new[] { headline, loss, environment.Text }.Concat(warnings.Select(w => "Warning: " + w)).Where(text => text.Length > 0).ToList();
            var place = loss.Length > 0 ? 2 : 1;
            _text = details;
            _fullText = string.Join("\r\n", new[] { title }.Concat(intro)) + "\r\n\r\n" + details;

            Text = title;
            Font = Look.Body;
            if (Look.IsOn) BackColor = Look.Surface;
            // Read out when the dialog opens. The focus is on a button, which says nothing about these.
            AccessibleDescription = string.Join(" ", intro);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            SizeGripStyle = SizeGripStyle.Show;

            _layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(24, 20, 24, 16) };
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            for (var i = 0; i < intro.Count; i++)
            {
                var label = new Label
                {
                    Text = intro[i],
                    AutoSize = true,
                    UseMnemonic = false,
                    Margin = new Padding(0, 0, 0, 8),
                    Font = i == 0 ? Look.Title : i < place ? Look.Strong : Look.Body
                };
                if (i >= place) label.Padding = new Padding(10, 6, 10, 6);
                if (Look.IsOn && i >= place)
                {
                    label.Dock = DockStyle.Fill;
                    label.BackColor = i == place ? environment.Color : Look.WarningTint;
                    label.ForeColor = i == place ? Look.OnBar : Look.Warning;
                }
                else if (Look.IsOn && i > 0) label.ForeColor = Look.Loss;
                _labels.Add(label);
                AddRow(label, new RowStyle(SizeType.AutoSize));
            }

            _details = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                BorderStyle = Look.IsOn ? BorderStyle.None : BorderStyle.FixedSingle,
                DetectUrls = false,
                BackColor = SystemColors.Window,
                ForeColor = SystemColors.WindowText,
                AccessibleName = "Details",
                TabIndex = 1
            };
            AddRow(_details, new RowStyle(SizeType.Percent, 100f));

            var buttons = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 10, 0, 0), TabIndex = 2 };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var copy = NewButton("C&opy text", DialogResult.None);
            copy.Click += (s, e) => Copy();
            buttons.Controls.Add(copy, 0, 0);
            if (verb != null) buttons.Controls.Add(NewButton(verb, DialogResult.OK, isPrimary: true, isRed: environment.IsProduction), 3, 0);
            var closeButton = NewButton(close, DialogResult.Cancel);
            buttons.Controls.Add(closeButton, verb != null ? 2 : 3, 0);
            AddRow(buttons, new RowStyle(SizeType.AutoSize));

            Controls.Add(_layout);
            AcceptButton = closeButton;
            CancelButton = closeButton;
            ActiveControl = closeButton;

            // In units of the font, so it also fits at 200% scaling.
            var line = Font.Height;
            var width = 44 * line;
            // A label still has the limit of the small window that the form was until now.
            LimitLabels(width);
            // More lines than these don't make it higher.
            var start = string.Join("\r\n", details.Split(new[] { "\r\n" }, StringSplitOptions.None).Take(22));
            var lines = TextRenderer.MeasureText(start, Font, new Size(width - 5 * line, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height / line;
            var introHeight = _labels.Sum(l => l.GetPreferredSize(new Size(width - 24, 0)).Height + 8);
            ClientSize = new Size(width, introHeight + (Math.Max(3, Math.Min(lines + 1, 22)) + 5) * line);
            MinimumSize = new Size(26 * line, 12 * line);
            _leastUseful = introHeight + 12 * line;
        }

        /// <summary>
        /// What is given is green, what is taken or left without anything red. The sign in front says the same. All at once,
        /// because colouring line by line took seconds for a thousand changes.
        /// </summary>
        private static string Coloured(string text)
        {
            string Rgb(Color color) => $@"\red{color.R}\green{color.G}\blue{color.B};";
            // RTF counts in half points.
            var rtf = new StringBuilder($@"{{\rtf1\ansi\uc1\deff0{{\fonttbl{{\f0 {Look.Body.Name};}}{{\f1 {Look.Strong.Name};}}}}{{\colortbl;{Rgb(Look.Gain)}{Rgb(Look.Loss)}}}\fs{Math.Round(Look.Body.SizeInPoints * 2)} ");
            var lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) rtf.Append(@"\par ");
                var isGain = lines[i].StartsWith("+  ");
                var isLoss = lines[i].StartsWith("\u2212  ") || lines[i].StartsWith("!  ");
                if (isGain || isLoss) rtf.Append(isGain ? @"{\f1\cf1 " : @"{\f1\cf2 ");
                AppendPlain(rtf, lines[i]);
                if (isGain || isLoss) rtf.Append('}');
            }
            return rtf.Append('}').ToString();
        }

        /// <summary>A name can hold what means something in RTF.</summary>
        private static void AppendPlain(StringBuilder rtf, string text)
        {
            foreach (var letter in text)
            {
                if (letter == '\\' || letter == '{' || letter == '}') rtf.Append('\\').Append(letter);
                else if (letter == '\t') rtf.Append(@"\tab ");
                else if (letter < ' ') continue;
                else if (letter < 128) rtf.Append(letter);
                else rtf.Append(@"\u").Append(((short)letter).ToString(CultureInfo.InvariantCulture)).Append('?');
            }
        }

        private void AddRow(Control control, RowStyle style)
        {
            _layout.RowStyles.Add(style);
            _layout.Controls.Add(control, 0, _layout.RowCount = _layout.RowStyles.Count - 1);
        }

        private static Button NewButton(string text, DialogResult result, bool isPrimary = false, bool isRed = false) => new LookButton
        {
            Text = text,
            DialogResult = result,
            IsPrimary = isPrimary,
            IsLoss = isRed,
            MinimumSize = new Size(88, 34),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(6, 0, 0, 0)
        };

        // Only here: the box reads its text again when Windows creates it, which takes long with a thousand changes.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (Look.IsOn) _details.Rtf = Coloured(_text);
            else _details.Text = _text;
        }

        // Labels only wrap at a width they are told.
        protected override void OnLayout(LayoutEventArgs e)
        {
            LimitLabels(ClientSize.Width);
            base.OnLayout(e);
        }

        private void LimitLabels(int width)
        {
            foreach (var label in _labels)
                label.MaximumSize = new Size(width - _layout.Padding.Horizontal, 0);
        }

        private void Copy()
        {
            try
            {
                Clipboard.SetText(_fullText);
            }
            catch (ExternalException)
            {
                // Another program holds the clipboard. The text can still be marked and copied by hand.
                _details.Focus();
                _details.SelectAll();
            }
        }
    }

    /// <summary>The environment that a question or a result is about. The tool can be connected to another one by then.</summary>
    internal sealed class DialogEnvironment
    {
        private readonly string _shortName;

        public DialogEnvironment(ConnectionDetail connection)
        {
            Name = EnvironmentInfo.NameOf(connection);
            _shortName = EnvironmentInfo.NameOf(connection, withMark: !EnvironmentInfo.IsProduction(connection));
            IsProduction = EnvironmentInfo.IsProduction(connection);
        }

        public string Name { get; }

        public bool IsProduction { get; }

        public string Text => (IsProduction ? "Production: " : "Environment: ") + _shortName;

        public Color Color => IsProduction ? Look.BarProduction : Look.Bar;
    }
}
