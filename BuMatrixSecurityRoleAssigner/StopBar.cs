using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace BuMatrixSecurityRoleAssigner
{
    /// <summary>
    /// The one thing that stays usable while the rest of the plugin is locked: a button to stop, and a
    /// hint if no answer comes. It covers the toolbar, which is locked then, so that nothing jumps when it
    /// appears. The work asks <see cref="StopRequested"/> before each step. Closing the tool stops it too.
    /// </summary>
    internal sealed class StopBar : TableLayoutPanel
    {
        private const int SlowAfterSeconds = 30;

        private readonly Button _button;
        private readonly Label _label;
        private readonly Timer _timer = new Timer { Interval = 1000 };
        private volatile bool _stop;
        private long _lastStep;
        private bool _isChange;

        public StopBar()
        {
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            Visible = false;
            Padding = new Padding(2, 1, 2, 1);
            ColumnCount = 2;
            RowCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _button = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
            _button.Click += (s, e) =>
            {
                RequestStop();
                ShowState();
            };
            _label = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            Controls.Add(_button, 0, 0);
            Controls.Add(_label, 1, 0);
            _timer.Tick += (s, e) => ShowState();
        }

        /// <param name="buttonText">Null if there is nothing left to stop.</param>
        /// <param name="isChange">Whether something is written, so that a missing answer matters.</param>
        public void Start(string buttonText, bool isChange)
        {
            _stop = false;
            _isChange = isChange;
            Interlocked.Exchange(ref _lastStep, DateTime.UtcNow.Ticks);
            _button.Text = buttonText;
            _button.Visible = buttonText != null;
            ShowState();
            Bounds = new Rectangle(0, 0, Parent.ClientSize.Width, Math.Max(2 * Font.Height, _button.PreferredSize.Height) + Padding.Vertical);
            BringToFront();
            Visible = true;
            _button.Focus();
            _timer.Start();
        }

        /// <summary>From any thread. The label follows with the next tick.</summary>
        public void RequestStop() => _stop = true;

        public void Finish()
        {
            _timer.Stop();
            Visible = false;
        }

        /// <summary>Called by the background work before each step, which also shows that it is moving.</summary>
        public bool StopRequested()
        {
            Interlocked.Exchange(ref _lastStep, DateTime.UtcNow.Ticks);
            return _stop;
        }

        private void ShowState()
        {
            _button.Enabled = !_stop;
            var isSlow = DateTime.UtcNow.Ticks - Interlocked.Read(ref _lastStep) > TimeSpan.TicksPerSecond * SlowAfterSeconds;
            _label.Text =
                _isChange && isSlow
                    ? "Still no answer to a change that was already sent. Closing this tool sends nothing more. Check in the environment then what was saved."
                : _stop ? "Stopping. A change that was already sent is still being finished."
                : isSlow ? "Still waiting for an answer."
                : string.Empty;
            if (_stop && !_isChange) _label.Text = "Stopping.";
        }

        protected override void Dispose(bool disposing)
        {
            _stop = true;
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
