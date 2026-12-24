using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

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
        private readonly TextBox _details;
        private readonly string _fullText;
        private readonly int _leastUseful;

        /// <summary>Cancel is the default, also for Enter: a stray key must not change who has access.</summary>
        /// <param name="verb">What the button does, for example "Add roles".</param>
        public static bool Ask(IWin32Window owner, string question, string environment, IReadOnlyCollection<string> warnings, string details, string verb)
        {
            using (var dialog = new MessageDialog(verb, question, environment, warnings, details, verb, "Cancel"))
                return dialog.ShowOver(owner) == DialogResult.OK;
        }

        public static void Tell(IWin32Window owner, string title, string headline, string environment, string details)
        {
            using (var dialog = new MessageDialog(title, headline, environment, new string[0], details, null, "Close"))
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

        private MessageDialog(string title, string headline, string environment, IReadOnlyCollection<string> warnings, string details, string verb, string close)
        {
            // A multi-line TextBox shows a bare \n as nothing.
            details = details.Replace("\r\n", "\n").Replace("\n", "\r\n");
            var intro = new[] { headline, environment }.Concat(warnings.Select(w => "Warning: " + w)).Where(t => !string.IsNullOrEmpty(t)).ToList();
            _fullText = string.Join("\r\n", new[] { title }.Concat(intro)) + "\r\n\r\n" + details;

            Text = title;
            Font = SystemFonts.MessageBoxFont;
            // Read out when the dialog opens. The focus is on a button, which says nothing about these.
            AccessibleDescription = string.Join(" ", intro);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            SizeGripStyle = SizeGripStyle.Show;

            _layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            foreach (var text in intro)
            {
                var isHeadline = _labels.Count == 0;
                var isWarning = text.StartsWith("Warning: ", StringComparison.Ordinal);
                var label = new Label
                {
                    Text = text,
                    AutoSize = true,
                    UseMnemonic = false,
                    Margin = new Padding(0, 0, 0, 8),
                    Font = isHeadline ? new Font(Font.FontFamily, Font.Size * 1.25f, FontStyle.Bold)
                        : isWarning ? new Font(Font, FontStyle.Bold) : Font
                };
                _labels.Add(label);
                AddRow(label, new RowStyle(SizeType.AutoSize));
            }

            _details = new TextBox
            {
                Text = details,
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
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
            if (verb != null) buttons.Controls.Add(NewButton(verb, DialogResult.OK), 2, 0);
            var closeButton = NewButton(close, DialogResult.Cancel);
            buttons.Controls.Add(closeButton, 3, 0);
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
            var lines = TextRenderer.MeasureText(details, Font, new Size(width - 5 * line, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height / line;
            var introHeight = _labels.Sum(l => l.GetPreferredSize(new Size(width - 24, 0)).Height + 8);
            ClientSize = new Size(width, introHeight + (Math.Max(3, Math.Min(lines + 1, 22)) + 5) * line);
            MinimumSize = new Size(26 * line, 12 * line);
            _leastUseful = introHeight + 12 * line;
        }

        private void AddRow(Control control, RowStyle style)
        {
            _layout.RowStyles.Add(style);
            _layout.Controls.Add(control, 0, _layout.RowCount = _layout.RowStyles.Count - 1);
        }

        private static Button NewButton(string text, DialogResult result) => new Button
        {
            Text = text,
            DialogResult = result,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(6, 0, 0, 0)
        };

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
}
