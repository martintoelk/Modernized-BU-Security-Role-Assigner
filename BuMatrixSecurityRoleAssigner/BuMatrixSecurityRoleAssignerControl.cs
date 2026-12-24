using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using AddonLook;
using BuMatrixSecurityRoleAssigner.Core;
using McTools.Xrm.Connection;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace BuMatrixSecurityRoleAssigner
{
    // IMessageBusHost is XrmToolBox's host-mediated channel between tools; implementing it is
    // what lets this tool hand a selected team/user to the Role Inspector (issue #17). See
    // OpenInInspector for what the host does with the message.
    public partial class BuMatrixSecurityRoleAssignerControl : PluginControlBase, IMessageBusHost
    {
        // Full, unfiltered caches. The list views are populated from these (with text filters applied).
        private List<TeamItem> _allTeams = new List<TeamItem>();
        private List<UserItem> _allUsers = new List<UserItem>();
        private List<RoleItem> _allRoles = new List<RoleItem>();

        // Informational per GetModernizedBuStatus's doc comment, but also drives whether the roles
        // list collapses BU-duplicate rows (see PopulateRoleList) - classic-BU orgs otherwise show a
        // confusing one-row-per-BU-copy list for what is really one logical role.
        private ModernizedBuStatus _modernizedBuStatus = ModernizedBuStatus.Unknown;

        // Click-to-sort state, one per grid (issue #23). Held here rather than in the ListViews
        // so it survives repopulation - the lists are rebuilt from the caches on every filter
        // keystroke and on the Teams/Users toggle.
        private readonly GridSort _targetSort = new GridSort();
        private readonly GridSort _roleSort = new GridSort();
        private readonly SelectionMemory<object> _targetSelection = new SelectionMemory<object>();
        private readonly SelectionMemory<object> _roleSelection = new SelectionMemory<object>();

        // Both grids are virtual-mode ListViews driven from the caches above: the control holds
        // no rows and no check state of its own, which is what keeps a filter keystroke or a
        // "Select All" from costing one native call per row on a large tenant. See VirtualGrid.
        private readonly VirtualGrid _targetGrid;
        private readonly VirtualGrid _roleGrid;

        // Teams vs Users - never mixed. tsbUsers.Checked is the single source of truth; this
        // just makes call sites read as "which mode", not "which button".
        private bool UsersMode => tsbUsers.Checked;

        private string TargetNoun => UsersMode ? "user" : "team";

        private readonly Notice _notice;

        // Which connection the lists belong to and what is running. Only touched on the UI thread.
        private readonly ToolSession _session = new ToolSession();

        // Two clicks on Load while the host connects bring two connections, and the second load is
        // refused because the first still runs. It starts when that one ends.
        private bool _loadWanted;

        public BuMatrixSecurityRoleAssignerControl()
        {
            InitializeComponent();

            _targetGrid = new VirtualGrid(lvTeams, _targetSort, _targetSelection);
            _notice = new Notice(lineResult, btnShowResult);
            _roleGrid = new VirtualGrid(lvRoles, _roleSort, _roleSelection);
            // Checks no longer come back as per-row ItemChecked events (virtual mode raises
            // none), so the status line is refreshed once per user action instead of once per row.
            _targetGrid.CheckedChanged += (s, e) => OnCheckedChanged();
            _roleGrid.CheckedChanged += (s, e) => OnCheckedChanged();
            ConnectionUpdated += OnConnectionSwitched;
            Disposed += (s, e) => WatchImpersonation(null);

            Look.Style(lvRoles, _roleGrid.IsRepeated);
            Look.Style(lvTeams, _targetGrid.IsRepeated);
            _roleGrid.SetColumns(RoleColumns, 0);
            _targetGrid.SetColumns(new[] { 170, 120, 90 }, 0, 2);
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            UpdateBuModeIndicator();
            PopulateTargetList();
            PopulateRoleList();
        }

        /// <summary>
        /// Everything on screen came from the old connection, and its role and team ids mean nothing
        /// in another one, so it goes. A running add or remove carries on where it was confirmed.
        /// </summary>
        private void OnConnectionSwitched(object sender, ConnectionUpdatedEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(new MethodInvoker(() => OnConnectionSwitched(sender, e)));
                return;
            }

            // Roles that another tool sent were read from the old connection. Without one, they are what asked for it.
            if (_watched != null) _takeOver = null;
            WatchImpersonation(ConnectionDetail);
            DropLists();
        }

        /// <summary>
        /// Impersonating somebody else, or no longer, changes the caller of the connection that is in use. So the
        /// lists go as after a switch, but a running change also stops: the rest would be sent as somebody else.
        /// </summary>
        private void OnImpersonate(object sender, EventArgs e)
        {
            // First and on any thread, because the background work asks before each step.
            stopBar.RequestStop();
            if (IsDisposed) return;
            if (InvokeRequired) Invoke(new Action(DropLists));
            else DropLists();
        }

        /// <summary>The host raises nothing on the tool itself. The connection outlives the tool, so it must be let go.</summary>
        private void WatchImpersonation(ConnectionDetail connection)
        {
            if (_watched != null) _watched.OnImpersonate -= OnImpersonate;
            _watched = connection;
            if (_watched != null) _watched.OnImpersonate += OnImpersonate;
        }

        private ConnectionDetail _watched;

        private void DropLists()
        {
            _session.ConnectionSwitched();
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            _notice.Clear();
            ShowLoaded(new List<TeamItem>(), new List<UserItem>(), new List<RoleItem>(), ModernizedBuStatus.Unknown);
        }

        /// <summary>What had to wait for the job that just ended.</summary>
        private void RunWaiting()
        {
            if (_loadWanted)
            {
                _loadWanted = false;
                ExecuteMethod(LoadData);
            }
            else
            {
                TakeOverRoles();
            }
        }

        // WorkAsync shows a message but leaves the controls usable.
        private void SetLocked(bool locked)
        {
            if (locked) _focused = ActiveControl;
            toolStrip.Enabled = !locked;
            mainTable.Enabled = !locked;
            bar.Enabled = !locked;
            // Disabling them took the focus from the list or button that had it. Another tool keeps it.
            if (!locked && _focused?.CanFocus == true && FindForm()?.ContainsFocus == true) _focused.Focus();
        }

        private Control _focused;

        /// <summary>For the background work, which may outlive the tool.</summary>
        private void Report(string message)
        {
            if (!IsDisposed) SetWorkingMessage(message);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.F5 || !toolStrip.Enabled) return base.ProcessCmdKey(ref msg, keyData);
            ExecuteMethod(LoadData);
            return true;
        }

        // ------------------------------------------------------------------ UI events

        private void tsbLoad_Click(object sender, EventArgs e)
        {
            // ExecuteMethod ensures we have a live connection first (prompts if needed).
            ExecuteMethod(LoadData);
        }

        // ExecuteMethod itself prompts the XTB connection dialog when Service is null, so Add/
        // Remove don't need a manual "connect first" check - that would just replace the host's
        // own connection UI with a plain message box. Both buttons are off until something is loaded.
        // Once connected, the host finds the method again by its name: a lambda would throw.
        private void btnAdd_Click(object sender, EventArgs e) => ExecuteMethod(AddRoles);

        private void btnRemove_Click(object sender, EventArgs e) => ExecuteMethod(RemoveRoles);

        private void AddRoles() => PlanChange(add: true);

        private void RemoveRoles() => PlanChange(add: false);

        private void tsbInspect_Click(object sender, EventArgs e) => OpenInInspector();

        private void tsbSelectTargets_Click(object sender, EventArgs e) => _targetGrid.CheckAllShown();

        private void tsbSelectRoles_Click(object sender, EventArgs e) => _roleGrid.CheckAllShown();

        // Checkboxes, not row highlight, are what Add/Remove/Inspect act on (issue #25); these are
        // the only way to fill or empty a multi-selection short of clicking every row. What each
        // one reaches - shown rows only for Select All, the hidden ones too for Deselect All -
        // is VirtualGrid's call; see CheckAllShown/ClearChecks there.
        private void tsbClearTargets_Click(object sender, EventArgs e) => _targetGrid.ClearChecks();

        private void tsbClearRoles_Click(object sender, EventArgs e) => _roleGrid.ClearChecks();

        private void lvTeams_ColumnClick(object sender, ColumnClickEventArgs e)
        {
            _targetSort.HeaderClicked(e.Column);
            PopulateTargetList();
        }

        private void lvRoles_ColumnClick(object sender, ColumnClickEventArgs e)
        {
            _roleSort.HeaderClicked(e.Column);
            PopulateRoleList();
        }

        private void txtTeamFilter_TextChanged(object sender, EventArgs e) => PopulateTargetList();

        private void tsbTeams_Click(object sender, EventArgs e) => ShowTargets(users: false);

        private void tsbUsers_Click(object sender, EventArgs e) => ShowTargets(users: true);

        private void ShowTargets(bool users)
        {
            tsbTeams.Checked = !users;
            tsbUsers.Checked = users;
            lvTeams.AccessibleName = users ? "Users" : "Teams";
            txtTeamFilter.AccessibleName = users ? "Search users" : "Search teams";
            btnAdd.Text = $"&Add roles to {TargetNoun}s";
            btnRemove.Text = $"&Remove roles from {TargetNoun}s";

            lvTeams.Columns[0].Text = users ? "User" : "Team";
            lvTeams.Columns[2].Text = users ? "Disabled" : "Type";

            PopulateTargetList();
        }

        private void txtRoleFilter_TextChanged(object sender, EventArgs e) => PopulateRoleList();

        // ------------------------------------------------------------------ Load

        private void LoadData()
        {
            if (!_session.TryStart(SessionJob.Load, out var ticket))
            {
                _loadWanted = true;
                return;
            }
            _notice.Clear();
            SetLocked(true);

            // Read UI state before WorkAsync moves the query to the background thread. That goes for
            // Service too: by the time the worker runs, it may be another one.
            var ignorePowerVirtualAgentTeams = chkIgnoreAgentTeams.Checked;
            var service = new TeamRoleAssignmentService(Service);
            var environment = EnvironmentInfo.NameOf(ConnectionDetail);

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Loading teams, users and security roles from {environment}...",
                Work = (worker, args) =>
                {
                    // Each load pages 5,000 rows at a time, so a large tenant is tens of round
                    // trips per entity - minutes in which a fixed "Loading..." says nothing and
                    // reads as a hang. Report the running count instead.
                    var teams = service.RetrieveTeams(ignorePowerVirtualAgentTeams,
                        loaded => Report($"Loading teams... {loaded:N0} so far"));
                    var users = service.RetrieveUsers(
                        loaded => Report($"Loaded {teams.Count:N0} teams. Loading users... {loaded:N0} so far"));
                    var roles = service.RetrieveRoles(
                        loaded => Report($"Loaded {teams.Count:N0} teams and {users.Count:N0} users. " +
                                                    $"Loading security roles... {loaded:N0} so far"));
                    var modernizedBuStatus = service.GetModernizedBuStatus();
                    args.Result = Tuple.Create(teams, users, roles, modernizedBuStatus);
                },
                PostWorkCallBack = args =>
                {
                    // The tool was closed meanwhile.
                    if (IsDisposed) return;

                    var switched = !_session.IsValid(ticket);
                    var usable = _session.End(ticket, succeeded: args.Error == null);
                    SetLocked(false);
                    if (switched)
                    {
                        RunWaiting();
                        return;
                    }
                    _loadWanted = false;
                    if (!usable)
                    {
                        // Or it would try to load again and again.
                        _takeOver = null;
                        _notice.Say(Tone.Error, $"Could not load from {environment}. {args.Error.Message}");
                        return;
                    }

                    var result = (Tuple<List<TeamItem>, List<UserItem>, List<RoleItem>, ModernizedBuStatus>)args.Result;
                    ShowLoaded(result.Item1, result.Item2, result.Item3, result.Item4);
                    RunWaiting();
                }
            });
        }

        private void ShowLoaded(List<TeamItem> teams, List<UserItem> users, List<RoleItem> roles, ModernizedBuStatus modernizedBuStatus)
        {
            _allTeams = teams;
            _allUsers = users;
            _allRoles = roles;
            _modernizedBuStatus = modernizedBuStatus;
            // Checks are remembered by model identity, and a reload replaces every model
            // - so drop rows and checks together rather than leaving the memories holding
            // objects from the previous cache.
            _targetGrid.Reset();
            _roleGrid.Reset();
            btnAdd.Enabled = btnRemove.Enabled = tsbInspect.Enabled = _session.Phase == SessionPhase.Ready;
            UpdateBuModeIndicator();
            PopulateTargetList();
            PopulateRoleList();
        }

        // ------------------------------------------------------------------ List population + filtering

        private static bool Match(string filter, params string[] fields)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            return fields.Any(f => !string.IsNullOrEmpty(f) &&
                                   f.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Sorting the built rows (rather than the model lists) keeps "what you sort" identical to
        // "what you see" - GridSort only ever reads cell text - so one code path sorts both grids
        // regardless of what their rows are made of. VirtualGrid.Show applies it.
        private void PopulateTargetList()
        {
            var filter = txtTeamFilter.Text?.Trim();

            IEnumerable<GridRow> rows;
            if (UsersMode)
            {
                rows = _allUsers
                    .Where(u => Match(filter, u.Name, u.BusinessUnitName))
                    .Select(u => new GridRow(u, u.Name, u.BusinessUnitName, u.IsDisabled ? "Yes" : ""));
            }
            else
            {
                rows = _allTeams
                    .Where(t => Match(filter, t.Name, t.BusinessUnitName))
                    .Select(t => new GridRow(t, t.Name, t.BusinessUnitName, t.TeamType));
            }

            _targetGrid.EmptyText = EmptyText(UsersMode ? _allUsers.Count : _allTeams.Count, TargetNoun);
            _targetGrid.Show(rows);
            UpdateStatus();
        }

        /// <summary>Why a list has no rows, or that it only seems so because of the search.</summary>
        private string EmptyText(int total, string noun) =>
            _session.Phase == SessionPhase.Stale ? $"The connection changed to {EnvironmentInfo.NameOf(ConnectionDetail)}. Click Load / Refresh to read the roles."
            : _session.Phase == SessionPhase.Empty ? "Click Load / Refresh to read the roles."
            : total == 0 ? $"This environment has no {noun} that you can see."
            : $"No {noun} matches the search.";

        // Never a user setting, just a readout of what the environment uses.
        private void UpdateBuModeIndicator()
        {
            lblBuModeIndicator.Text = "Business units: " +
                (_session.Phase != SessionPhase.Ready ? "not loaded"
                : _modernizedBuStatus == ModernizedBuStatus.Yes ? "modernized"
                : _modernizedBuStatus == ModernizedBuStatus.No ? "classic"
                : "not known");
            lblRoleHint.Visible = _modernizedBuStatus == ModernizedBuStatus.Yes;
            // There a row stands for the role in every business unit, so removing takes every copy anyway.
            if (CollapseRolesByRootRole == chkRemoveAllBus.Enabled) chkRemoveAllBus.Checked = CollapseRolesByRootRole;
            chkRemoveAllBus.Enabled = !CollapseRolesByRootRole;
            chkRemoveAllBus.Text = CollapseRolesByRootRole ? "Copies are always removed (classic business units)" : "Also remove copies from other business units";
        }

        // Classic-BU orgs (status No) typically carry a redundant copy of every role in every BU;
        // showing one row per copy is noisy and the per-row BU doesn't mean anything the way it
        // does for modernized BUs. Collapse to one row per logical role (RootRoleId) instead, and
        // hide the BU column. Yes/Unknown keep today's per-BU-row display unchanged (fail open -
        // never collapse on a failed probe).
        private bool CollapseRolesByRootRole => _modernizedBuStatus == ModernizedBuStatus.No;

        private int[] RoleColumns => new[] { 200, CollapseRolesByRootRole ? 0 : 145 };

        // Tracks the collapse state the column widths were last set for, so PopulateRoleList only
        // touches them on an actual collapse/expand transition - not on every repopulation
        // (e.g. each filter keystroke), which would otherwise clobber a manual column resize.
        private bool _columnsSetForCollapse;

        private void PopulateRoleList()
        {
            var filter = txtRoleFilter.Text?.Trim();
            var collapse = CollapseRolesByRootRole;
            if (_columnsSetForCollapse != collapse)
            {
                _roleGrid.SetColumns(RoleColumns, 0);
                _columnsSetForCollapse = collapse;
            }

            var roles = RolesForDisplay(collapse);

            _roleGrid.EmptyText = EmptyText(_allRoles.Count, "role");
            _roleGrid.Show(
                roles.Where(r => Match(filter, r.Name, collapse ? null : r.BusinessUnitName))
                     .Select(r => new GridRow(r, r.Name, collapse ? "" : r.BusinessUnitName)));
            UpdateStatus();
        }

        private IEnumerable<RoleItem> RolesForDisplay(bool collapse)
        {
            return collapse
                ? _allRoles.GroupBy(r => r.RootRoleId)
                           .Select(g => g.FirstOrDefault(r => r.Id == g.Key) ?? g.First())
                           .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                : _allRoles;
        }

        private void OnCheckedChanged()
        {
            _notice.EndHint();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            btnAdd.IsReady = btnRemove.IsReady = GetSelectedRoles().Count > 0 && GetSelectedTargets().Count > 0;
            if (_session.Phase != SessionPhase.Ready)
            {
                tslRoles.Text = "Security roles";
                ShowTabs(string.Empty);
                var name = ConnectionDetail == null ? "" : ConnectionDetail.ConnectionName + ". ";
                bar.Say("Nothing loaded", name + "Adds and removes security roles on teams and users.", IsProduction);
                return;
            }
            var targetTotal = UsersMode ? _allUsers.Count : _allTeams.Count;
            var roleTotal = CollapseRolesByRootRole
                ? _allRoles.Select(r => r.RootRoleId).Distinct().Count()
                : _allRoles.Count;
            // Counted through the same accessors Add/Remove use, so "N checked" is exactly the
            // batch size the confirmation dialog will quote. That means it counts rows the filter
            // box is hiding (they stay in the batch), and it does not count rows belonging to the
            // mode that isn't showing - the target memory spans Teams and Users, but one run only
            // ever acts on one of them.
            int roles = GetSelectedRoles().Count, targets = GetSelectedTargets().Count, hidden = HiddenRows().Count;
            tslRoles.Text = "Security roles  " + ShownOf(_roleGrid.ShownCount, roleTotal);
            ShowTabs(ShownOf(_targetGrid.ShownCount, targetTotal));
            var hiddenText = hidden == 0 ? "" : hidden == 1 ? "1 checked row is hidden by the search. " : $"{hidden:N0} checked rows are hidden by the search. ";
            bar.Say(roles + targets == 0
                    ? $"Check roles on the left and {TargetNoun}s on the right"
                    : $"{Count(roles, "role")} and {Count(targets, TargetNoun)} checked",
                $"{ConnectionDetail?.ConnectionName}. {hiddenText}Nothing changes until you confirm.", IsProduction);
        }

        private void ShowTabs(string count)
        {
            Look.Tab(tsbTeams, "Teams", count);
            Look.Tab(tsbUsers, "Users", count);
        }

        private static string ShownOf(int shown, int total) => shown == total ? $"{total:N0}" : $"{shown:N0} of {total:N0}";

        /// <summary>XrmToolBox knows no type of an environment, only the text the user marked the connection with.</summary>
        private bool IsProduction => EnvironmentInfo.IsProduction(ConnectionDetail);

        /// <summary>Checked rows that count although the search hides them.</summary>
        private List<object> HiddenRows()
        {
            var shown = new HashSet<object>(_targetGrid.ShownModels.Concat(_roleGrid.ShownModels));
            return GetSelectedTargets().Cast<object>().Concat(GetSelectedRoles()).Where(row => !shown.Contains(row)).ToList();
        }

        private List<IAssignmentTarget> GetSelectedTargets()
        {
            var targets = UsersMode
                ? _allUsers.Cast<IAssignmentTarget>()
                : _allTeams.Cast<IAssignmentTarget>();
            return _targetSelection.Selected(targets.Cast<object>()).Cast<IAssignmentTarget>().ToList();
        }

        private List<RoleItem> GetSelectedRoles()
        {
            return _roleSelection.Selected(RolesForDisplay(CollapseRolesByRootRole).Cast<object>())
                .Cast<RoleItem>().ToList();
        }

        // ------------------------------------------------------------------ Role Inspector handoff

        /// <summary>
        /// Display name of the tool we hand off to, matched by XrmToolBox against that tool's MEF
        /// <c>ExportMetadata("Name", ...)</c>. String-matched, not type-matched - the two plugins
        /// never reference each other - so renaming the Inspector's export breaks this silently,
        /// with no compiler error.
        /// </summary>
        private const string InspectorPluginName = "Modernized BU Security Role Inspector";

        /// <summary>Its name up to version 1.0.15, which understands the same message.</summary>
        private const string OldInspectorPluginName = "User/Team Role Inspector";

        /// <summary>
        /// Raised to ask the host to route a message to another tool. XrmToolBox subscribes to
        /// this on every loaded plugin control and does the routing itself; nothing here talks to
        /// the other tool directly.
        /// </summary>
        public event EventHandler<MessageBusEventArgs> OnOutgoingMessage;

        /// <summary>
        /// The Inspector sends the roles of a team or user that somebody else should get. Any tool can send a
        /// message, so it only checks roles: who gets them, adding and the confirmation stay with the user.
        /// Anything else is ignored.
        /// </summary>
        public void OnIncomingMessage(MessageBusEventArgs message)
        {
            // TargetArgument is dynamic: without the cast the call would be too, and `out` won't compile.
            if (!RoleHandoff.TryParse((object)message?.TargetArgument, out var handoff) || handoff.RoleIds.Count == 0) return;
            _takeOver = handoff;

            // The host calls this right after showing the tool, maybe before its window exists.
            if (IsHandleCreated) BeginInvoke(new MethodInvoker(TakeOverRoles));
            else HandleCreated += TakeOverOnHandleCreated;
        }

        private void TakeOverOnHandleCreated(object sender, EventArgs e)
        {
            HandleCreated -= TakeOverOnHandleCreated;
            BeginInvoke(new MethodInvoker(TakeOverRoles));
        }

        /// <summary>Roles that wait for a connection, for a load, or for the end of a running job.</summary>
        private RoleHandoff _takeOver;

        /// <summary>Checks the roles that another tool sent, if there are any. Passed to ExecuteMethod, so it must not get an overload.</summary>
        private void TakeOverRoles()
        {
            if (_takeOver == null || IsDisposed) return;
            if (Service == null)
            {
                ExecuteMethod(TakeOverRoles);
                return;
            }
            if (_session.Job != SessionJob.None) return;   // comes back here when it ends
            if (_session.Phase != SessionPhase.Ready)
            {
                LoadData();
                return;
            }

            var handoff = _takeOver;
            _takeOver = null;
            var isUser = handoff.Entity == "systemuser";
            var owner = isUser ? _allUsers.FirstOrDefault(u => u.Id == handoff.Id)?.Name : _allTeams.FirstOrDefault(t => t.Id == handoff.Id)?.Name;
            var from = owner ?? (isUser ? "a user that is not in the list" : "a team that is not in the list");
            var environment = new DialogEnvironment(ConnectionDetail);
            var all = _allRoles;
            var roles = handoff.RowsFor(all, RolesForDisplay(CollapseRolesByRootRole), out var missing);
            var notRead = missing == 0 ? "" : $"{missing} more {(missing == 1 ? "role was" : "roles were")} sent, but not found here. Click Load / Refresh if {(missing == 1 ? "it is" : "they are")} new.";
            if (roles.Count == 0)
            {
                _notice.Say(Tone.Warning, $"No roles taken over. None of the roles of {from} was found. {notRead}".TrimEnd());
                return;
            }

            // Rows checked earlier count too, even if the search hides them.
            if (_targetGrid.Checked.Count + _roleGrid.Checked.Count > 0 &&
                !MessageDialog.Ask(this, $"Replace what is checked now with {Count(roles.Count, "role")} of {from}?", environment,
                    new[] { "All rows that are checked now, also hidden ones, are unchecked." }, RoleLines(roles), "Replace")) return;
            // The connection was switched while the question was open.
            if (IsDisposed || _allRoles != all) return;

            _targetGrid.Reset();
            _roleGrid.Reset();
            txtRoleFilter.Clear();
            txtTeamFilter.Clear();
            foreach (var role in roles) _roleGrid.Checked.Set(role, true);
            ShowTargets(isUser);
            PopulateRoleList();
            var headline = $"{Count(roles.Count, "role")} of {from} {(roles.Count == 1 ? "is" : "are")} checked. Nothing was changed.";
            var next = $"Now check the {TargetNoun}s that should get {(roles.Count == 1 ? "it" : "them")}, and click \"{btnAdd.Text.Replace("&", "")}\".";
            _notice.Say(missing == 0 ? Tone.Info : Tone.Warning, $"{headline} {next} {notRead}".TrimEnd(),
                () => MessageDialog.Tell(this, "Roles taken over", headline, environment, (notRead.Length > 0 ? notRead + "\r\n\r\n" : "") + RoleLines(roles)));
        }

        private static string Count(int count, string noun) => $"{count:N0} {noun}{(count == 1 ? "" : "s")}";

        private string RoleLines(IEnumerable<RoleItem> roles) =>
            string.Join("\r\n", roles.Select(r => CollapseRolesByRootRole ? r.Name : r.DisplayName).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase));

        /// <summary>
        /// Hands the selected team/user to the Role Inspector. The host resolves
        /// <see cref="InspectorPluginName"/> against the installed tools, opens it if it isn't
        /// already open on this connection, brings it to the front, and delivers the payload -
        /// and shows its own error if the tool isn't installed, which is why there is no
        /// "is it installed" check here to get out of date.
        /// </summary>
        private void OpenInInspector()
        {
            var targets = GetSelectedTargets();
            var targetNoun = TargetNoun;

            if (targets.Count == 0)
            {
                _notice.Hint($"Check the {targetNoun} you want to inspect.");
                return;
            }

            // Unlike Add/Remove, this is not a batch operation: the Inspector shows one record at
            // a time, so silently picking one out of a multi-selection would open something the
            // user didn't ask for.
            if (targets.Count > 1)
            {
                _notice.Hint($"The Role Inspector shows one {targetNoun} at a time. Check only the {targetNoun} you want to inspect.");
                return;
            }

            // The host subscribes to this on every plugin control it loads, so a null here means
            // we aren't running under a host that routes messages. Worth saying out loud: every
            // other outcome on this path reports itself (the host shows its own "Cannot switch to
            // tool ..." when the target isn't installed), and a button that does nothing at all,
            // silently, is indistinguishable from a hang.
            if (OnOutgoingMessage == null)
            {
                _notice.Say(Tone.Warning, "This copy of XrmToolBox did not connect the tool-to-tool message bus, so the Role Inspector can't be opened from here. Open it from the tool list instead.");
                return;
            }

            // Sent as a string rather than a RoleHandoff instance: the Inspector is a separate
            // assembly that cannot name this type. See RoleHandoff's remarks.
            // If neither is installed, the host says so and names the new one.
            OnOutgoingMessage(this, new MessageBusEventArgs(OtherTool.InstalledName(InspectorPluginName, OldInspectorPluginName) ?? InspectorPluginName)
            {
                TargetArgument = RoleHandoff.ForTarget(targets[0]).ToPayload()
            });
        }

        // ------------------------------------------------------------------ Add / Remove

        /// <summary>Everything a change needs. Read on the UI thread, because the plugin's own fields may change meanwhile.</summary>
        private sealed class ChangeRequest
        {
            public TeamRoleAssignmentService Service;
            /// <summary>Its name, for messages.</summary>
            public string Environment => Where.Name;
            public DialogEnvironment Where;
            public string TargetNoun;
            public List<object> HiddenRows;
            public AssignmentPlan Plan;

            public string Verb => Plan.Add ? "Add roles" : "Remove roles";
        }

        /// <summary>
        /// Reads what the checked teams or users have now, so that the question can say what would really
        /// change. Nothing is written before the user has answered it.
        /// </summary>
        private void PlanChange(bool add)
        {
            var targets = GetSelectedTargets();
            var roles = GetSelectedRoles();
            if (targets.Count == 0 || roles.Count == 0)
            {
                _notice.Hint($"Check at least one {TargetNoun} and one role.");
                return;
            }

            if (!_session.TryStart(SessionJob.Read, out var ticket)) return;

            var request = new ChangeRequest
            {
                Service = new TeamRoleAssignmentService(Service),
                Where = new DialogEnvironment(ConnectionDetail),
                TargetNoun = TargetNoun,
                HiddenRows = HiddenRows()
            };
            var allRoles = _allRoles;
            var mode = _modernizedBuStatus;
            var removeFromAllBus = !add && !CollapseRolesByRootRole && chkRemoveAllBus.Checked;
            var message = $"Reading the current roles in {request.Environment}...";

            SetLocked(true);
            stopBar.Start("Cancel", isChange: false);
            WorkAsync(new WorkAsyncInfo
            {
                Message = message,
                Work = (worker, args) => args.Result = request.Service.Plan(
                    targets, roles, allRoles, add, removeFromAllBus, mode,
                    progress: read => Report($"{message}\r\n{read:N0} of {targets.Count:N0} {request.TargetNoun}s"),
                    stop: stopBar.StopRequested),
                PostWorkCallBack = args =>
                {
                    // The tool was closed meanwhile. The stop bar has stopped the work.
                    if (IsDisposed) return;

                    var switched = !_session.IsValid(ticket);
                    var usable = _session.End(ticket, succeeded: args.Error == null);
                    // In this order, so the focus goes from the stop button back to where it was.
                    SetLocked(false);
                    stopBar.Finish();
                    if (args.Error != null)
                    {
                        _notice.Say(Tone.Error, $"Could not read the current roles, so nothing was changed in {request.Environment}. {args.Error.Message}");
                    }
                    else if (switched)
                    {
                        TellSwitched();
                    }
                    else if (usable && args.Result != null)
                    {
                        // Without a result the user clicked Cancel.
                        request.Plan = (AssignmentPlan)args.Result;
                        ConfirmChange(request);
                        return;
                    }
                    RunWaiting();
                }
            });
        }

        private void TellSwitched() =>
            _notice.Say(Tone.Warning, "The connection or the impersonated user was switched. Nothing was changed.");

        private void ConfirmChange(ChangeRequest request)
        {
            var plan = request.Plan;
            if (plan.Changes == 0)
            {
                _notice.Say(plan.Unreadable == 0 ? Tone.Info : Tone.Error, $"{plan.NothingHeadline(request.TargetNoun)} {request.Environment}.",
                    () => MessageDialog.Tell(this, plan.NothingTitle, plan.NothingHeadline(request.TargetNoun),
                        request.Where, plan.Details(request.TargetNoun, request.HiddenRows)));
                RunWaiting();
                return;
            }

            // Started before asking, so that a connection switched while the question is open shows.
            if (!_session.TryStart(SessionJob.Write, out var ticket)) return;

            var confirmed = MessageDialog.Ask(this, plan.Question(request.TargetNoun), request.Where, plan.Warnings(request.TargetNoun),
                plan.Details(request.TargetNoun, request.HiddenRows), request.Verb, plan.Add ? Glyph.Plus : Glyph.Minus);
            if (IsDisposed) return;
            if (!confirmed || !_session.IsValid(ticket))
            {
                var switched = !_session.IsValid(ticket);
                _session.End(ticket, succeeded: false);
                if (switched) TellSwitched();
                RunWaiting();
                return;
            }
            ApplyChange(request, ticket);
        }

        private void ApplyChange(ChangeRequest request, int ticket)
        {
            _notice.Clear();
            SetLocked(true);
            stopBar.Start("Stop after this change", isChange: true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"{(request.Plan.Add ? "Adding" : "Removing")} roles in {request.Environment}...",
                Work = (worker, args) =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    args.Result = request.Service.Apply(request.Plan,
                        progress: p => Report(FormatProgressMessage(p, request, stopwatch.Elapsed)),
                        stop: stopBar.StopRequested);
                },
                PostWorkCallBack = args =>
                {
                    // The tool was closed meanwhile. The stop bar has stopped the work.
                    if (IsDisposed) return;

                    // Shown even after a switch: the run went where it was confirmed. But
                    // only once then: the line that stays is about the current connection.
                    var switched = !_session.IsValid(ticket);
                    var meanwhile = switched ? "The connection or the impersonated user was switched meanwhile." : "";
                    _session.End(ticket, succeeded: args.Error == null);
                    SetLocked(false);
                    stopBar.Finish();
                    if (args.Error != null)
                    {
                        _notice.Say(Tone.Error, $"{meanwhile} In {request.Environment}: {args.Error.Message}".TrimStart());
                    }
                    else
                    {
                        var log = (OperationLog)args.Result;
                        void Tell() => MessageDialog.Tell(this, log.Title, log.Headline, request.Where,
                            (switched ? meanwhile + "\r\n\r\n" : "") + log.Summary());
                        if (!switched)
                        {
                            _notice.Say(log.Errors.Count > 0 ? Tone.Error : log.NotKnown.Count > 0 || log.NotTried > 0 ? Tone.Warning : Tone.Done,
                                $"{(log.Failed > 0 ? $"{log.Failed:N0} failed. " : log.Title == "Finished" ? "" : log.Title + ". ")}{log.Headline} {request.Environment}, {DateTime.Now:HH:mm}.", Tell);
                        }
                        Tell();
                    }
                    RunWaiting();
                }
            });
        }

        // Turns the role-unit progress the service reports into a message with overall progress
        // and an ETA, so large batches show more than just a spinner. Units are (target x role)
        // pairs rather than targets: with 3 teams x 40 roles a target-denominated bar would only
        // ever read 0/33/66% and show no ETA at all until the first team finished. ETA is derived
        // from throughput-so-far (elapsed / unitsDone) rather than a fixed estimate, since
        // per-unit work (retries, skips) varies. No estimate is shown until at least one unit has
        // settled, since a rate from zero completions is meaningless.
        private static string FormatProgressMessage(AssignRemoveProgress p, ChangeRequest request, TimeSpan elapsed)
        {
            var percent = p.TotalUnits > 0 ? (int)(p.UnitsDone * 100L / p.TotalUnits) : 0;
            // The closing report arrives with every target counted, so clamp rather than showing
            // "team 4 of 3".
            var currentTargetNumber = Math.Min(p.TargetsDone + 1, p.TotalTargets);
            var text = $"{(request.Plan.Add ? "Adding" : "Removing")} roles in {request.Environment}...\r\n" +
                       $"{p.UnitsDone:N0} of {p.TotalUnits:N0} ({percent}%), {request.TargetNoun} {currentTargetNumber:N0} of {p.TotalTargets:N0}";
            if (p.UnitsDone == 0 || p.UnitsDone == p.TotalUnits) return text;

            var left = TimeSpan.FromTicks(elapsed.Ticks / p.UnitsDone * (p.TotalUnits - p.UnitsDone));
            if (left.TotalSeconds < 1) return text;
            return $"{text}\r\nAbout {(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00} left";
        }
    }
}
