using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace BuMatrixSecurityRoleAssigner.Core
{
    /// <summary>
    /// Carries out one confirmed <see cref="AssignmentPlan"/>. Every confirmed change ends up in exactly
    /// one of the log's counts: changed, failed, not known, not tried, or settled by someone else.
    /// </summary>
    internal sealed class AssignmentRun
    {
        private const int BatchSize = TeamRoleAssignmentService.RoleBatchSize;

        private readonly TeamRoleAssignmentService _service;
        private readonly AssignmentPlan _plan;
        private readonly Action<AssignRemoveProgress> _progress;
        private readonly Func<bool> _stop;
        private readonly OperationLog _log;

        private readonly int _totalUnits;
        private int _unitsDone;
        private int _targetsDone;
        private int _lastReportedUnits = -BatchSize;   // so the opening report always fires

        // State of the target being worked on.
        private IAssignmentTarget _target;
        private HashSet<Guid> _existing;
        private List<RoleItem> _open;
        private List<KeyValuePair<string, RoleItem>> _failures;

        public AssignmentRun(TeamRoleAssignmentService service, AssignmentPlan plan, Action<AssignRemoveProgress> progress, Func<bool> stop)
        {
            _service = service;
            _plan = plan;
            _progress = progress;
            _stop = stop ?? (() => false);
            _log = new OperationLog { Add = plan.Add, Confirmed = plan.Changes };
            // Counted in role units - see AssignRemoveProgress for why targets alone are too coarse.
            _totalUnits = plan.Targets.Sum(t => t.Roles.Count);
        }

        private bool Add => _plan.Add;

        public OperationLog Execute()
        {
            foreach (var planned in _plan.Targets)
            {
                _target = planned.Target;
                var unitsBefore = _unitsDone;
                // A target boundary always reports, throttle or not. Otherwise 9 teams x 1 role would sit
                // at 0% with no ETA from start to finish.
                Report(force: true);

                Process(planned);

                // Whatever happened, including bailing out early, the target's units are settled now.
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
            _log.Skipped += _plan.Skipped(planned);
            foreach (var skipped in planned.Roles)
            {
                if (skipped.Effect == PlannedEffect.AlreadyDone) AlreadyDone(skipped.Role);
                else if (skipped.Effect == PlannedEffect.NoCopy) NoCopy(skipped.Role);
            }

            _open = planned.Changes.Select(c => c.Role).ToList();
            if (_open.Count == 0) return;
            // Skipped rows need no platform call, but they are work this run accounted for.
            _unitsDone += planned.Roles.Count - _open.Count;

            _failures = new List<KeyValuePair<string, RoleItem>>();
            var changedBefore = _log.Changed;
            var fallbacks = 0;
            try
            {
                StopIfAsked();
                // Read again: the question may have been open for a while.
                _existing = _service.GetExistingRoleIds(_target);
                foreach (var role in _open.Where(r => _existing.Contains(r.Id) == Add).ToList())
                {
                    Settled(role, role);
                }

                var rows = _open.ToList();
                for (var start = 0; start < rows.Count; start += BatchSize)
                {
                    var batch = rows.Skip(start).Take(BatchSize).ToList();
                    // An earlier batch's fallback may have written a role of this one.
                    var left = batch.Where(_open.Contains).ToList();
                    if (left.Count > 0) fallbacks += ApplyBatch(left);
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
                _log.NotKnown.Add($"{_target.Name}: {Names(ex.Roles)}. {ex.Message}");
                _open.RemoveAll(ex.Roles.Contains);
            }
            catch (Exception ex)
            {
                foreach (var role in _open.ToList())
                    Fail(role, $"could not read existing roles ({ex.Message})");
            }

            // One line per target and reason: a target that can't hold roles fails all its batches alike.
            foreach (var reason in _failures.GroupBy(f => f.Key, f => f.Value))
                _log.Errors.Add($"{_target.Name}: {Names(reason)}. {Explain(reason.Key)}");
            _log.Failed += _failures.Count;

            if (_open.Count > 0)
            {
                _log.NotTried += _open.Count;
                _log.LeftAlone.Add($"{_target.Name}: {Names(_open)}");
            }
            if (fallbacks > 0)
                _log.ClassicBuDetected.Add($"{_target.Name} ({_target.BusinessUnitName}): matched {fallbacks} role(s) to the target's own business unit.");
            if (Add && _log.Changed > changedBefore && _target is UserItem { IsDisabled: true })
                _log.DisabledUserWarnings.Add(_target.Name);
        }

        /// <summary>
        /// The platform refuses a batch as a whole, so a refusal says nothing about the single role: each
        /// one is then tried alone. Returns how many roles the target's own copy stood in for.
        /// </summary>
        private int ApplyBatch(List<RoleItem> batch)
        {
            if (TryApply(batch, out var batchError)) return 0;

            var fallbacks = 0;
            foreach (var role in batch)
            {
                // Settled by the failed call after all, or by the fallback of a role before it.
                if (!_open.Contains(role)) continue;

                var error = batchError;
                if (batch.Count > 1 && TryApply(new List<RoleItem> { role }, out error)) continue;

                // A refused role of another business unit is how classic business units show when the mode
                // could not be read. A role that is the target's own copy already was refused for another
                // reason, such as a missing privilege.
                var mayFallBack = Add && _plan.Mode == ModernizedBuStatus.Unknown;
                var ownCopy = mayFallBack ? _plan.CopyIn(role, _target.BusinessUnitId) : null;
                if (mayFallBack && ownCopy == null) NoCopy(role);
                if (ownCopy == null || ownCopy.Id == role.Id)
                {
                    Fail(role, error);
                    continue;
                }

                // The own copy takes the place of the confirmed one from here on.
                if (_existing.Contains(ownCopy.Id))
                {
                    Settled(role, ownCopy);
                    continue;
                }
                var planned = _open.FirstOrDefault(r => r.Id == ownCopy.Id);
                if (planned == null) _open[_open.IndexOf(role)] = planned = ownCopy;
                if (TryApply(new List<RoleItem> { planned }, out error))
                {
                    fallbacks++;
                    if (_open.Contains(role)) Settled(role, ownCopy);
                }
                else
                {
                    Fail(_open.Contains(role) ? role : planned, error);
                }
            }
            return fallbacks;
        }

        /// <summary>
        /// One platform call. A fault sent by Dataverse means it refused, and the call as a whole did
        /// nothing. Any other error, such as a timeout, only says that the answer got lost: the change
        /// may be saved, or still be on its way, so it counts only once the target's roles show it.
        /// </summary>
        private bool TryApply(List<RoleItem> roles, out string error)
        {
            StopIfAsked();
            bool refused;
            try
            {
                _service.AssociateOrDisassociate(_target, roles.Select(r => r.ToRef()), Add);
                roles.ForEach(Changed);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                refused = ex is FaultException<OrganizationServiceFault>;
            }

            HashSet<Guid> now;
            try
            {
                now = _service.GetExistingRoleIds(_target);
            }
            catch (Exception)
            {
                if (refused) return false;
                throw new OutcomeUnknownException(error, roles);
            }

            // Reads leave out what the caller may not see, so after a refusal a missing role is no
            // proof that it is gone.
            if (refused && !Add) return false;

            _existing = now;
            foreach (var role in roles.Where(r => now.Contains(r.Id) == Add))
            {
                if (refused) Settled(role, role);
                else Changed(role);
            }

            var left = roles.Where(_open.Contains).ToList();
            if (left.Count == 0) return true;
            // Trying again now could add a second copy next to one that is saved late.
            if (!refused) throw new OutcomeUnknownException(error, left);
            return false;
        }

        private void StopIfAsked()
        {
            if (_stop()) throw new StoppedException();
        }

        private void Changed(RoleItem role)
        {
            _log.Changed++;
            _log.Done.Add(AssignmentPlan.Line(_target, role, Add));
            _open.Remove(role);
            if (Add) _existing.Add(role.Id);
            else _existing.Remove(role.Id);
        }

        private void Fail(RoleItem role, string error)
        {
            _failures.Add(new KeyValuePair<string, RoleItem>(error, role));
            _open.Remove(role);
        }

        /// <summary>A confirmed change that turned out to be there already, as itself or as another copy.</summary>
        private void Settled(RoleItem confirmed, RoleItem existing)
        {
            _log.Skipped++;
            AlreadyDone(existing);
            _open.Remove(confirmed);
        }

        private void AlreadyDone(RoleItem role) =>
            (Add ? _log.AlreadyPresent : _log.NotPresent).Add($"{_target.Name} <- {role.DisplayName}");

        private void NoCopy(RoleItem role) =>
            _log.NoRoleInBu.Add($"{_target.Name} ({_target.BusinessUnitName}) <- {role.Name}");

        private static string Names(IEnumerable<RoleItem> roles) => string.Join(", ", roles.Select(r => r.DisplayName));

        private static string Explain(string error) =>
            error.IndexOf("prvAssignRole", StringComparison.OrdinalIgnoreCase) >= 0
                ? "You may not assign or remove roles here (missing privilege prvAssignRole). Dataverse says: " + error
                : error;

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
