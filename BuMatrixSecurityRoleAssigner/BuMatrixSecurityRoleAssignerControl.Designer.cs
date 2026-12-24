using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AddonLook;

namespace BuMatrixSecurityRoleAssigner
{
    partial class BuMatrixSecurityRoleAssignerControl
    {
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        private CheckBox chkIgnoreAgentTeams;
        private ToolStripControlHost tshIgnoreAgentTeams;
        private BarCheckBox chkRemoveAllBus;
        private ToolTip toolTip;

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
        private ToolStripButton tsbInspect;
        private ToolStripButton tsbSelectTargets;
        private ToolStripButton tsbClearTargets;

        // The same strip above the roles.
        private ToolStrip modeStripRoles;
        private ToolStripLabel lblBuModeIndicator;
        private ToolStripButton tsbSelectRoles;
        private ToolStripButton tsbClearRoles;

        private TableLayoutPanel mainTable;

        private TextBox txtTeamFilter;
        private ListView lvTeams;

        private TextBox txtRoleFilter;
        private ListView lvRoles;

        // What is checked, and what can be done with it.
        private LookButton btnAdd;
        private LookButton btnRemove;
        private LookButton btnLastResult;
        private ActionBar bar;

        private ToolStripLabel tslEnvironment;
        private ToolStripLabel tslRoles;

