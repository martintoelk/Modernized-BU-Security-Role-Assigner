using System.Drawing;
using System.Windows.Forms;
using AddonLook;

namespace BuMatrixSecurityRoleAssigner
{
    partial class BuMatrixSecurityRoleAssignerControl
    {
        private ProductionBand band;
        private ToolStrip toolStrip;
        private ToolStripButton tsbLoad;
        private CheckBox chkIgnoreAgentTeams;
        private ToolStripControlHost tshIgnoreAgentTeams;
        private ToolStripLabel lblBuModeIndicator;
        private ToolStripLabel tslEnvironment;

        // Shown while something runs that can be stopped.
        private StopBar stopBar;

        // Everything below the toolbar.
        private MirrorView view;
        private LookButton btnInspect;
        private LookButton btnLoad;
        private LookButton btnShowResult;
        private MessageLine lineResult;

        private void InitializeComponent()
        {
            this.band = new ProductionBand();
            this.toolStrip = new ToolStrip();
            this.tsbLoad = new ToolStripButton();
            this.chkIgnoreAgentTeams = new CheckBox();
            this.lblBuModeIndicator = new ToolStripLabel();
            this.tslEnvironment = new ToolStripLabel { Alignment = ToolStripItemAlignment.Right };
            this.stopBar = new StopBar(this.toolStrip);
            this.view = new MirrorView(this._model);
            this.btnInspect = new LookButton { Text = "&Inspect" };
            this.btnLoad = new LookButton { Text = "&Load / Refresh", IsPrimary = true };
            this.btnShowResult = new LookButton { Text = "&Show result" };
            this.lineResult = new MessageLine(this.btnShowResult);

            this.SuspendLayout();

            // ---- Toolbar ----
            this.tsbLoad.Text = "Load / Refresh";
            this.tsbLoad.DisplayStyle = ToolStripItemDisplayStyle.Text;
            this.tsbLoad.ToolTipText = "Load teams, users, security roles and who has them (F5). Changes that are not saved yet stay.";
            this.tsbLoad.Click += new System.EventHandler(this.tsbLoad_Click);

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
                    "Hides the teams that Copilot Studio agents create for themselves. Their description contains " +
                    "\"power virtual agents\".\r\nA change takes effect with the next Load / Refresh."
            };

            // Never a user setting, just a readout of what the environment uses.
            this.lblBuModeIndicator.ToolTipText =
                "Whether this environment uses modernized (matrix) or classic business units.\r\n" +
                "Read from the environment on Load / Refresh, it can't be changed here.";

            this.toolStrip.Items.AddRange(new ToolStripItem[] { this.tsbLoad, this.tshIgnoreAgentTeams, this.lblBuModeIndicator, this.tslEnvironment });
            this.toolStrip.TabStop = true;
            Look.Primary(this.tsbLoad);
            Look.Style(this.toolStrip, isToolbar: true);

            // ---- Roles, teams and users ----
            this.view.SameLabel = "Same roles as...";
            // Hands the one picked team or user to "Modernized BU Security Role Inspector" over XrmToolBox's
            // message bus (issue #17). It shows one record at a time.
            this.btnInspect.Click += new System.EventHandler(this.btnInspect_Click);
            this.view.AddAction(this.btnInspect, () => this._model.Lead == AddonMirror.Side.Who && this._model.Picked.Count == 1);
            this.view.SetMessageLine(this.lineResult);
            this.view.ReviewClicked += new System.EventHandler(this.view_ReviewClicked);
            this.view.Changed += new System.EventHandler(this.view_Changed);
            this.btnLoad.Click += new System.EventHandler(this.tsbLoad_Click);

            // ---- Control ----
            // The last one docks first.
            this.Controls.Add(this.view);
            this.Controls.Add(this.stopBar);
            this.Controls.Add(this.toolStrip);
            this.Controls.Add(this.band);
            this.toolStrip.TabIndex = 0;
            this.stopBar.TabIndex = 1;
            this.view.TabIndex = 2;
            if (Look.IsOn) this.BackColor = Look.Ground;
            this.Name = "BuMatrixSecurityRoleAssignerControl";
            this.Size = new Size(1000, 640);

            this.ResumeLayout(false);
            this.PerformLayout();
        }
    }
}
