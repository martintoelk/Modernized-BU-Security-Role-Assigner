using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using AddonLook;
using AddonMirror;
using BuMatrixSecurityRoleAssigner.Core;
using McTools.Xrm.Connection;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;
using Count = AddonMirror.Text;

namespace BuMatrixSecurityRoleAssigner
{
    // IMessageBusHost is XrmToolBox's host-mediated channel between tools; implementing it is
    // what lets this tool hand a selected team/user to the Role Inspector (issue #17). See
    // OpenInInspector for what the host does with the message.
    public partial class BuMatrixSecurityRoleAssignerControl : PluginControlBase, IMessageBusHost
    {
        // What the environment holds, the changes that were not saved yet, and the question about them.
        private readonly Sheet<RoleData> _sheet;
        private readonly MirrorModel _model;
        private readonly Tab _teams = new Tab("teams", "Teams", "team") { Filter = "All business units", GroupHeader = "Business unit" };
        private readonly Tab _users = new Tab("users", "Users", "user") { Filter = "All business units", GroupHeader = "Business unit" };

        // Filters of the roles. Without options they are hidden.
        private readonly Scope _unit = new Scope { Label = "All business units" }, _solution = new Scope { Label = "All solutions" };

        private readonly Notice _notice;

        // Which connection the lists belong to and what is running. Only touched on the UI thread.
        private readonly ToolSession _session = new ToolSession();

        // Two clicks on Load while the host connects bring two connections, and the second load is
        // refused because the first still runs. It starts when that one ends.
        private bool _loadWanted;

        public BuMatrixSecurityRoleAssignerControl()
        {
            // The rules ask for the data when they are used, because every load brings new ones.
            _model = new MirrorModel(new AssignerWords(), RoleData.Rules(() => _sheet.Data), "Roles", "role", _teams, _users)
            {
                FromHeader = "Business unit", WhatScopes = new[] { _unit, _solution }
            };
            _unit.Has = role => _sheet.Data.IsFrom(role.Id, _unit.Value);
            _solution.Has = role => _sheet.Data.IsIn(role.Id, _solution.Value);
            _sheet = new Sheet<RoleData>(_model, data => data.Roles, data => data.ToRows(), RoleData.IsSamePlan, Fill);
            InitializeComponent();
            _notice = new Notice(lineResult, btnShowResult);
            ConnectionUpdated += OnConnectionSwitched;
            Disposed += (s, e) => WatchImpersonation(null);

            _sheet.Switched();
            ShowSheet();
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
            // Once more on the UI thread: a change that was confirmed in between has started without the first one.
            if (InvokeRequired) Invoke(new Action(Drop));
            else Drop();

            void Drop()
            {
                stopBar.RequestStop();
                DropLists();
            }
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
            _notice.Clear();
            _sheet.Switched();
            ShowSheet();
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
            if (locked) _hadFocus = view.ContainsFocus;
            toolStrip.Enabled = !locked;
            view.Enabled = !locked;
            // Disabling it took the focus from the list or button that had it. Another tool keeps it.
            if (!locked && _hadFocus && FindForm()?.ContainsFocus == true) view.FocusList();
        }

        private bool _hadFocus;

        /// <summary>For the background work, which may outlive the tool.</summary>
        private void Report(string message)
        {
            if (!IsDisposed) SetWorkingMessage(message);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (view.HandleKey(keyData)) return true;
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

        // Once connected, the host finds the method again by its name: a lambda would throw.
        private void view_ReviewClicked(object sender, EventArgs e) => ExecuteMethod(ReviewChanges);

        private void view_Changed(object sender, EventArgs e) => _notice.EndHint();

        private void btnInspect_Click(object sender, EventArgs e) => OpenInInspector();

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
                    var held = service.RetrieveHeld(
                        loaded => Report($"Loaded {teams.Count:N0} teams, {users.Count:N0} users and {roles.Count:N0} roles. " +
                                                    $"Loading who has them... {loaded:N0} so far"));
                    args.Result = new RoleData(teams, users, roles, service.GetModernizedBuStatus(), held, service.RetrieveMemberCounts(), service.RetrieveSolutions());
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
                        _notice.Say(Tone.Error, $"Could not load from {environment}. {args.Error.Message}");
                        // Roles that were sent wait for the next load, unless the lists from before are still there.
                        if (_sheet.Data != null) TakeOverRoles();
                        return;
                    }

