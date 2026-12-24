using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using AddonMirror;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public enum Outcome { Saved, Refused, RefusedBecauseOfUnit, LostSaved, LostNotSaved }

    /// <summary>
    /// Every change of one team between four copies of two roles, and for each of them every way it can go. The user can stop
    /// before each call. The Power Platform ToolBox version has the same test (tests/everyRun.test.ts).
    /// </summary>
    public class EveryRunTests
    {
        private static readonly Guid Root = Guid.NewGuid(), Sales = Guid.NewGuid(), Team = Guid.NewGuid();
        private static readonly Guid A = Guid.NewGuid(), ASales = Guid.NewGuid(), B = Guid.NewGuid(), BSales = Guid.NewGuid();
        private static readonly Guid[] Copies = { A, ASales, B, BSales };

        private static readonly Lazy<List<Run>> All = new Lazy<List<Run>>(() => (
            from mode in new[] { ModernizedBuStatus.Yes, ModernizedBuStatus.Unknown }
            from before in Subsets(Copies)
            from wanted in Subsets(Copies)
            from stopAt in new[] { int.MaxValue, 0, 1, 2 }
            from run in Explore(mode, before, wanted, new List<Outcome>(), stopAt)
            select run).ToList());

        private static Guid RootOf(Guid copy) => copy == ASales ? A : copy == BSales ? B : copy;

        private sealed class Run
        {
            private readonly IReadOnlyList<Outcome> _script;
            private readonly int _stopAt;

            public readonly ModernizedBuStatus Mode;
            public readonly HashSet<Guid> Before, Wanted, Now, Shown;
            /// <summary>What the team has had at any moment.</summary>
            public readonly List<HashSet<Guid>> Seen = new List<HashSet<Guid>>();
            public readonly ChangeResult Result;
            public readonly int Calls, Planned;
            /// <summary>What is still a change to review.</summary>
            public readonly List<Change> Open;

            public Run(ModernizedBuStatus mode, HashSet<Guid> before, HashSet<Guid> wanted, IReadOnlyList<Outcome> script, int stopAt)
            {
                (Mode, Before, Wanted, _script, _stopAt) = (mode, before, wanted, script, stopAt);
                var fake = new FakeOrganizationService();
                fake.SeedTeam(Team, "Team", Sales, "Sales", "Owner");
                foreach (var copy in Copies)
                    fake.SeedRole(copy, RootOf(copy) == A ? "A" : "B", copy == RootOf(copy) ? Root : Sales, copy == RootOf(copy) ? "Root" : "Sales", RootOf(copy));
                foreach (var copy in before) fake.SeedTeamRole(Team, copy);

                HashSet<Guid> Holds() => new HashSet<Guid>(new TeamRoleAssignmentService(fake).GetTeamRoleIds(Team));
                Seen.Add(Holds());
                var scripted = new ScriptedService(fake, script, () => Seen.Add(Holds()));
                var service = new TeamRoleAssignmentService(scripted);
                var data = new RoleData(service.RetrieveTeams(), service.RetrieveUsers(), service.RetrieveRoles(), mode, service.RetrieveHeld(), null);
                var draft = new Draft(RoleData.Rules(() => data), data.ToRows());
                foreach (var root in new[] { A, B })
                {
                    var units = wanted.Where(copy => RootOf(copy) == root).Select(copy => (copy == root ? Root : Sales).ToString()).ToArray();
                    draft.Set(Team.ToString(), draft.Wanted(Team.ToString()).With(root.ToString(), units.Length == 0 ? null : units));
                }

                var plan = new ChangePlan(data, draft, draft.Changes(data.Teams));
                Planned = plan.Changes;
                Result = service.Apply(plan, stop: () => scripted.Calls >= stopAt);
                var open = draft.Changes(data.Teams).Where(change => !Result.IsReplaced(change)).ToList();
                data.Update(Result.Held());
                draft.Rebase(data.ToRows(), open);
                Open = draft.Changes(data.Teams).ToList();
                Shown = data.Held.TryGetValue(Team, out var shown) ? shown : new HashSet<Guid>();
                Now = Holds();
                Calls = scripted.Calls;
            }

            public bool IsSmooth => _script.Count == 0 && _stopAt == int.MaxValue;

            private static string Name(IEnumerable<Guid> copies) => string.Join(" ", copies.Select(copy => copy == A ? "A" : copy == ASales ? "ASales" : copy == B ? "B" : "BSales"));

            public override string ToString() => $"{Mode}: {Name(Before)} to {Name(Wanted)}, {string.Join(" ", _script)}, stop at {_stopAt}. Now {Name(Now)}, shown {Name(Shown)}. {Result.Headline}";
        }

        private static IEnumerable<Run> Explore(ModernizedBuStatus mode, HashSet<Guid> before, HashSet<Guid> wanted, List<Outcome> script, int stopAt)
        {
            var run = new Run(mode, before, wanted, script, stopAt);
            yield return run;
            // Every call after the script was saved. From each of them on, it could have gone otherwise.
            for (var at = script.Count; at < run.Calls; at++)
                foreach (var other in new[] { Outcome.Refused, Outcome.RefusedBecauseOfUnit, Outcome.LostSaved, Outcome.LostNotSaved })
                    foreach (var next in Explore(mode, before, wanted, script.Concat(Enumerable.Repeat(Outcome.Saved, at - script.Count)).Concat(new[] { other }).ToList(), stopAt))
                        yield return next;
        }

        private static void Always(Func<Run, bool> rule) => Assert.Null(All.Value.FirstOrDefault(run => !rule(run))?.ToString());

        private static List<HashSet<Guid>> Subsets(params Guid[] ids) =>
            Enumerable.Range(0, 1 << ids.Length).Select(bits => new HashSet<Guid>(ids.Where((_, at) => (bits & (1 << at)) != 0))).ToList();

        [Fact]
        public void ItIsTriedInEveryWay() => Assert.True(All.Value.Count > 10000, All.Value.Count.ToString());

        [Fact]
        public void WithoutTrouble_ItEndsWithExactlyWhatWasWanted() => Always(run => !run.IsSmooth || run.Now.SetEquals(run.Wanted) && run.Open.Count == 0 && run.Result.IsDone);

        [Fact]
        public void ARoleThatStays_IsNeverGone() => Always(run =>
        {
            var staying = run.Before.Select(RootOf).Intersect(run.Wanted.Select(RootOf)).ToList();
            return run.Seen.All(roles => staying.All(root => roles.Any(copy => RootOf(copy) == root)));
        });

        /// <summary>Unless the mode is not known: then the own copy may come instead of one that was refused.</summary>
        [Fact]
        public void NothingChangesThatWasNotAskedFor() => Always(run => Copies.All(copy => run.Before.Contains(copy) == run.Now.Contains(copy) || run.Wanted.Contains(copy) == run.Now.Contains(copy)
            || run.Mode == ModernizedBuStatus.Unknown && (copy == ASales || copy == BSales) && run.Now.Contains(copy) && run.Wanted.Contains(RootOf(copy)) && !run.Now.Contains(RootOf(copy))));

        [Fact]
        public void TheNumbersAddUp() => Always(run => run.Result.Give.Confirmed + run.Result.Take.Confirmed == run.Planned);

        /// <summary>The list shows what is saved. If it doesn't, the result says that something is not known.</summary>
        [Fact]
        public void TheListIsTrue_OrTheResultSaysSo() => Always(run => run.Shown.SetEquals(run.Now) || run.Result.Give.NotKnown.Count + run.Result.Take.NotKnown.Count > 0);

        [Fact]
        public void Done_MeansThatNothingIsOpen() => Always(run => !run.Result.IsDone || run.Open.Count == 0 && run.Shown.SetEquals(run.Now));
    }

    /// <summary>Every write goes as the script says: saved, refused, or without an answer although it was saved or not.</summary>
    internal sealed class ScriptedService : IOrganizationService
    {
        private readonly FakeOrganizationService _inner;
        private readonly IReadOnlyList<Outcome> _script;
        private readonly Action _written;

        public ScriptedService(FakeOrganizationService inner, IReadOnlyList<Outcome> script, Action written)
        {
            _inner = inner;
            _script = script;
            _written = written;
        }

        public int Calls { get; private set; }

        private void Write(Action write)
        {
            var outcome = Calls < _script.Count ? _script[Calls] : Outcome.Saved;
            Calls++;
            if (outcome == Outcome.Refused || outcome == Outcome.RefusedBecauseOfUnit) throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { ErrorCode = outcome == Outcome.Refused ? 1 : unchecked((int)0x8004140D) }, "Refused.");
            if (outcome != Outcome.LostNotSaved) write();
            _written();
            if (outcome != Outcome.Saved) throw new TimeoutException("No answer.");
        }

        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
            Write(() => _inner.Associate(entityName, entityId, relationship, relatedEntities));

        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
            Write(() => _inner.Disassociate(entityName, entityId, relationship, relatedEntities));

        public EntityCollection RetrieveMultiple(QueryBase query) => _inner.RetrieveMultiple(query);
        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => _inner.Retrieve(entityName, id, columnSet);
        public OrganizationResponse Execute(OrganizationRequest request) => _inner.Execute(request);
        public Guid Create(Entity entity) => throw new NotSupportedException();
        public void Update(Entity entity) => throw new NotSupportedException();
        public void Delete(string entityName, Guid id) => throw new NotSupportedException();
    }
}
