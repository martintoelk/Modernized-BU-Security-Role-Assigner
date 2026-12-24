using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class AssignmentPlanTests
    {
        private static readonly Guid Root = Guid.NewGuid(), Child = Guid.NewGuid();

        private readonly FakeOrganizationService _fake = new FakeOrganizationService();
        private readonly TeamRoleAssignmentService _sut;
        private readonly Guid _team, _otherTeam, _sales, _salesChild, _support;

        public AssignmentPlanTests()
        {
            _team = _fake.SeedTeam(Guid.NewGuid(), "Team A", Child, "Child", "Owner").Id;
            _otherTeam = _fake.SeedTeam(Guid.NewGuid(), "Team B", Root, "Root", "Owner").Id;
            _sales = _fake.SeedRole(Guid.NewGuid(), "Sales", Root, "Root").Id;
            _salesChild = _fake.SeedRole(Guid.NewGuid(), "Sales", Child, "Child", _sales).Id;
            _support = _fake.SeedRole(Guid.NewGuid(), "Support", Root, "Root").Id;
            _sut = new TeamRoleAssignmentService(_fake);
        }

        private AssignmentPlan Plan(bool add, bool allCopies = false, ModernizedBuStatus mode = ModernizedBuStatus.Yes, params Guid[] roles)
        {
            var all = _sut.RetrieveRoles();
            return _sut.Plan(_sut.RetrieveTeams().OrderBy(t => t.Name).ToList(), all.Where(r => roles.Contains(r.Id)).ToList(), all, add, allCopies, mode);
        }

        [Fact]
        public void Plan_ChangesNothing_AndCountsOnlyRealChanges()
        {
            _fake.SeedTeamRole(_team, _sales);

            var plan = Plan(true, roles: new[] { _sales, _support });

            Assert.Equal(3, plan.Changes);
            Assert.Equal("Add 3 role assignments to 2 teams?", plan.Question("team"));
            Assert.Contains("1 already assigned", plan.Details("team", 0));
            Assert.Contains("Team B + Sales (Root)", plan.Details("team", 0));
            Assert.DoesNotContain("Team A + Sales (Root)", plan.Details("team", 0));
            Assert.Empty(_fake.AssociateBatchSizes);
        }

        [Fact]
        public void Remove_CopiesNobodyChecked_AreCountedAndMarked()
        {
            _fake.SeedTeamRole(_team, _sales);
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, allCopies: true, roles: _sales);

            Assert.Equal(2, plan.Changes);
            Assert.Contains("1 copy", Assert.Single(plan.Warnings()));
            var marked = plan.Details("team", 0).Split('\n').Where(l => l.Contains("(not checked)"));
            Assert.Contains("Sales (Child)", Assert.Single(marked));
            // Team B: only the checked copy counts, not the one it doesn't have either.
            Assert.Contains("Skipped: 1 not assigned", plan.Details("team", 0));
            Assert.Contains("Skipped: 1 not assigned", _sut.Apply(plan).Summary());
        }

        [Fact]
        public void Classic_ARowStandsForEveryCopy_SoNoneIsUnchecked()
        {
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, mode: ModernizedBuStatus.No, roles: _sales);

            Assert.Equal(1, plan.Changes);
            Assert.Empty(plan.Warnings());
            Assert.Contains("Skipped: 1 not assigned", plan.Details("team", 0));
        }

        [Fact]
        public void HiddenRowsAndDisabledUsers_AreMentioned()
        {
            _fake.SeedUser(Guid.NewGuid(), "Kim", Root, "Root", isDisabled: true);
            var all = _sut.RetrieveRoles();

            var plan = _sut.Plan(_sut.RetrieveUsers(), all.Where(r => r.Id == _sales).ToList(), all, add: true, mode: ModernizedBuStatus.Yes);

            Assert.Contains("disabled", Assert.Single(plan.Warnings()));
            Assert.Contains("2 checked rows are hidden", plan.Details("user", 2));
        }

        [Fact]
        public void Apply_DoesNothingThatWasNotConfirmed()
        {
            _fake.SeedTeamRole(_team, _sales);
            var plan = Plan(false, allCopies: true, roles: _sales);
            // Appears while the question is open.
            _fake.SeedTeamRole(_team, _salesChild);

            var log = _sut.Apply(plan);

            Assert.Equal(1, log.Changed);
            Assert.Equal(new[] { _salesChild }, _sut.GetTeamRoleIds(_team));
        }

        [Fact]
        public void Apply_SkipsWhatSomebodyElseDidMeanwhile()
        {
            var plan = Plan(true, roles: _support);
            _fake.SeedTeamRole(_team, _support);

            var log = _sut.Apply(plan);

            Assert.Equal(2, log.Confirmed);
            Assert.Equal(1, log.Changed);
            Assert.Single(log.AlreadyPresent);
            Assert.Equal("Finished", log.Title);
        }

        [Fact]
        public void Stop_SendsNothingMore_AndSaysWhatWasNotTried()
        {
            var plan = Plan(true, roles: new[] { _sales, _support });

            var log = _sut.Apply(plan, stop: () => _fake.AssociateBatchSizes.Count == 1);

            Assert.Single(_fake.AssociateBatchSizes);
            Assert.Equal(2, log.Changed);
            Assert.Equal(2, log.NotTried);
            Assert.Equal("Stopped", log.Title);
            Assert.Equal("Added 2 of 4 role assignments.", log.Headline);
            Assert.Contains("Team B: Sales (Root), Support (Root)", Assert.Single(log.LeftAlone));
        }

        [Fact]
        public void Stop_AfterARefusedBatch_DoesNotTryTheRolesAlone()
        {
            _fake.FaultPredicate = (entityName, entityId, relationship, related) => true;

            var log = _sut.Apply(Plan(true, roles: new[] { _sales, _support }), stop: () => _fake.AssociateBatchSizes.Count == 1);

            Assert.Single(_fake.AssociateBatchSizes);
            Assert.Equal(4, log.NotTried);
            Assert.Equal(0, log.Failed);
        }

        [Fact]
        public void Plan_CanBeStopped()
        {
            var roles = _sut.RetrieveRoles();
            Assert.Null(_sut.Plan(_sut.RetrieveTeams(), roles, roles, add: true, stop: () => true));
        }

        [Fact]
        public void Privilege_IsExplainedBeforeTheOriginalText()
        {
            const string text = "Principal user is missing prvAssignRole privilege";
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { Message = text }, text);

            var log = _sut.Apply(Plan(true, roles: _support));

            Assert.All(log.Errors, e => Assert.True(e.IndexOf("You may not", StringComparison.Ordinal) < e.IndexOf("Principal", StringComparison.Ordinal)));
        }

        /// <summary>
        /// Every mix of saved, refused, lost and stopped calls, in every mode: each confirmed change is
        /// reported exactly once, and what is reported as changed is what the team really holds.
        /// </summary>
        [Fact]
        public void EveryConfirmedChange_IsCountedOnce()
        {
            var titles = new HashSet<string>();
            foreach (var mode in new[] { ModernizedBuStatus.Yes, ModernizedBuStatus.No, ModernizedBuStatus.Unknown })
            foreach (var add in new[] { true, false })
            for (var code = 0; code < 5 * 5 * 5 * 5; code++)
            {
                var fake = new FakeOrganizationService();
                var teams = new[] { Root, Child }.Select((bu, i) => fake.SeedTeam(Guid.NewGuid(), "T" + i, bu, "BU" + i, "Owner").Id).ToList();
                var roles = new List<Guid>();
                for (var r = 0; r < 3; r++)
                {
                    var root = fake.SeedRole(Guid.NewGuid(), "R" + r, Root, "BU0").Id;
                    roles.Add(root);
                    if (r < 2) roles.Add(fake.SeedRole(Guid.NewGuid(), "R" + r, Child, "BU1", root).Id);
                }
                if (!add) foreach (var team in teams) foreach (var role in roles) fake.SeedTeamRole(team, role);

                var sut = new TeamRoleAssignmentService(fake);
                var all = sut.RetrieveRoles();
                var plan = sut.Plan(sut.RetrieveTeams(), all, all, add, false, mode);
                var before = teams.Sum(t => sut.GetTeamRoleIds(t).Count);
                var rest = code;
                var stop = false;
                fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                {
                    var answer = rest % 5;
                    rest /= 5;
                    if (answer == 1) return true;
                    if (answer == 2) throw new TimeoutException();
                    if (answer == 3)
                    {
                        foreach (var role in related) if (add) fake.SeedTeamRole(entityId, role.Id);
                        throw new TimeoutException();
                    }
                    if (answer == 4) stop = true;
                    return false;
                };

                var log = sut.Apply(plan, stop: () => stop);

                var settled = (add ? log.AlreadyPresent : log.NotPresent).Count - plan.Targets.SelectMany(t => t.Roles).Count(r => r.Effect == PlannedEffect.AlreadyDone);
                Assert.Equal(log.Confirmed, log.Changed + log.Failed + log.Unknown + log.NotTried + settled);
                Assert.Equal(log.Changed, log.Done.Count);
                Assert.Equal(log.Changed, Math.Abs(teams.Sum(t => sut.GetTeamRoleIds(t).Count) - before));
                titles.Add(log.Title);
            }
            Assert.Equal(4, titles.Count);
        }
    }
}
