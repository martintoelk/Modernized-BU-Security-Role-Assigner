using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BuMatrixSecurityRoleAssigner
{
    partial class BuMatrixSecurityRoleAssignerControl
    {
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        private ToolStripSeparator tssBeforeTeamFilters;
        private CheckBox chkIgnoreAgentTeams;
        private ToolStripControlHost tshIgnoreAgentTeams;
        private ToolStripSeparator tssBeforeRemoveAllBus;
        private CheckBox chkRemoveAllBus;
        private ToolStripControlHost tshRemoveAllBus;
        private ToolStripSeparator tssBeforeLastResult;
        private ToolStripButton tsbLastResult;

        // Shown while something runs that can be stopped.
        private StopBar stopBar;

        // Only shown with modernized business units, where the same role name stands in several rows.
        private Label lblRoleHint;

        // Hosted above the Teams/Users list (not the main toolbar) so everything on it reads as
        // being about that list - which records it holds, and what to do with the row you picked -
        // rather than as a general command.
        private ToolStrip modeStrip;
        private ToolStripButton tsbTeams;
        private ToolStripButton tsbUsers;
        private ToolStripSeparator tssInspect;
        private ToolStripButton tsbInspect;
        private ToolStripSeparator tssClearTargets;
        private ToolStripButton tsbSelectTargets;
        private ToolStripButton tsbClearTargets;

        // Mirrors modeStrip above the Roles list, so both grid headers sit at the same height
        // instead of the roles side floating higher once the mode strip appears on the other
        // side. Read-only (no toggle - the BU mode is auto-detected, not user-chosen).
        private ToolStrip modeStripRoles;
        private ToolStripLabel lblBuModeIndicator;
        private ToolStripSeparator tssClearRoles;
        private ToolStripButton tsbSelectRoles;
        private ToolStripButton tsbClearRoles;

        private TableLayoutPanel mainTable;

        private Label lblTeams;
        private TextBox txtTeamFilter;
        private ListView lvTeams;

        private Label lblRoles;
        private TextBox txtRoleFilter;
        private ListView lvRoles;

        // Middle column between the two grids.
        private TableLayoutPanel buttonPanel;
        private Button btnAdd;
        private Button btnRemove;
        private Label lblHidden;

        private StatusStrip statusStrip;
        private ToolStripStatusLabel lblStatus;
        private ToolStripStatusLabel lblEnvironment;

        private void InitializeComponent()
        {
            this.toolStrip = new ToolStrip();
            this.tsbLoad = new ToolStripButton();
            this.tssBeforeTeamFilters = new ToolStripSeparator();
            this.chkIgnoreAgentTeams = new CheckBox();
            this.tssBeforeRemoveAllBus = new ToolStripSeparator();
            this.chkRemoveAllBus = new CheckBox();
            this.tssBeforeLastResult = new ToolStripSeparator();
            this.tsbLastResult = new ToolStripButton();
            this.stopBar = new StopBar();
            this.lblRoleHint = new Label();

            this.modeStrip = new ToolStrip();
            this.tsbTeams = new ToolStripButton();
            this.tsbUsers = new ToolStripButton();
            this.tssInspect = new ToolStripSeparator();
            this.tsbInspect = new ToolStripButton();
            this.tssClearTargets = new ToolStripSeparator();
            this.tsbSelectTargets = new ToolStripButton();
            this.tsbClearTargets = new ToolStripButton();

            this.modeStripRoles = new ToolStrip();
            this.lblBuModeIndicator = new ToolStripLabel();
            this.tssClearRoles = new ToolStripSeparator();
            this.tsbSelectRoles = new ToolStripButton();
            this.tsbClearRoles = new ToolStripButton();

            this.mainTable = new TableLayoutPanel();

            this.lblTeams = new Label();
            this.txtTeamFilter = new TextBox();
            this.lvTeams = new ListView();

            this.lblRoles = new Label();
            this.txtRoleFilter = new TextBox();
            this.lvRoles = new ListView();

            this.buttonPanel = new TableLayoutPanel();
            this.btnAdd = new Button();
            this.btnRemove = new Button();
            this.lblHidden = new Label();

            this.statusStrip = new StatusStrip();
            this.lblStatus = new ToolStripStatusLabel();
            this.lblEnvironment = new ToolStripStatusLabel();

            this.SuspendLayout();

            // ---- ToolStrip ----
            this.tsbLoad.Text = "Load / Refresh";
            this.tsbLoad.Image = CreateRefreshIcon();
            this.tsbLoad.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbLoad.ToolTipText = "Load teams, users and security roles (F5).";
            this.tsbLoad.Click += new System.EventHandler(this.tsbLoad_Click);

            // Teams or Users, never both in one change. Hosted in its own strip above the list header (not
            // the main toolbar), so it reads as "which list is this" rather than a general command.
            this.tsbTeams.Text = "Teams";
            this.tsbTeams.Image = CreateTeamsIcon();
            this.tsbTeams.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbTeams.Checked = true;
            this.tsbTeams.ToolTipText = "Show teams, to add roles to them or remove roles from them.";
            this.tsbTeams.Click += new System.EventHandler(this.tsbTeams_Click);

            this.tsbUsers.Text = "Users";
            this.tsbUsers.Image = CreateUserIcon();
            this.tsbUsers.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbUsers.ToolTipText = "Show users, to add roles to them or remove roles from them.";
            this.tsbUsers.Click += new System.EventHandler(this.tsbUsers_Click);

            // Hands the one selected team/user to "Modernized BU Security Role Inspector" over XrmToolBox's
            // message bus (issue #17). Lives on this strip rather than the main toolbar because
            // it acts on the row checked in the list right below it, not on the tool as a whole.
            // Always enabled, like Add/Remove: the "exactly one row" rule is checked on click
            // rather than by watching lvTeams.SelectedIndexChanged, which fires once per row and
            // would turn every repopulation of a large selection into thousands of handler calls.
            this.tsbInspect.Enabled = false;
            this.tsbInspect.Text = "Inspect in Role Inspector";
            this.tsbInspect.Image = CreateInspectIcon();
            this.tsbInspect.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbInspect.ToolTipText =
                "Open the checked team or user in the \"Modernized BU Security Role Inspector\" tool, which shows " +
                "every role it holds - directly and, for a user, via team membership.\r\n" +
                "Check exactly one row first. XrmToolBox opens the tool if it isn't already open, " +
                "and reports it if the tool isn't installed.";
            this.tsbInspect.Click += new System.EventHandler(this.tsbInspect_Click);

            // Checkboxes (below) are the only thing that decides which rows Add/Remove/Inspect
            // act on - the row highlight doesn't (issue #25). A single click anywhere on a row
            // toggles its checkbox; this button clears every checkbox in one go, since there is
            // otherwise no way to empty a multi-selection without re-clicking each row.
            this.tsbSelectTargets.Text = "Select All";
            this.tsbSelectTargets.Image = CreateSelectAllIcon();
            this.tsbSelectTargets.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbSelectTargets.ToolTipText =
                "Check every row currently shown in this list.\r\n" +
                "Rows hidden by the search are left as they are.";
            this.tsbSelectTargets.AccessibleName = "Check all shown teams or users";
            this.tsbSelectTargets.Click += new System.EventHandler(this.tsbSelectTargets_Click);

            this.tsbClearTargets.Text = "Deselect All";
            this.tsbClearTargets.Image = CreateClearIcon();
            this.tsbClearTargets.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            // Deliberately not the mirror image of Select All: clearing reaches the rows the
            // filter is hiding too, because dropping rows from a pending batch is the safe
            // direction to be generous in.
            this.tsbClearTargets.ToolTipText =
                "Uncheck every row in this list, including rows hidden by the search.";
            this.tsbClearTargets.AccessibleName = "Uncheck all teams or users";
            this.tsbClearTargets.Click += new System.EventHandler(this.tsbClearTargets_Click);

            this.modeStrip.Items.AddRange(new ToolStripItem[]
            {
                // The last ones move into the overflow menu first if there is little room.
                this.tsbTeams, this.tsbUsers, this.tssClearTargets,
                this.tsbSelectTargets, this.tsbClearTargets, this.tssInspect, this.tsbInspect
            });
            this.modeStrip.Dock = DockStyle.Top;
            this.modeStrip.GripStyle = ToolStripGripStyle.Hidden;

            // Read-only counterpart on the Roles side: shows whether the connected org is running
            // Modernized BUs or Classic BUs (auto-detected via a behavioral probe, see
            // GetModernizedBuStatus - never a manual toggle). Its only job here is to occupy the
            // same strip height as modeStrip so lblRoles and lblTeams line up.
            this.lblBuModeIndicator.ToolTipText =
                "Whether this environment uses modernized (matrix) or classic business units.\r\n" +
                "Read from the environment on Load / Refresh, it can't be changed here.";

            this.tsbSelectRoles.Text = "Select All";
            this.tsbSelectRoles.Image = CreateSelectAllIcon();
            this.tsbSelectRoles.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbSelectRoles.ToolTipText =
                "Check every row currently shown in this list.\r\n" +
                "Rows hidden by the search are left as they are.";
            this.tsbSelectRoles.AccessibleName = "Check all shown security roles";
            this.tsbSelectRoles.Click += new System.EventHandler(this.tsbSelectRoles_Click);

            this.tsbClearRoles.Text = "Deselect All";
            this.tsbClearRoles.Image = CreateClearIcon();
            this.tsbClearRoles.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            this.tsbClearRoles.ToolTipText =
                "Uncheck every row in this list, including rows hidden by the search.";
            this.tsbClearRoles.AccessibleName = "Uncheck all security roles";
            this.tsbClearRoles.Click += new System.EventHandler(this.tsbClearRoles_Click);

            this.modeStripRoles.Items.AddRange(new ToolStripItem[]
            {
                this.lblBuModeIndicator, this.tssClearRoles, this.tsbSelectRoles, this.tsbClearRoles
            });
            this.modeStripRoles.Dock = DockStyle.Top;
            this.modeStripRoles.GripStyle = ToolStripGripStyle.Hidden;

            // Remove-only opt-in, shown as a real checkbox (not a toggle button). Off (default):
            // remove only the exact role row(s) selected, i.e. just that business-unit copy. On:
            // for each selected role, remove EVERY business-unit copy of that role currently
            // assigned to the selected team(s)/user(s).
            this.chkRemoveAllBus.Text = "Also remove copies from other business units";
            this.chkRemoveAllBus.AutoSize = true;
            this.chkRemoveAllBus.Padding = new Padding(4, 0, 4, 0);

            this.tshRemoveAllBus = new ToolStripControlHost(this.chkRemoveAllBus)
            {
                ToolTipText =
                    "Only matters for removing.\r\n" +
                    "Off (default): only the checked rows are removed, each for its own business unit.\r\n" +
                    "On: every copy of a checked role is removed, whatever its business unit. " +
                    "The question before the change lists the copies you did not check."
            };

            // Power Virtual Agent infrastructure teams have descriptions containing this phrase
            // and are not useful role-assignment targets for most users. The setting is a query
            // option, so a change takes effect on the next Load / Refresh.
            this.chkIgnoreAgentTeams.Text = "Ignore Agent Teams";
            this.chkIgnoreAgentTeams.AutoSize = true;
            this.chkIgnoreAgentTeams.Checked = true;
            this.chkIgnoreAgentTeams.Padding = new Padding(4, 0, 4, 0);

            this.tshIgnoreAgentTeams = new ToolStripControlHost(this.chkIgnoreAgentTeams)
            {
                ToolTipText =
                    "When checked (default), Load / Refresh excludes teams whose description contains " +
                    "\"power virtual agents\". Uncheck it to include those teams."
            };

            this.tsbLastResult.Text = "Last result";
            this.tsbLastResult.Enabled = false;
            this.tsbLastResult.ToolTipText = "Show the result of the last change again.";
            this.tsbLastResult.Click += new System.EventHandler(this.tsbLastResult_Click);

            this.toolStrip.Items.AddRange(new ToolStripItem[]
            {
                this.tsbLoad, this.tssBeforeTeamFilters, this.tshIgnoreAgentTeams,
                this.tssBeforeRemoveAllBus, this.tshRemoveAllBus, this.tssBeforeLastResult, this.tsbLastResult
            });
            this.toolStrip.Location = new System.Drawing.Point(0, 0);
            this.toolStrip.GripStyle = ToolStripGripStyle.Hidden;

            // ---- Main 3-column layout: Roles | Add/Remove buttons | Teams ----
            this.mainTable.Dock = DockStyle.Fill;
            this.mainTable.ColumnCount = 3;
            this.mainTable.RowCount = 1;
            this.mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            this.mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180f));
            this.mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            this.mainTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Left: Roles
            this.lblRoles.Text = "Security roles (check one or more)";
            this.lblRoles.Dock = DockStyle.Top;
            this.lblRoles.Height = 20;
            this.lblRoles.Padding = new Padding(2, 3, 0, 0);

            this.txtRoleFilter.Dock = DockStyle.Fill;
            this.txtRoleFilter.BorderStyle = BorderStyle.None;
            this.txtRoleFilter.AccessibleName = "Search security roles";
            this.txtRoleFilter.TextChanged += new System.EventHandler(this.txtRoleFilter_TextChanged);
            var roleFilterBox = CreateSearchBox(this.txtRoleFilter);

            this.lvRoles.Dock = DockStyle.Fill;
            this.lvRoles.AccessibleName = "Security roles";
            this.lvRoles.View = View.Details;
            this.lvRoles.FullRowSelect = true;
            this.lvRoles.MultiSelect = true;
            this.lvRoles.HideSelection = false;
            // Checkboxes, not row highlight, are what Add/Remove/Inspect act on (issue #25) - the
            // highlight never changes the batch, so a click elsewhere can no longer silently wipe
            // out a multi-selection.
            this.lvRoles.CheckBoxes = true;
            this.lvRoles.Columns.Add("Security Role", 240);
            this.lvRoles.Columns.Add("Business Unit", 200);
            // Click-to-sort (issue #23). Sorting is done on repopulation rather than via
            // ListView.ListViewItemSorter, so it survives the filter box rebuilding the list.
            this.lvRoles.ColumnClick += new ColumnClickEventHandler(this.lvRoles_ColumnClick);
            // Rows, checks and the click-to-toggle behaviour are VirtualGrid's from here on (the
            // control itself is switched into VirtualMode there): on a large tenant a ListView
            // that owns its rows costs seconds per filter keystroke.

            var rolesPanel = new Panel { Dock = DockStyle.Fill, TabIndex = 0 };
            // NOTE: add order = docked controls draw top-most last, so add Fill first, then the Top items.
            rolesPanel.Controls.Add(this.lvRoles);
            rolesPanel.Controls.Add(roleFilterBox);
            rolesPanel.Controls.Add(this.lblRoles);
            // Added last so it docks above lblRoles, mirroring modeStrip above lblTeams.
            rolesPanel.Controls.Add(this.modeStripRoles);
            SetTabOrder(this.modeStripRoles, roleFilterBox, this.lvRoles);
            this.mainTable.Controls.Add(rolesPanel, 0, 0);

            // Middle: Add / Remove buttons, vertically centered between the two grids.
            this.btnAdd.Text = "&Add roles to team(s)";
            this.btnAdd.Enabled = false;
            this.btnAdd.Image = CreateBadgeIcon(plus: true, Color.FromArgb(0, 140, 0));
            this.btnAdd.ImageAlign = ContentAlignment.MiddleLeft;
            this.btnAdd.TextAlign = ContentAlignment.MiddleCenter;
            this.btnAdd.TextImageRelation = TextImageRelation.ImageBeforeText;
            this.btnAdd.AutoSize = false;
            this.btnAdd.Size = new System.Drawing.Size(170, 34);
            this.btnAdd.Anchor = AnchorStyles.None;
            this.btnAdd.Click += new System.EventHandler(this.btnAdd_Click);

            this.btnRemove.Text = "&Remove roles from team(s)";
            this.btnRemove.Enabled = false;
            this.btnRemove.Image = CreateBadgeIcon(plus: false, Color.FromArgb(180, 0, 0));
            this.btnRemove.ImageAlign = ContentAlignment.MiddleLeft;
            this.btnRemove.TextAlign = ContentAlignment.MiddleCenter;
            this.btnRemove.TextImageRelation = TextImageRelation.ImageBeforeText;
            this.btnRemove.AutoSize = false;
            this.btnRemove.Size = new System.Drawing.Size(170, 34);
            this.btnRemove.Anchor = AnchorStyles.None;
            this.btnRemove.Click += new System.EventHandler(this.btnRemove_Click);

            // Two spacer rows (equal Percent weight) above/below the buttons keep them centered
            // vertically regardless of the panel's height.
            this.buttonPanel.TabIndex = 1;
            this.buttonPanel.Dock = DockStyle.Fill;
            this.buttonPanel.ColumnCount = 1;
            this.buttonPanel.RowCount = 5;
            this.buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            this.buttonPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            this.buttonPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            this.buttonPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            this.buttonPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            this.buttonPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            this.buttonPanel.Controls.Add(this.btnAdd, 0, 1);
            this.buttonPanel.Controls.Add(this.btnRemove, 0, 2);
            this.lblHidden.AutoSize = true;
            this.lblHidden.MaximumSize = new System.Drawing.Size(170, 0);
            this.lblHidden.Margin = new Padding(5, 6, 5, 0);
            this.buttonPanel.Controls.Add(this.lblHidden, 0, 3);
            this.mainTable.Controls.Add(this.buttonPanel, 1, 0);

            // Right: Teams
            this.lblTeams.Text = "Teams (check one or more)";
            this.lblTeams.Dock = DockStyle.Top;
            this.lblTeams.Height = 20;
            this.lblTeams.Padding = new Padding(2, 3, 0, 0);

            this.txtTeamFilter.Dock = DockStyle.Fill;
            this.txtTeamFilter.BorderStyle = BorderStyle.None;
            this.txtTeamFilter.AccessibleName = "Search teams";
            this.txtTeamFilter.TextChanged += new System.EventHandler(this.txtTeamFilter_TextChanged);
            var teamFilterBox = CreateSearchBox(this.txtTeamFilter);

            this.lvTeams.Dock = DockStyle.Fill;
            this.lvTeams.AccessibleName = "Teams";
            this.lvTeams.View = View.Details;
            this.lvTeams.FullRowSelect = true;
            this.lvTeams.MultiSelect = true;
            this.lvTeams.HideSelection = false;
            this.lvTeams.CheckBoxes = true;
            this.lvTeams.Columns.Add("Team", 220);
            this.lvTeams.Columns.Add("Business Unit", 180);
            this.lvTeams.Columns.Add("Type", 130);
            this.lvTeams.ColumnClick += new ColumnClickEventHandler(this.lvTeams_ColumnClick);
            // Rows, checks and click-to-toggle: see the same note on lvRoles above - VirtualGrid
            // owns them, and switches this control into VirtualMode.

            var teamsPanel = new Panel { Dock = DockStyle.Fill, TabIndex = 2 };
            teamsPanel.Controls.Add(this.lvTeams);
            teamsPanel.Controls.Add(teamFilterBox);
            teamsPanel.Controls.Add(this.lblTeams);
            // Added last so it docks above lblTeams (later Top-docked additions render outward).
            teamsPanel.Controls.Add(this.modeStrip);
            SetTabOrder(this.modeStrip, teamFilterBox, this.lvTeams);
            this.mainTable.Controls.Add(teamsPanel, 2, 0);

            // ---- StatusStrip ----
            this.lblStatus.Spring = true;
            this.lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            this.lblEnvironment.BorderSides = ToolStripStatusLabelBorderSides.Left;
            this.statusStrip.ShowItemToolTips = true;
            this.statusStrip.Items.AddRange(new ToolStripItem[] { this.lblStatus, this.lblEnvironment });

            this.lblRoleHint.Text =
                "The same role is listed once per business unit. The business unit decides whose data it opens.";
            this.lblRoleHint.Dock = DockStyle.Top;
            this.lblRoleHint.AutoSize = true;
            this.lblRoleHint.Padding = new Padding(4, 4, 4, 4);
            this.lblRoleHint.Visible = false;

            // ---- Control ----
            this.Controls.Add(this.mainTable);
            this.Controls.Add(this.lblRoleHint);
            this.Controls.Add(this.stopBar);
            this.Controls.Add(this.statusStrip);
            this.Controls.Add(this.toolStrip);
            SetTabOrder(this.toolStrip, this.stopBar, this.mainTable, this.statusStrip);
            this.Name = "BuMatrixSecurityRoleAssignerControl";
            this.Size = new System.Drawing.Size(820, 560);

            this.ResumeLayout(false);
            this.PerformLayout();
        }

        // Docked controls are added from the inside out, which would also be the order of the Tab key.
        // Tool strips are left out of it unless told otherwise.
        private static void SetTabOrder(params Control[] controls)
        {
            for (var i = 0; i < controls.Length; i++)
            {
                controls[i].TabIndex = i;
                if (controls[i] is ToolStrip strip && !(strip is StatusStrip)) strip.TabStop = true;
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private const int EM_SETCUEBANNER = 0x1501;

        // Native "cue banner" placeholder text - shown only while the box is empty and unfocused,
        // and never interferes with the actual Text value used by the filter logic. Deferred to
        // HandleCreated (rather than sent immediately) so it doesn't force premature Win32 handle
        // creation on a still-unparented control, and so it's reapplied if the handle is ever
        // recreated (e.g. by host theming).
        private static void SetCueBanner(TextBox textBox, string text) =>
            textBox.HandleCreated += (s, e) => SendMessage(textBox.Handle, EM_SETCUEBANNER, IntPtr.Zero, text);

        // Wraps a filter TextBox with a magnifying-glass icon and a bordered frame so it reads as
        // a search box rather than a plain, purpose-unclear textbox. The caller must already have
        // set the TextBox's Dock to Fill and BorderStyle to None.
        private static Panel CreateSearchBox(TextBox textBox)
        {
            var icon = new PictureBox
            {
                Image = CreateSearchIcon(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Dock = DockStyle.Left,
                Cursor = Cursors.IBeam,
                BackColor = SystemColors.Window,
            };
            // Clicking the icon should focus the box, same as clicking the box itself.
            icon.Click += (s, e) => textBox.Focus();

            var container = new Panel
            {
                Dock = DockStyle.Top,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = SystemColors.Window,
            };
            // Add order = docked controls draw top-most last, so add Fill first, then Left.
            container.Controls.Add(textBox);
            container.Controls.Add(icon);

            // TextBox.Font is ambient (falls back to Control.DefaultFont until the control is
            // actually parented into a tree with a real Font, e.g. once the XTB host themes the
            // plugin), so size off FontChanged rather than computing PreferredHeight once here -
            // that would freeze in the wrong height if the host's font differs from the default.
            void SyncToFont(object s, EventArgs e)
            {
                container.Height = textBox.PreferredHeight + 2;
                icon.Width = container.Height;
            }
            textBox.FontChanged += SyncToFont;
            SyncToFont(null, EventArgs.Empty);

            SetCueBanner(textBox, "Search...");

            return container;
        }

        // Small circular +/- badge icon rendered at runtime, avoiding a shipped image resource.
        private static Image CreateBadgeIcon(bool plus, Color color)
        {
            var bmp = new Bitmap(20, 20);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 1, 1, 18, 18);

                using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 5.5f, 10f, 14.5f, 10f);
                    if (plus)
                        g.DrawLine(pen, 10f, 5.5f, 10f, 14.5f);
                }
            }
            return bmp;
        }

        // Monochrome magnifying glass for the search-box icon; deliberately uncolored so it reads
        // as an inline glyph inside a white textbox rather than a toolbar badge.
        internal static Image CreateSearchIcon()
        {
            var bmp = new Bitmap(14, 14);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var pen = new Pen(Color.FromArgb(120, 120, 120), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(pen, 1f, 1f, 7.5f, 7.5f);
                    g.DrawLine(pen, 8.0f, 8.0f, 12.5f, 12.5f);
                }
            }
            return bmp;
        }

        // Magnifying glass on a toolbar badge, for the hand-off to the Role Inspector. Same
        // circle-plus-white-glyph shape as the other toolbar icons; the glyph deliberately
        // echoes the filter boxes' search icon, since both mean "look at this".
        internal static Image CreateInspectIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(105, 80, 180)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                using (var pen = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(pen, 3f, 3f, 6.5f, 6.5f);
                    g.DrawLine(pen, 9.0f, 9.0f, 12.5f, 12.5f);
                }
            }
            return bmp;
        }

        // Circular check glyph for the Select All buttons - the counterpart to the "X" below.
        internal static Image CreateSelectAllIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(40, 140, 70)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                using (var pen = new Pen(Color.White, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 4.0f, 8.3f, 6.9f, 11.2f);
                    g.DrawLine(pen, 6.9f, 11.2f, 12.0f, 5.2f);
                }
            }
            return bmp;
        }

        // Circular "X" glyph for the Deselect All buttons, matching the other toolbar badges.
        internal static Image CreateClearIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(120, 120, 120)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                using (var pen = new Pen(Color.White, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 4.5f, 4.5f, 11.5f, 11.5f);
                    g.DrawLine(pen, 11.5f, 4.5f, 4.5f, 11.5f);
                }
            }
            return bmp;
        }

        // Toolbar-sized (16x16) circular arrow, matching the Add/Remove badge style.
        internal static Image CreateRefreshIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(0, 110, 190)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                var rect = new RectangleF(3.5f, 3.5f, 9, 9);
                using (var pen = new Pen(Color.White, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, rect, -40, 260);

                // Arrowhead at the trailing end of the arc (-40 + 260 = 220 degrees).
                const double endAngle = 220 * Math.PI / 180;
                var cx = rect.X + rect.Width / 2;
                var cy = rect.Y + rect.Height / 2;
                var tipX = cx + rect.Width / 2 * Math.Cos(endAngle);
                var tipY = cy + rect.Height / 2 * Math.Sin(endAngle);
                var tip = new PointF((float)tipX, (float)tipY);
                var p1 = new PointF((float)(tipX - 2.6), (float)(tipY - 0.5));
                var p2 = new PointF((float)(tipX + 1.0), (float)(tipY - 2.3));
                using (var whiteBrush = new SolidBrush(Color.White))
                    g.FillPolygon(whiteBrush, new[] { p1, p2, tip });
            }
            return bmp;
        }

        // Two-person "group" glyph for Teams mode.
        internal static Image CreateTeamsIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(0, 150, 130)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                using (var white = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, 3.5f, 3.5f, 4, 4);
                    g.FillEllipse(white, 8.5f, 3.5f, 4, 4);
                    g.FillPie(white, 2.0f, 7.5f, 7, 7, 180, 180);
                    g.FillPie(white, 7.0f, 7.5f, 7, 7, 180, 180);
                }
            }
            return bmp;
        }

        // Single-person glyph for Users mode.
        internal static Image CreateUserIcon()
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var brush = new SolidBrush(Color.FromArgb(120, 80, 170)))
                    g.FillEllipse(brush, 0, 0, 16, 16);

                using (var white = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, 5.5f, 3.0f, 5, 5);
                    g.FillPie(white, 3.0f, 8.0f, 10, 9, 180, 180);
                }
            }
            return bmp;
        }
    }
}
