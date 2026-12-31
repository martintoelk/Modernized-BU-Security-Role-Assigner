using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace BuMatrixSecurityRoleAssigner.Core
{
    internal sealed class AssignmentRun
    {
        private const int BatchSize = TeamRoleAssignmentService.RoleBatchSize;

        private readonly TeamRoleAssignmentService _service;
        private readonly AssignmentPlan _plan;
        private readonly Action<AssignRemoveProgress> _progress;
        private readonly Func<bool> _stop;
        private readonly OperationLog _log;
        private readonly Func<IAssignmentTarget, RoleItem, bool> _isHeldBack;

        private readonly int _totalUnits;
        private int _unitsDone;
        private int _targetsDone;
        private int _lastReportedUnits = -BatchSize;

        private IAssignmentTarget _target;
        private HashSet<Guid> _existing;
        private List<RoleItem> _open;
        private List<KeyValuePair<string, RoleItem>> _failures;
        private Dictionary<RoleItem, RoleItem> _instead;
        private List<string> _replaced;
        private Dictionary<RoleItem, string> _refused;
        private bool _anyRefusal;

        public AssignmentRun(TeamRoleAssignmentService service, AssignmentPlan plan, Action<AssignRemoveProgress> progress, Func<bool> stop,
            Func<IAssignmentTarget, RoleItem, bool> isHeldBack = null)
        {
            _isHeldBack = isHeldBack ?? ((target, role) => false);
            _service = service;
            _plan = plan;
            _progress = progress;
            _stop = stop ?? (() => false);
            _log = new OperationLog { Add = plan.Add, Confirmed = plan.Changes };
            _totalUnits = plan.Targets.Sum(t => t.Roles.Count);
        }

        private bool Add => _plan.Add;

        public OperationLog Execute()
        {
            foreach (var planned in _plan.Targets)
            {
                _target = planned.Target;
                var unitsBefore = _unitsDone;
                Report(force: true);

                Process(planned);

                _unitsDone = unitsBefore + planned.Roles.Count;
                _targetsDone++;
            }
            Report(force: true);
            return _log;
        }

        private void Report(bool force = false)
        {
            if (_progress == null || (!force && _unitsDone - _lastReportedUnits < BatchSize)) return;
            _lastReportedUnits = _unitsDone;
            _progress(new AssignRemoveProgress(_unitsDone, _totalUnits, _targetsDone, _plan.Targets.Count, _target?.Name ?? string.Empty));
        }

        private void Process(PlannedTarget planned)
        {
            if (planned.ReadError != null)
            {
                _log.Errors.Add($"{_target.Name}: could not read existing roles ({planned.ReadError})");
                return;
            }
            _log.Skipped += AssignmentPlan.Skipped(planned);
            foreach (var skipped in planned.Roles)
            {
                if (skipped.Effect == PlannedEffect.AlreadyDone) AlreadyDone(skipped.Role);
                else if (skipped.Effect == PlannedEffect.NoCopy) NoCopy(skipped.Role);
            }

            _open = planned.Changes.Select(c => c.Role).ToList();
            var heldBack = _open.Where(r => _isHeldBack(_target, r)).ToList();
            if (heldBack.Count > 0)
            {
                _open.RemoveAll(heldBack.Contains);
                _log.NotTried += heldBack.Count;
                _log.HeldBack.Add($"{_target.Name}: {Names(heldBack.Select(r => r.DisplayName))}");
            }
            if (_open.Count == 0) return;
            _unitsDone += planned.Roles.Count - _open.Count;

            _failures = new List<KeyValuePair<string, RoleItem>>();
            _instead = new Dictionary<RoleItem, RoleItem>();
            _replaced = new List<string>();
            _refused = new Dictionary<RoleItem, string>();
            _anyRefusal = false;
            _existing = null;
            var changedBefore = _log.Changed;
            try
            {
                StopIfAsked();
                _existing = _service.GetExistingRoleIds(_target);
                foreach (var role in _open.Where(r => _existing.Contains(r.Id) == Add).ToList())
                {
                    _log.Skipped++;
                    AlreadyDone(role);
                    _open.Remove(role);
                }

                var rows = _open.ToList();
                for (var start = 0; start < rows.Count; start += BatchSize)
                {
                    var batch = rows.Skip(start).Take(BatchSize).ToList();
                    ApplyBatch(batch.Where(_open.Contains).ToList());
                    _unitsDone += batch.Count;
                    Report();
                }
            }
            catch (StoppedException)
            {
            }
            catch (OutcomeUnknownException ex)
            {
                _log.Unknown += ex.Roles.Count;
                _log.NotKnown.Add($"{_target.Name}: {Names(ex.Roles.Select(Describe))}. {ex.Message}");
                _open.RemoveAll(ex.Roles.Contains);
            }
            catch (Exception ex)
            {
                foreach (var role in _open.ToList())
                    Fail(role, $"could not read existing roles ({ex.Message})");
            }

            foreach (var role in _open.Where(_refused.ContainsKey).ToList())
                Fail(role, _refused[role]);

            var there = FindThoseThatAreThere();
            _failures.RemoveAll(f => there.Contains(f.Value));
            _open.RemoveAll(there.Contains);
            if (_existing != null) _log.Held[_target.Id] = _existing;

            foreach (var reason in _failures.GroupBy(f => f.Key, f => f.Value))
                _log.Errors.Add($"{_target.Name}: {Names(reason.Select(Describe))}. {Explain(reason.Key)}");
            _log.Failed += _failures.Count;

            if (_open.Count > 0)
            {
                _log.NotTried += _open.Count;
                _log.LeftAlone.Add($"{_target.Name}: {Names(_open.Select(r => r.DisplayName))}");
            }
            if (_replaced.Count > 0)
                _log.ClassicBuDetected.Add($"{_target.Name}: {Names(_replaced)}");
            if (Add && _log.Changed > changedBefore && _target is UserItem { IsDisabled: true })
                _log.DisabledUserWarnings.Add(_target.Name);
        }

        /// <summary>
        /// Tries each role of a refused batch alone, unless the reason lies in the target or in the load on
        /// Dataverse.
        /// </summary>
        private void ApplyBatch(List<RoleItem> batch)
        {
            if (batch.Count == 0) return;
            _refused.Clear();
            Send(batch, mayUseOwnCopy: Add && _plan.Mode == ModernizedBuStatus.Unknown);
            if (_refused.Count > 0) AddOwnCopies();
        }

        /// <param name="mayUseOwnCopy">
        /// Puts roles that are refused because of their business unit into <see cref="_refused"/>, instead of
        /// failing them.
        /// </param>
        private void Send(List<RoleItem> batch, bool mayUseOwnCopy)
        {
            if (TryApply(batch, out var refusal)) return;
            if (batch.Count > 1 && !refusal.ConcernsTarget && !refusal.IsThrottled)
            {
                foreach (var role in batch)
                    if (_open.Contains(role)) Send(new List<RoleItem> { role }, mayUseOwnCopy);
                return;
            }

            if (mayUseOwnCopy && refusal.IsWrongBusinessUnit)
            {
                _refused.Add(batch.Single(), refusal.Message);
                return;
            }
            foreach (var role in refusal.ConcernsTarget ? _open.ToList() : batch)
                Fail(role, refusal.Message);
            if (refusal.ConcernsTarget) _refused.Clear();
        }

        private void AddOwnCopies()
        {
            var sharing = new List<KeyValuePair<RoleItem, RoleItem>>();
            var toSend = new List<RoleItem>();
            foreach (var role in _refused.Keys)
            {
                var ownCopy = _plan.CopyIn(role, _target.BusinessUnitId);
                if (ownCopy == null)
                {
                    Fail(role, _refused[role] + " There is no copy of it in the target's own business unit.");
                    continue;
                }
                if (_refused.Keys.Any(r => r.Id == ownCopy.Id))
                {
                    Fail(role, _refused[role]);
                    continue;
                }
                var confirmed = _open.FirstOrDefault(r => r.Id == ownCopy.Id) ?? toSend.FirstOrDefault(r => Sent(r).Id == ownCopy.Id);
                if (_existing.Contains(ownCopy.Id) || confirmed != null)
                {
                    sharing.Add(new KeyValuePair<RoleItem, RoleItem>(role, ownCopy));
                    if (confirmed != null && !toSend.Contains(confirmed)) toSend.Add(confirmed);
                    continue;
                }
                _instead[role] = ownCopy;
                toSend.Add(role);
            }

            if (toSend.Count > 0) Send(toSend, mayUseOwnCopy: false);

            foreach (var pair in sharing.Where(p => _open.Contains(p.Key)))
            {
                if (_existing.Contains(pair.Value.Id))
                {
                    _log.Covered++;
                    _replaced.Add($"{pair.Value.DisplayName} instead of {pair.Key.DisplayName}");
                    _log.Replaced.Add((_target.Id, pair.Key));
                    _open.Remove(pair.Key);
                }
                else
                {
                    Fail(pair.Key, _refused[pair.Key]);
                }
            }
        }

        /// <summary>
        /// One platform call. A fault sent by Dataverse means it refused, and the call as a whole did nothing.
        /// After any other error the change may be saved, or still be on its way.
        /// </summary>
        private bool TryApply(List<RoleItem> roles, out Refusal refusal)
        {
            StopIfAsked();
            refusal = null;
            string error;
            try
            {
                _service.AssociateOrDisassociate(_target, roles.Select(r => Sent(r).ToRef()), Add);
                roles.ForEach(Changed);
                return true;
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                refusal = new Refusal(ex);
                _anyRefusal = true;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            try
            {
                var now = _existing = _service.GetExistingRoleIds(_target);
                foreach (var role in roles.Where(r => now.Contains(Sent(r).Id) == Add).ToList())
                    Changed(role);
            }
            catch (Exception)
            {
            }

            var left = roles.Where(_open.Contains).ToList();
            if (left.Count > 0) throw new OutcomeUnknownException(error, left);
            return true;
        }

        private List<RoleItem> FindThoseThatAreThere()
        {
            var there = new List<RoleItem>();
            if (!Add || (_failures.Count == 0 && !_anyRefusal)) return there;
            HashSet<Guid> now;
            try
            {
                now = _existing = _service.GetExistingRoleIds(_target);
            }
            catch (Exception)
            {
                return there;
            }
            foreach (var role in _failures.Select(f => f.Value).Concat(_open).Where(r => now.Contains(Sent(r).Id)))
            {
                there.Add(role);
                _log.Covered++;
                _log.FoundThere.Add($"{_target.Name}: {Describe(role)}");
            }
            return there;
        }

        private void StopIfAsked()
        {
            if (_stop()) throw new StoppedException();
        }

        /// <summary>The copy that is sent for a confirmed role.</summary>
        private RoleItem Sent(RoleItem role) => _instead.TryGetValue(role, out var other) ? other : role;

        private string Describe(RoleItem role) =>
            _instead.TryGetValue(role, out var other) ? $"{other.DisplayName} instead of {role.DisplayName}" : role.DisplayName;

        private void Changed(RoleItem role)
        {
            _log.Changed++;
            _log.Done.Add(AssignmentPlan.Line(_target, Sent(role), Add));
            if (_instead.ContainsKey(role))
            {
                _replaced.Add(Describe(role));
                _log.Replaced.Add((_target.Id, role));
            }
            _open.Remove(role);
            if (Add) _existing.Add(Sent(role).Id);
            else _existing.Remove(role.Id);
        }

        private void Fail(RoleItem role, string error)
        {
            _failures.Add(new KeyValuePair<string, RoleItem>(error, role));
            _open.Remove(role);
        }

        private void AlreadyDone(RoleItem role) =>
            (Add ? _log.AlreadyPresent : _log.NotPresent).Add($"{_target.Name} <- {role.DisplayName}");

        private void NoCopy(RoleItem role) =>
            _log.NoRoleInBu.Add($"{_target.Name} ({_target.BusinessUnitName}) <- {role.Name}");

        private static string Names(IEnumerable<string> roles) => string.Join(", ", roles);

        private static string Explain(string error) =>
            error.IndexOf("prvAssignRole", StringComparison.OrdinalIgnoreCase) >= 0
                ? "You may not assign or remove roles here (missing privilege prvAssignRole). Dataverse says: " + error
                : error;

        private sealed class Refusal
        {
            private const int UserInWrongBusiness = unchecked((int)0x80041409);
            private const int TeamInWrongBusiness = unchecked((int)0x8004140D);
            private const int CannotAssignRolesOrProfilesToAccessTeam = unchecked((int)0x80048331);
            private const int CannotAssignRolesToSupportUser = unchecked((int)0x80041D51);
            private const int TooMuchExecutionTime = unchecked((int)0x80072321);
            private const int TooManyRequests = unchecked((int)0x80072322);
            private const int TooManyConcurrentRequests = unchecked((int)0x80072326);

            private readonly int _code;

            public Refusal(FaultException<OrganizationServiceFault> fault)
            {
                Message = fault.Message;
                _code = fault.Detail?.ErrorCode ?? 0;
            }

            public string Message { get; }

            public bool IsWrongBusinessUnit => _code == UserInWrongBusiness || _code == TeamInWrongBusiness;

            public bool ConcernsTarget => _code == CannotAssignRolesOrProfilesToAccessTeam || _code == CannotAssignRolesToSupportUser;

            public bool IsThrottled => _code == TooMuchExecutionTime || _code == TooManyRequests || _code == TooManyConcurrentRequests;
        }

        private sealed class StoppedException : Exception
        {
        }

        private sealed class OutcomeUnknownException : Exception
        {
            public OutcomeUnknownException(string error, List<RoleItem> roles)
                : base("It is not known whether this change was saved: " + error) => Roles = roles;

            public List<RoleItem> Roles { get; }
        }
    }
}