                    _sheet.Loaded((RoleData)args.Result);
                    ShowSheet();
                    if (!_sheet.Data.HasSolutions) _notice.Say(Tone.Info, "The solutions could not be read, so the roles can't be filtered by solution. Everything else works.");
                    RunWaiting();
                }
            });
        }

        /// <summary>Gives the model the rows of newly loaded data, or none.</summary>
        private void Fill(RoleData data)
        {
            _teams.Items = data?.Teams ?? new Item[0];
            _users.Items = data?.Users ?? new Item[0];
            _teams.PeopleHeader = data?.HasMembers == true ? "People" : null;
            // With classic business units a role always comes from the own one, so there is nothing to show or to filter.
            _model.FromHeader = data?.Units.Count > 0 ? "Business unit" : null;
            _unit.Options = data?.Units ?? new KeyValuePair<string, string>[0];
            _solution.Options = data?.Solutions ?? new KeyValuePair<string, string>[0];
        }

        /// <summary>Shows what is loaded, or why nothing is there.</summary>
        private void ShowSheet()
        {
            EnvironmentInfo.Show(tslEnvironment, ConnectionDetail);
            band.Say(EnvironmentInfo.IsProduction(ConnectionDetail), EnvironmentInfo.NameOf(ConnectionDetail, withMark: false));
            lblBuModeIndicator.Text = "Business units: " +
                (_sheet.Data == null ? "not loaded"
                : _sheet.Data.Mode == ModernizedBuStatus.Yes ? "modernized"
                : _sheet.Data.Mode == ModernizedBuStatus.No ? "classic"
                : "could not be read");
            if (_sheet.Data != null) view.Reload();
            else if (_session.Phase == SessionPhase.Stale)
                view.ShowBlank("The connection changed", $"This tool is connected to {EnvironmentInfo.NameOf(ConnectionDetail)} now. Click Load / Refresh to read its teams, users and security roles.", btnLoad);
            else view.ShowBlank("Nothing loaded yet", "Click Load / Refresh to read the teams, users and security roles. Loading changes nothing.", btnLoad);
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
            var tab = isUser ? _users : _teams;
            var from = tab.Items.FirstOrDefault(item => item.Id == handoff.Id.ToString())?.Name ?? $"a {tab.One} that is not in the list";
            var roles = handoff.RowsFor(_sheet.Data.AllRoles, _sheet.Data.AllRoles, out var missing);
            var notFound = missing == 0 ? "" : $"{missing} more {(missing == 1 ? "role was" : "roles were")} sent, but not found here. Click Load / Refresh if {(missing == 1 ? "it is" : "they are")} new.";
            if (roles.Count == 0)
            {
                _notice.Say(Tone.Warning, $"No roles taken over. None of the roles of {from} was found. {notFound}".TrimEnd());
                return;
            }

            var ids = new HashSet<string>(roles.Select(_sheet.Data.KeyOf));
            _model.ClearFilters();
            // It could hide some of them.
            _unit.Value = _solution.Value = "";
            _model.SwitchTab(tab);
            _model.Pick(Side.What, _model.What.Where(role => ids.Contains(role.Id)));
            view.Reload();
            view.FocusList();
            _notice.Say(missing == 0 ? Tone.Info : Tone.Warning,
                $"{Count.Plural(ids.Count, "role")} of {from} {(ids.Count == 1 ? "is" : "are")} picked. Nothing was changed. Now tick who should get {(ids.Count == 1 ? "it" : "them")}. {notFound}".TrimEnd());
        }

        /// <summary>
        /// Hands the selected team/user to the Role Inspector. The host resolves
        /// <see cref="InspectorPluginName"/> against the installed tools, opens it if it isn't
        /// already open on this connection, brings it to the front, and delivers the payload -
        /// and shows its own error if the tool isn't installed, which is why there is no
        /// "is it installed" check here to get out of date.
        /// </summary>
        private void OpenInInspector()
        {
            // The click can still arrive after the lists were cleared.
            if (_model.Lead != Side.Who || _model.Picked.Count != 1) return;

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
                TargetArgument = RoleHandoff.ForTarget(_sheet.Data.TargetOf(_model.Picked[0].Id)).ToPayload()
            });
        }

        // ------------------------------------------------------------------ Review and save

        /// <summary>
        /// Reads what the changed teams and users have now, so that the question says what would really change.
        /// Nothing is written before the user has answered it. Passed to ExecuteMethod, so it must not get an overload.
        /// </summary>
        private void ReviewChanges()
        {
            if (!_session.TryStart(SessionJob.Read, out var ticket)) return;

            // Read on the UI thread. By the time the worker runs, the connection may be another one.
            var service = new TeamRoleAssignmentService(Service);
            var where = new DialogEnvironment(ConnectionDetail);
            var targets = _model.Draft.ChangedIds.Select(_sheet.Data.TargetOf).ToList();
            var message = $"Reading the current roles in {where.Name}...";

            SetLocked(true);
            stopBar.Start("Cancel", isChange: false);
            WorkAsync(new WorkAsyncInfo
            {
                Message = message,
                Work = (worker, args) => args.Result = service.ReadHeld(targets, read => Report($"{message}\r\n{read:N0} of {targets.Count:N0}"), stopBar.StopRequested),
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
                        _notice.Say(Tone.Error, $"Could not read the current roles, so nothing was changed in {where.Name}. {args.Error.Message}");
                    }
                    else if (switched)
                    {
                        TellSwitched();
                    }
                    else if (usable && args.Result != null)
                    {
                        // Without a result the user clicked Cancel.
                        ShowHeld((Dictionary<Guid, HashSet<Guid>>)args.Result);
                        Confirm(service, where);
                        return;
                    }
                    RunWaiting();
                }
            });
        }

        /// <summary>These hold something else now. The changes that are still open stay on top of it.</summary>
        private void ShowHeld(IReadOnlyDictionary<Guid, HashSet<Guid>> held, Func<Change, bool> isOpen = null)
        {
            _sheet.Read(data => data.Update(held), isOpen);
            view.Reload(keepsPlace: true);
        }

        private void TellSwitched() =>
            _notice.Say(Tone.Warning, "The connection or the impersonated user was switched. Nothing was changed.");

        private void Confirm(TeamRoleAssignmentService service, DialogEnvironment where)
        {
            var plan = new ChangePlan(_sheet.Data, _model.Draft, _sheet.Ask() ?? new Change[0]);
            if (plan.Changes == 0)
            {
                var leftOut = string.Join(" ", plan.LeftOut());
                _notice.Say(Tone.Info, $"Nothing to change. {(leftOut.Length > 0 ? leftOut : "Somebody else has made these changes already.")}");
                RunWaiting();
                return;
            }

            // Started before asking, so that a connection switched while the question is open shows.
            if (!_session.TryStart(SessionJob.Write, out var ticket)) return;

            var confirmed = MessageDialog.Ask(this, plan.Title, plan.Loss, where, plan.Warnings(), plan.Details(), $"Apply to {where.Name}");
            if (IsDisposed) return;
            var isCurrent = _sheet.Close();
            if (!confirmed || !isCurrent || !_session.IsValid(ticket))
            {
                var switched = !_session.IsValid(ticket);
                _session.End(ticket, succeeded: false);
                if (switched) TellSwitched();
                else view.FocusList();
                RunWaiting();
                return;
            }
            Save(service, where, plan, ticket);
        }

        private void Save(TeamRoleAssignmentService service, DialogEnvironment where, ChangePlan plan, int ticket)
        {
            _notice.Clear();
            SetLocked(true);
            stopBar.Start("Stop after this change", isChange: true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Saving in {where.Name}...",
                Work = (worker, args) =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    args.Result = service.Apply(plan, progress: p => Report(ProgressText(p, where.Name, stopwatch.Elapsed)), stop: stopBar.StopRequested);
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
                        _notice.Say(Tone.Error, $"{meanwhile} In {where.Name}: {args.Error.Message}".TrimStart());
                    }
                    else
                    {
                        var result = (ChangeResult)args.Result;
                        // What failed or was not tried stays as a change to review.
                        if (!switched) ShowHeld(result.Held(), change => !result.IsReplaced(change));
                        void Tell() => MessageDialog.Tell(this, result.Title, result.Headline, where, (switched ? meanwhile + "\r\n\r\n" : "") + result.Summary());
                        if (!switched)
                        {
                            _notice.Say(result.HasErrors ? Tone.Error : result.IsDone ? Tone.Done : Tone.Warning,
                                $"{(result.IsDone || result.HasErrors ? "" : result.Title + ". ")}{result.Headline} {where.Name}, {DateTime.Now:HH:mm}.", Tell);
                            view.FocusList();
                        }
                        // The line is enough when everything went well.
                        if (switched || !result.IsDone) Tell();
                    }
                    RunWaiting();
                }
            });
        }

        // The time that is left comes from how fast it went so far, because no two changes take equally long.
        private static string ProgressText(AssignRemoveProgress p, string environment, TimeSpan elapsed)
        {
            var text = $"Saving in {environment}...\r\n{p.UnitsDone:N0} of {Count.Plural(p.TotalUnits, "change")}, {p.CurrentTargetName}";
            if (p.UnitsDone == 0 || p.UnitsDone == p.TotalUnits) return text;
            var left = TimeSpan.FromTicks(elapsed.Ticks / p.UnitsDone * (p.TotalUnits - p.UnitsDone));
            return left.TotalSeconds < 1 ? text : $"{text}\r\nAbout {(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00} left";
        }
    }
}
