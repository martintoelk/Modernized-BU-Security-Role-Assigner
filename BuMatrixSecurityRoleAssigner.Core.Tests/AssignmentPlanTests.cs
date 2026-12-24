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
            Assert.Contains("1 already assigned", plan.Details("team"));
            Assert.Contains("Team B + Sales (Root)", plan.Details("team"));
            Assert.DoesNotContain("Team A + Sales (Root)", plan.Details("team"));
            Assert.Empty(_fake.AssociateBatchSizes);
        }

        [Fact]
        public void Remove_CopiesNobodyChecked_AreCountedAndMarked()
        {
            _fake.SeedTeamRole(_team, _sales);
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, allCopies: true, roles: _sales);

            Assert.Equal(2, plan.Changes);
            Assert.Contains("1 copy", Assert.Single(plan.Warnings("team")));
            var marked = plan.Details("team").Split('\n').Where(l => l.Contains("(not checked)"));
            Assert.Contains("Sales (Child)", Assert.Single(marked));
            // Team B: only the checked copy counts, not the one it doesn't have either.
            Assert.Contains("Skipped: 1 not assigned", plan.Details("team"));
            Assert.Contains("Skipped: 1 not assigned", _sut.Apply(plan).Summary());
        }

        [Fact]
        public void Classic_ARowStandsForEveryCopy_SoNoneIsUnchecked()
        {
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, mode: ModernizedBuStatus.No, roles: _sales);

            Assert.Equal(1, plan.Changes);
            Assert.Empty(plan.Warnings("team"));
            Assert.Contains("Skipped: 1 not assigned", plan.Details("team"));
        }

        [Fact]
        public void HiddenRowsAndDisabledUsers_AreMentioned()
        {
            _fake.SeedUser(Guid.NewGuid(), "Kim", Root, "Root", isDisabled: true);
            var all = _sut.RetrieveRoles();

            var users = _sut.RetrieveUsers();
            var roles = all.Where(r => r.Id == _sales).ToList();
            var plan = _sut.Plan(users, roles, all, add: true, mode: ModernizedBuStatus.Yes);

            Assert.Contains("disabled", Assert.Single(plan.Warnings("team")));
            Assert.Contains("2 checked rows are hidden", plan.Details("user", users.Concat<object>(roles).ToList()));
        }

        [Fact]
        public void HiddenRows_ThatNeedNoChange_AreNotCalledIncluded()
        {
            _fake.SeedTeamRole(_team, _sales);
            _fake.SeedTeamRole(_team, _salesChild);
            _fake.SeedTeamRole(_team, _support);
            var teams = _sut.RetrieveTeams();
            var roles = _sut.RetrieveRoles();
            string Hidden(AssignmentPlan plan, params Guid[] ids) =>
                plan.Details("team", teams.Where(t => ids.Contains(t.Id)).Concat<object>(roles.Where(r => ids.Contains(r.Id))).ToList());

            // Team A has everything already, so only Team B and the roles take part.
            var add = Plan(true, roles: new[] { _sales, _support });
            Assert.Contains("3 checked rows are hidden by the search and included", Hidden(add, _team, _otherTeam, _sales, _support));
            Assert.DoesNotContain("hidden", Hidden(add, _team));
            // Only a copy that nobody checked is removed for the row "Sales (Root)" of Team B.
            _fake.SeedTeamRole(_otherTeam, _salesChild);
            var widened = _sut.Plan(teams.Where(t => t.Id == _otherTeam).ToList(), roles.Where(r => r.Id == _sales || r.Id == _support).ToList(), roles, false, true, ModernizedBuStatus.Yes);
            Assert.Contains("1 checked row is hidden", Hidden(widened, _sales, _support));
            // Classic: the row stands for the child copy.
            Assert.Contains("1 checked row is hidden", Hidden(Plan(true, mode: ModernizedBuStatus.No, roles: _support), _support));
            Assert.Contains("1 checked row is hidden", Hidden(Plan(false, mode: ModernizedBuStatus.No, roles: _sales), _sales));
        }

        [Fact]
        public void RolesThatCouldNotBeRead_AreNotCalledNothingToChange()
        {
            var plan = Plan(true, roles: _sales);
            _fake.SeedTeamRole(_team, _sales);
            _fake.SeedTeamRole(_otherTeam, _sales);
            Assert.Equal(("Nothing to change", "There is nothing to add."), (Plan(true, roles: _sales).NothingTitle, Plan(true, roles: _sales).NothingHeadline("team")));

            var roles = _sut.RetrieveRoles();
            var teams = _sut.RetrieveTeams();
            AssignmentPlan Unreadable(int from)
            {
                var reads = 0;
                _fake.RetrieveMultipleFaultPredicate = q => ++reads >= from;
                return _sut.Plan(teams, roles.Where(r => r.Id == _sales).ToList(), roles, add: true, mode: ModernizedBuStatus.Yes);
            }

            var none = Unreadable(from: 1);
            Assert.Equal("Could not read the current roles", none.NothingTitle);
            Assert.Equal("Nothing was changed. The current roles of 2 teams could not be read.", none.NothingHeadline("team"));
            var some = Unreadable(from: 2);
            Assert.Equal("Could not read all current roles", some.NothingTitle);
            Assert.Equal("Nothing was changed. The current roles of 1 of 2 teams could not be read, and there is nothing to add to the rest.", some.NothingHeadline("team"));
        }

        [Fact]
        public void ATargetThatCouldNotBeRead_IsAWarningBesideTheChanges()
        {
            var teams = _sut.RetrieveTeams();
            var roles = _sut.RetrieveRoles();
            var reads = 0;
            _fake.RetrieveMultipleFaultPredicate = q => ++reads == 2;

            var plan = _sut.Plan(teams, roles.Where(r => r.Id == _sales).ToList(), roles, add: true, mode: ModernizedBuStatus.Yes);

            Assert.Equal(1, plan.Changes);
            Assert.Equal("1 team is skipped, because its current roles could not be read.", Assert.Single(plan.Warnings("team")));
        }

        [Theory]
        [InlineData(ModernizedBuStatus.Yes, true, true)]
        [InlineData(ModernizedBuStatus.No, false, true)]
        [InlineData(ModernizedBuStatus.Yes, false, false)]
        public void Remove_ACopyThatIsNewerThanTheList_IsMentioned(ModernizedBuStatus mode, bool allCopies, bool mentioned)
        {
            _fake.SeedTeamRole(_team, _sales);
            var roles = _sut.RetrieveRoles();
            // A business unit that was created after the list was loaded.
            _fake.SeedTeamRole(_team, _fake.SeedRole(Guid.NewGuid(), "Sales", Guid.NewGuid(), "New", _sales).Id);
            var picked = roles.Where(r => r.Id == _sales).ToList();

            var plan = _sut.Plan(_sut.RetrieveTeams(), picked, roles, false, allCopies, mode);

            Assert.Equal(mentioned, plan.Warnings("team").Any(w => w.Contains("not in the loaded list") && w.Contains("Team A") && !w.Contains("Team B")));
            Assert.Equal(1, plan.Changes);
            // Also where that is the only copy left.
            _sut.Apply(plan);
            var again = _sut.Plan(_sut.RetrieveTeams(), picked, roles, false, allCopies, mode);
            Assert.Equal(0, again.Changes);
            Assert.Equal(mentioned, again.Details("team").Contains("not in the loaded list"));
        }

        [Fact]
        public void Classic_Remove_OfSeveralCopies_IsAWarning()
        {
            _fake.SeedTeamRole(_team, _sales);
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, mode: ModernizedBuStatus.No, roles: _sales);

            Assert.Equal(2, plan.Changes);
            Assert.Contains("every business-unit copy", Assert.Single(plan.Warnings("team")));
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

        private const int WrongBusinessUnit = unchecked((int)0x8004140D), Throttled = unchecked((int)0x80072322),
            AccessTeam = unchecked((int)0x80048331), DuplicateRecord = unchecked((int)0x80040237), SqlTimeout = unchecked((int)0x80044151);

        private void Refuse(int code, params Guid[] roles)
        {
            _fake.RefusalCode = code;
            _fake.FaultPredicate = (entityName, entityId, relationship, related) => roles.Length == 0 || related.Any(r => roles.Contains(r.Id));
        }

        [Theory]
        [InlineData(Throttled)]
        [InlineData(SqlTimeout)]
        [InlineData(0)]
        public void Unknown_ARefusalForAnotherReason_NeverAddsAnotherCopy(int code)
        {
            Refuse(code, _sales);

            var log = _sut.Apply(Plan(true, mode: ModernizedBuStatus.Unknown, roles: _sales));

            Assert.Empty(_sut.GetTeamRoleIds(_team));
            Assert.Empty(log.ClassicBuDetected);
            Assert.Equal(2, log.Failed);
        }

        [Fact]
        public void Unknown_ACopyThatWasAddedInstead_IsNamed_EvenIfALaterAnswerGetsLost()
        {
            var supportChild = _fake.SeedRole(Guid.NewGuid(), "Support", Child, "Child", _support).Id;
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == supportChild) ? throw new TimeoutException() : related.Any(r => r.Id == _sales || r.Id == _support);
            var all = _sut.RetrieveRoles();
            // Eleven roles, so that Support comes in a second batch.
            var roles = all.Where(r => r.Id == _sales).Concat(Enumerable.Range(0, 9).Select(i =>
                    { var id = _fake.SeedRole(Guid.NewGuid(), "R" + i, Child, "Child").Id; return _sut.RetrieveRoles().Single(r => r.Id == id); }))
                .Concat(all.Where(r => r.Id == _support)).ToList();

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(), roles, _sut.RetrieveRoles(), add: true));

            Assert.Contains("Sales (Child) instead of Sales (Root)", Assert.Single(log.ClassicBuDetected));
            Assert.Contains("Support (Child) instead of Support (Root)", Assert.Single(log.NotKnown));
            Assert.Equal(1, log.Unknown);
        }

        [Fact]
        public void Unknown_ARefusedRole_IsNotCalledNotTried_WhenTheNextAnswerGetsLost()
        {
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Count == 1 && related[0].Id == _support ? throw new TimeoutException() : true;

            var log = _sut.Apply(Plan(true, mode: ModernizedBuStatus.Unknown, roles: new[] { _sales, _support }));

            Assert.Equal(0, log.NotTried);
            Assert.Equal(2, log.Unknown);
            Assert.Equal(2, log.Failed);
        }

        [Fact]
        public void Unknown_BothCopiesChecked_TheRefusedOneIsCoveredByTheOther()
        {
            Refuse(WrongBusinessUnit, _sales);

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles().Where(r => r.Id == _sales || r.Id == _salesChild).ToList(), _sut.RetrieveRoles(), add: true));

            Assert.Equal((1, 1, 0, 0), (log.Changed, log.Covered, log.Skipped, log.Failed));
            Assert.Single(log.ClassicBuDetected);
        }

        [Fact]
        public void Unknown_TheTargetRefusesTheOwnCopyToo_EachRoleFailsOnce()
        {
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
            {
                _fake.RefusalCode = related.Any(r => r.Id == _salesChild) ? AccessTeam : WrongBusinessUnit;
                return true;
            };
            var other = _fake.SeedRole(Guid.NewGuid(), "Sales", Guid.NewGuid(), "Other", _sales).Id;

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles().Where(r => r.Id == _sales || r.Id == other).ToList(), _sut.RetrieveRoles(), add: true));

            Assert.Equal((2, 2), (log.Confirmed, log.Failed));
        }

        [Fact]
        public void Unknown_AnOwnCopyThatWasRefused_IsNotAskedForAgain()
        {
            Refuse(WrongBusinessUnit);

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles().Where(r => r.Id == _sales || r.Id == _salesChild).ToList(), _sut.RetrieveRoles(), add: true));

            Assert.Equal(new[] { 2, 1, 1 }, _fake.AssociateBatchSizes);
            Assert.Equal(2, log.Failed);
        }

        [Fact]
        public void Unknown_RolesRefusedInTwoBatches_FailOnceEach()
        {
            for (var i = 0; i < 12; i++) _fake.SeedRole(Guid.NewGuid(), "Other " + i, Root, "Root");
            Refuse(WrongBusinessUnit);
            var all = _sut.RetrieveRoles();

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                all.Where(r => r.Name.StartsWith("Other")).ToList(), all, add: true));

            Assert.Equal(12, log.Failed);
        }

        [Fact]
        public void DisabledUser_IsNotMentionedIfTheRoleWasRefused()
        {
            _fake.SeedUser(Guid.NewGuid(), "Kim", Root, "Root", isDisabled: true);
            Refuse(WrongBusinessUnit);
            var all = _sut.RetrieveRoles();

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveUsers(), all.Where(r => r.Id == _sales).ToList(), all, add: true, mode: ModernizedBuStatus.Yes));

            Assert.Equal(1, log.Failed);
            Assert.Empty(log.DisabledUserWarnings);
        }

        [Fact]
        public void SavedBeforeTheClientsOwnRetry_IsFoundThere_NotLost()
        {
            _fake.RefusalCode = DuplicateRecord;
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
            {
                foreach (var role in related) if (!_sut.GetTeamRoleIds(entityId).Contains(role.Id)) _fake.SeedTeamRole(entityId, role.Id);
                return true;
            };

            var log = _sut.Apply(Plan(true, roles: new[] { _sales, _support }));

            Assert.Equal((0, 4, 0), (log.Changed, log.Covered, log.Failed));
            Assert.Equal("Finished", log.Title);
            Assert.Contains("from this run or from someone else: 4", log.Summary());
        }

        [Fact]
        public void SavedBeforeTheClientsOwnRetry_AndThenStopped_IsNotCalledNotTried()
        {
            _fake.RefusalCode = DuplicateRecord;
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
            {
                foreach (var role in related) _fake.SeedTeamRole(entityId, role.Id);
                return true;
            };

            var log = _sut.Apply(Plan(true, roles: new[] { _sales, _support }), stop: () => _fake.AssociateBatchSizes.Count == 1);

            // Team A has both roles now. Nothing was sent for Team B.
            Assert.Equal((0, 2, 2), (log.Changed, log.Covered, log.NotTried));
            Assert.Contains("Team B", Assert.Single(log.LeftAlone));
        }

        [Fact]
        public void ATargetThatIsRefusedHalfway_FailsEachRoleOnce_AndIsNotAskedAgain()
        {
            var calls = 0;
            _fake.FaultPredicate = (entityName, entityId, relationship, related) =>
            {
                _fake.RefusalCode = ++calls == 1 ? 0 : AccessTeam;
                return true;
            };

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles(), _sut.RetrieveRoles(), add: true, mode: ModernizedBuStatus.Yes));

            Assert.Equal((3, 3), (log.Confirmed, log.Failed));
            Assert.Equal(new[] { 3, 1 }, _fake.AssociateBatchSizes);
        }

        [Fact]
        public void ATargetThatCannotHoldRoles_IsAskedOnce()
        {
            for (var i = 0; i < 30; i++) _fake.SeedRole(Guid.NewGuid(), "R" + i, Root, "Root");
            Refuse(AccessTeam);

            var log = _sut.Apply(Plan(true, roles: _sut.RetrieveRoles().Select(r => r.Id).ToArray()));

            Assert.Equal(new[] { 10, 10 }, _fake.AssociateBatchSizes);   // two teams
            Assert.Equal(66, log.Failed);
        }

        [Fact]
        public void Throttled_IsNotAskedAgainForEachRole()
        {
            Refuse(Throttled);
            Assert.Equal(4, _sut.Apply(Plan(true, roles: new[] { _sales, _support })).Failed);
            Assert.Equal(new[] { 2, 2 }, _fake.AssociateBatchSizes);
        }

        [Fact]
        public void Classic_OwnCopiesOfOneBatch_AreAddedTogether()
        {
            var picked = new List<Guid>();
            for (var i = 0; i < 10; i++)
            {
                picked.Add(_fake.SeedRole(Guid.NewGuid(), "R" + i, Root, "Root").Id);
                _fake.SeedRole(Guid.NewGuid(), "R" + i, Child, "Child", picked[i]);
            }
            Refuse(WrongBusinessUnit, picked.ToArray());
            var all = _sut.RetrieveRoles();

            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(), all.Where(r => picked.Contains(r.Id)).ToList(), all, add: true));

            Assert.Equal(10, log.Changed);
            Assert.Equal(new[] { 10 }.Concat(Enumerable.Repeat(1, 10)).Concat(new[] { 10 }), _fake.AssociateBatchSizes);
        }

        [Fact]
        public void Classic_Add_WithoutACopyInTheBusinessUnit_IsSaid_AndNothingIsAdded()
        {
            Refuse(WrongBusinessUnit, _support);

            var log = _sut.Apply(Plan(true, mode: ModernizedBuStatus.No, roles: _support));

            // Team A has no copy. Team B's own copy is refused, and that isn't swapped for anything.
            Assert.Contains("Team A", Assert.Single(log.NoRoleInBu));
            Assert.Contains("Team B", Assert.Single(log.Errors));
            Assert.Equal((0, 1), (log.Changed, log.Failed));
        }

        [Fact]
        public void Classic_Remove_WithManyBusinessUnits_MentionsEachCheckedRowOnce()
        {
            for (var i = 0; i < 50; i++) _fake.SeedRole(Guid.NewGuid(), "Sales", Guid.NewGuid(), "BU" + i, _sales);
            _fake.SeedTeamRole(_team, _salesChild);

            var plan = Plan(false, mode: ModernizedBuStatus.No, roles: _sales);
            var log = _sut.Apply(plan);

            Assert.Equal(2, plan.Targets.Sum(t => t.Roles.Count));
            Assert.Equal((1, 1), (log.Changed, log.Skipped));
        }

        [Fact]
        public void Refused_AndTheLookAfterwardsFailsToo_StaysRefused()
        {
            _fake.FaultPredicate = (entityName, entityId, relationship, related) => { _fake.RetrieveMultipleFaultPredicate = q => true; return true; };
            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles().Where(r => r.Id == _support).ToList(), _sut.RetrieveRoles(), add: true, mode: ModernizedBuStatus.Yes));
            Assert.Equal((1, 0), (log.Failed, log.Unknown));
        }

        [Fact]
        public void AnswerLost_AndTheLookAfterwardsFailsToo_IsNotKnown()
        {
            _fake.FaultPredicate = (entityName, entityId, relationship, related) => { _fake.RetrieveMultipleFaultPredicate = q => true; throw new TimeoutException(); };
            var log = _sut.Apply(_sut.Plan(_sut.RetrieveTeams().Where(t => t.Id == _team).ToList(),
                _sut.RetrieveRoles().Where(r => r.Id == _support).ToList(), _sut.RetrieveRoles(), add: true, mode: ModernizedBuStatus.Yes));
            Assert.Equal((0, 1), (log.Failed, log.Unknown));
        }

        [Fact]
        public void DisabledUser_IsOnlyMentionedIfGivenARole()
        {
            var user = _fake.SeedUser(Guid.NewGuid(), "Kim", Root, "Root", isDisabled: true).Id;
            _fake.SeedUserRole(user, _sales);
            var all = _sut.RetrieveRoles();
            Assert.Empty(_sut.Apply(_sut.Plan(_sut.RetrieveUsers(), all.Where(r => r.Id == _sales).ToList(), all, add: true)).DisabledUserWarnings);
            Assert.Single(_sut.Apply(_sut.Plan(_sut.RetrieveUsers(), all.Where(r => r.Id == _support).ToList(), all, add: true)).DisabledUserWarnings);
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
            for (var code = 0; code < 8 * 8 * 8 * 8; code++)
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
                    var answer = rest % 8;
                    rest /= 8;
                    fake.RefusalCode = answer == 5 ? 0 : answer == 6 ? AccessTeam : answer == 7 ? DuplicateRecord : WrongBusinessUnit;
                    // Saved, and then refused because the client sent it again.
                    if (answer == 7) foreach (var role in related) if (add && !sut.GetTeamRoleIds(entityId).Contains(role.Id)) fake.SeedTeamRole(entityId, role.Id);
                    // A role that is there is of an allowed business unit, so it can't be refused for that.
                    if (answer == 1 && add && related.Count == 1 && sut.GetTeamRoleIds(entityId).Contains(related[0].Id)) fake.RefusalCode = DuplicateRecord;
                    if (answer == 1 || answer >= 5) return true;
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
                Assert.Equal(log.Confirmed, log.Changed + log.Failed + log.Unknown + log.NotTried + log.Covered + settled);
                Assert.Equal(log.Changed, log.Done.Count);
                // Every assignment that is there now is in the summary, and the other way round. A copy that was refused
                // and then sent for another row stands in both lists.
                var named = log.Done.Select(l => l.Replace(" + ", ": ")).Concat(log.FoundThere.Select(l => l.Split(new[] { " instead of " }, StringSplitOptions.None)[0]));
                Assert.Equal(named.Distinct().Count(), Math.Abs(teams.Sum(t => sut.GetTeamRoleIds(t).Count) - before));
                titles.Add(log.Title);
            }
            Assert.Equal(4, titles.Count);
        }
    }
}