        private void InitializeComponent()
        {
            this.toolStrip = new ToolStrip();
            this.tsbLoad = new ToolStripButton();
            this.chkIgnoreAgentTeams = new CheckBox();
            this.chkRemoveAllBus = new BarCheckBox();
            this.toolTip = new ToolTip();
            this.stopBar = new StopBar();
            this.lblRoleHint = new Label();

            this.modeStrip = new ToolStrip();
            this.tsbTeams = new ToolStripButton();
            this.tsbUsers = new ToolStripButton();
            this.tsbInspect = new ToolStripButton();
            this.tsbSelectTargets = new ToolStripButton();
            this.tsbClearTargets = new ToolStripButton();

            this.modeStripRoles = new ToolStrip();
            this.lblBuModeIndicator = new ToolStripLabel();
            this.tsbSelectRoles = new ToolStripButton();
            this.tsbClearRoles = new ToolStripButton();

            this.mainTable = new TableLayoutPanel();

            this.txtTeamFilter = new TextBox();
            this.lvTeams = new ListView();

            this.txtRoleFilter = new TextBox();
            this.lvRoles = new ListView();

            this.btnAdd = new LookButton { Glyph = Glyph.Plus };
            this.btnRemove = new LookButton { Glyph = Glyph.Minus };
            this.btnLastResult = new LookButton { Text = "Last result", IsQuiet = true, Enabled = false };
            this.bar = new ActionBar();

            this.SuspendLayout();

            this.tslEnvironment = new ToolStripLabel { Alignment = ToolStripItemAlignment.Right };
            this.tslRoles = new ToolStripLabel("Security roles") { Font = Look.Section };

            // ---- ToolStrip ----
            this.tsbLoad.Text = "Load / Refresh";
            this.tsbLoad.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbLoad.ToolTipText = "Load teams, users and security roles (F5).";
            this.tsbLoad.Click += new System.EventHandler(this.tsbLoad_Click);

            // Teams or Users, never both in one change. Hosted in its own strip above the list header (not
            // the main toolbar), so it reads as "which list is this" rather than a general command.
            this.tsbTeams.Text = "Teams";
            this.tsbTeams.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbTeams.Checked = true;
            this.tsbTeams.ToolTipText = "Show teams, to add roles to them or remove roles from them.";
            this.tsbTeams.Click += new System.EventHandler(this.tsbTeams_Click);

            this.tsbUsers.Text = "Users";
            this.tsbUsers.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbUsers.ToolTipText = "Show users, to add roles to them or remove roles from them.";
            this.tsbUsers.Click += new System.EventHandler(this.tsbUsers_Click);

            // Hands the one selected team/user to "Modernized BU Security Role Inspector" over XrmToolBox's
            // message bus (issue #17). Lives on this strip rather than the main toolbar because
            // it acts on the row checked in the list right below it, not on the tool as a whole.
            // On as long as something is loaded, like Add/Remove: the "exactly one row" rule is checked on click
            // rather than by watching lvTeams.SelectedIndexChanged, which fires once per row and
            // would turn every repopulation of a large selection into thousands of handler calls.
            this.tsbInspect.Enabled = false;
            this.tsbInspect.Text = "Inspect";
            this.tsbInspect.DisplayStyle = ToolStripItemDisplayStyle.Text;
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
            this.tsbSelectTargets.Text = "Select all";
            this.tsbSelectTargets.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbSelectTargets.ToolTipText =
                "Check every row currently shown in this list.\r\n" +
                "Rows hidden by the search are left as they are.";
            this.tsbSelectTargets.AccessibleName = "Check all shown teams or users";
            this.tsbSelectTargets.Click += new System.EventHandler(this.tsbSelectTargets_Click);

            this.tsbClearTargets.Text = "Clear";
            this.tsbClearTargets.DisplayStyle = ToolStripItemDisplayStyle.Text;
            // Deliberately not the mirror image of Select All: clearing reaches the rows the
            // filter is hiding too, because dropping rows from a pending batch is the safe
            // direction to be generous in.
            this.tsbClearTargets.ToolTipText =
                "Uncheck every row in this list, including rows hidden by the search.";
            this.tsbClearTargets.AccessibleName = "Uncheck all teams or users";
            this.tsbClearTargets.Click += new System.EventHandler(this.tsbClearTargets_Click);

            this.modeStrip.Items.AddRange(new ToolStripItem[]
            {
                this.tsbTeams, this.tsbUsers,
                AlignRight(this.tsbClearTargets), AlignRight(this.tsbSelectTargets), AlignRight(this.tsbInspect)
            });
            this.modeStrip.Dock = DockStyle.Top;
            this.modeStrip.GripStyle = ToolStripGripStyle.Hidden;

            // Read-only counterpart on the Roles side: shows whether the connected org is running
            // Modernized BUs or Classic BUs (auto-detected via a behavioral probe, see
            // GetModernizedBuStatus - never a manual toggle).
            this.lblBuModeIndicator.ToolTipText =
                "Whether this environment uses modernized (matrix) or classic business units.\r\n" +
                "Read from the environment on Load / Refresh, it can't be changed here.";

            this.tsbSelectRoles.Text = "Select all";
            this.tsbSelectRoles.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbSelectRoles.ToolTipText =
                "Check every row currently shown in this list.\r\n" +
                "Rows hidden by the search are left as they are.";
            this.tsbSelectRoles.AccessibleName = "Check all shown security roles";
            this.tsbSelectRoles.Click += new System.EventHandler(this.tsbSelectRoles_Click);

            this.tsbClearRoles.Text = "Clear";
            this.tsbClearRoles.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbClearRoles.ToolTipText =
                "Uncheck every row in this list, including rows hidden by the search.";
            this.tsbClearRoles.AccessibleName = "Uncheck all security roles";
            this.tsbClearRoles.Click += new System.EventHandler(this.tsbClearRoles_Click);

            this.modeStripRoles.Items.AddRange(new ToolStripItem[]
            {
                this.tslRoles, AlignRight(this.tsbClearRoles), AlignRight(this.tsbSelectRoles)
            });
            this.modeStripRoles.Dock = DockStyle.Top;
            this.modeStripRoles.GripStyle = ToolStripGripStyle.Hidden;

            // Remove-only opt-in, shown as a real checkbox (not a toggle button). Off (default):
            // remove only the exact role row(s) selected, i.e. just that business-unit copy. On:
            // for each selected role, remove EVERY business-unit copy of that role currently
            // assigned to the checked teams or users.
            this.chkRemoveAllBus.Text = "Also remove copies from other business units";
            this.toolTip.SetToolTip(this.chkRemoveAllBus,
                "Only matters for removing.\r\n" +
                "Off (default): only the checked rows are removed, each for its own business unit.\r\n" +
                "On: every copy of a checked role is removed, whatever its business unit. " +
                "The question before the change lists the copies you did not check.");

            // Power Virtual Agent infrastructure teams have descriptions containing this phrase
            // and are not useful role-assignment targets for most users. The setting is a query
            // option, so a change takes effect on the next Load / Refresh.
            this.chkIgnoreAgentTeams.Text = "Ignore agent teams";
            this.chkIgnoreAgentTeams.AutoSize = true;
            this.chkIgnoreAgentTeams.Checked = true;
            this.chkIgnoreAgentTeams.Padding = new Padding(4, 0, 4, 0);

            this.tshIgnoreAgentTeams = new ToolStripControlHost(this.chkIgnoreAgentTeams)
            {
                ToolTipText =
                    "When checked (default), Load / Refresh excludes teams whose description contains " +
                    "\"power virtual agents\". Uncheck it to include those teams."
            };

            this.toolStrip.Items.AddRange(new ToolStripItem[]
            {
                this.tsbLoad, this.tshIgnoreAgentTeams, this.lblBuModeIndicator,
                this.tslEnvironment
            });
            this.toolStrip.Location = new System.Drawing.Point(0, 0);
            this.toolStrip.GripStyle = ToolStripGripStyle.Hidden;

            // ---- Roles | Teams or users ----
            this.mainTable.Dock = DockStyle.Fill;
            this.mainTable.ColumnCount = 2;
            this.mainTable.RowCount = 1;
            this.mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            this.mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            this.mainTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Left: Roles

            this.txtRoleFilter.Dock = DockStyle.Fill;
            this.txtRoleFilter.BorderStyle = BorderStyle.None;
            this.txtRoleFilter.AccessibleName = "Search security roles";
            this.txtRoleFilter.TextChanged += new System.EventHandler(this.txtRoleFilter_TextChanged);
            SetCueBanner(this.txtRoleFilter, "Search...");
            var roleFilterBox = new SearchBox(this.txtRoleFilter);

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
            // Added last, so it docks above the rest.
            rolesPanel.Controls.Add(this.modeStripRoles);
            SetTabOrder(this.modeStripRoles, roleFilterBox, this.lvRoles);
            this.mainTable.Controls.Add(rolesPanel, 0, 0);

            // ---- Action bar ----
            this.btnAdd.Text = "&Add roles to teams";
            this.btnAdd.Enabled = false;
            this.btnAdd.Click += new System.EventHandler(this.btnAdd_Click);

            this.btnRemove.Text = "&Remove roles from teams";
            this.btnRemove.Enabled = false;
            this.btnRemove.Click += new System.EventHandler(this.btnRemove_Click);

            this.toolTip.SetToolTip(this.btnLastResult, "Show the result of the last change again.");
            this.btnLastResult.Click += new System.EventHandler(this.btnLastResult_Click);
            this.bar.SetActions(this.btnLastResult, this.chkRemoveAllBus, this.btnRemove, this.btnAdd);

            // Right: Teams

            this.txtTeamFilter.Dock = DockStyle.Fill;
            this.txtTeamFilter.BorderStyle = BorderStyle.None;
            this.txtTeamFilter.AccessibleName = "Search teams";
            this.txtTeamFilter.TextChanged += new System.EventHandler(this.txtTeamFilter_TextChanged);
            SetCueBanner(this.txtTeamFilter, "Search...");
            var teamFilterBox = new SearchBox(this.txtTeamFilter);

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
            teamsPanel.Controls.Add(this.modeStrip);
            SetTabOrder(this.modeStrip, teamFilterBox, this.lvTeams);
            this.mainTable.Controls.Add(teamsPanel, 1, 0);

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
            this.Controls.Add(this.bar);
            this.Controls.Add(this.toolStrip);
            SetTabOrder(this.toolStrip, this.stopBar, this.mainTable, this.bar);
            SetTabOrder(this.btnLastResult, this.chkRemoveAllBus, this.btnRemove, this.btnAdd);
            Look.Primary(this.tsbLoad);
            Look.Style(this.toolStrip, isToolbar: true);
            Look.Style(this.modeStrip);
            Look.Style(this.modeStripRoles);
            Look.Tab(this.tsbTeams, "Teams", "");
            Look.Tab(this.tsbUsers, "Users", "");
            this.lblRoleHint.Font = Look.Body;
            this.lblRoleHint.Padding = new Padding(9, 6, 9, 5);
            if (Look.IsOn)
            {
                this.BackColor = Look.Ground;
                this.lblRoleHint.ForeColor = Look.InkMuted;
            }
            // The line between the two lists.
            this.mainTable.Margin = Padding.Empty;
            rolesPanel.Margin = Padding.Empty;
            teamsPanel.Margin = new Padding(1, 0, 0, 0);
            if (Look.IsOn) this.mainTable.Paint += (s, e) => Look.Fill(e.Graphics, Look.Line, new Rectangle(teamsPanel.Left - 1, 0, 1, this.mainTable.Height));
            this.Name = "BuMatrixSecurityRoleAssignerControl";
            this.Size = new System.Drawing.Size(820, 560);

            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private static ToolStripItem AlignRight(ToolStripItem item)
        {
            item.Alignment = ToolStripItemAlignment.Right;
            return item;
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
    }
}
