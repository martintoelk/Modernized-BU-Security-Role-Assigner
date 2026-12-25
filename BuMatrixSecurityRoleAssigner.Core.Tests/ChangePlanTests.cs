using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;
using Microsoft.Xrm.Sdk;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    /// <summary>From the ticks to what is written, and back to what is still open.</summary>
    public class ChangePlanTests
    {
        private static readonly Guid Contoso = Guid.NewGuid(), Europe = Guid.NewGuid(), Sales = Guid.NewGuid(), Legal = Guid.NewGuid(), Megan = Guid.NewGuid();
        private static readonly Guid Case = Guid.NewGuid(), CaseEurope = Guid.NewGuid(), Reader = Guid.NewGuid(), ReaderEurope = Guid.NewGuid(), OnlyContoso = Guid.NewGuid();

        private readonly FakeOrganizationService _fake = new FakeOrganizationService();
        private readonly TeamRoleAssignmentService _service;
        private RoleData _data;
        private Draft _draft;

        public ChangePlanTests()
        {
            _service = new TeamRoleAssignmentService(_fake);
            _fake.SeedTeam(Sales, "Sales", Europe, "Europe", "Owner");
            _fake.SeedTeam(Legal, "Legal", Contoso, "Contoso", "Owner");
            _fake.SeedUser(Megan, "Megan Bowen", Contoso, "Contoso", isDisabled: true);
            _fake.SeedRole(Case, "Case Escalation", Contoso, "Contoso", Case);
            _fake.SeedRole(CaseEurope, "Case Escalation", Europe, "Europe", Case);
            _fake.SeedRole(Reader, "Reader", Contoso, "Contoso", Reader);
            _fake.SeedRole(ReaderEurope, "Reader", Europe, "Europe", Reader);
            _fake.SeedRole(OnlyContoso, "Only Contoso", Contoso, "Contoso", OnlyContoso);
            for (var i = 0; i < 3; i++) _fake.Seed(new Entity("teammembership", Guid.NewGuid()) { ["teamid"] = Sales });
        }

        private void Load(ModernizedBuStatus mode = ModernizedBuStatus.Yes)
        {
            _data = new RoleData(_service.RetrieveTeams(), _service.RetrieveUsers(), _service.RetrieveRoles(), mode, _service.RetrieveHeld(), _service.RetrieveMemberCounts(), _service.RetrieveSolutions());
            _draft = new Draft(RoleData.Rules(() => _data), _data.ToRows());
        }

        private Item Who(Guid id) => _data.Teams.Concat(_data.Users).Single(item => item.Id == id.ToString());

        private Item Role(Guid id) => _data.Roles.Single(item => item.Id == id.ToString());

        private List<Change> Open => _draft.Changes(_data.Teams.Concat(_data.Users));

        private ChangePlan Plan() => new ChangePlan(_data, _draft, Open);

        /// <summary>What the tool does after a write.</summary>
        private ChangeResult Save(Func<bool> stop = null)
        {
            var result = _service.Apply(Plan(), stop: stop);
            var open = Open.Where(change => !result.IsReplaced(change)).ToList();
            _data.Update(result.Held());
            _draft.Rebase(_data.ToRows(), open);
            return result;
        }

        private HashSet<Guid> Holds(Guid team) => new HashSet<Guid>(_service.GetTeamRoleIds(team));

        private void Move(Guid team, Guid role, Guid from, Guid to)
        {
            _fake.SeedTeamRole(team, from == Contoso ? role : CaseEurope);
            Load();
            _draft.Tick(Who(team), Role(from == Contoso ? role : CaseEurope), false);
            _draft.Tick(Who(team), Role(to == Contoso ? role : CaseEurope), true);
        }

        [Fact]
        public void TheQuestion_SaysWhoGetsAndWhoLosesWhat()
        {
            _fake.SeedTeamRole(Sales, CaseEurope);
            _fake.SeedTeamRole(Sales, ReaderEurope);
            Load();
            _draft.Tick(Who(Sales), Role(CaseEurope), false);
            _draft.Tick(Who(Legal), Role(Case), true);
            _draft.Tick(Who(Megan), Role(Case), true);

            var plan = Plan();

            Assert.Equal(3, plan.Changes);
            Assert.Equal("Give 2 roles and take 1 away?", plan.Title);
            Assert.Equal("3 people can lose access.", plan.Loss);
            Assert.Equal("1 disabled user will get roles too.", Assert.Single(plan.Warnings()));
            var lines = plan.Details().Replace("\r", "").Split('\n');
            Assert.Equal("There is no undo.", lines[0]);
            Assert.Contains("\u2212  Case Escalation   from Europe", lines);
            Assert.Contains("+  Case Escalation   from Contoso", lines);
            Assert.Contains("Sales   Europe, 3 people", lines);
            Assert.Contains("Keeps Reader (Europe)", lines);
            Assert.Contains("Megan Bowen   Contoso, disabled", lines);
        }

        [Fact]
        public void OneRole_IsCalledByItsName()
        {
            Load();
            _draft.Tick(Who(Legal), Role(Case), true);
            Assert.Equal("Give Case Escalation (Contoso) to Legal?", Plan().Title);
            Assert.StartsWith("Nobody loses anything.", Plan().Details());
            Assert.Equal("", Plan().Loss);
        }

        [Fact]
        public void TheQuestion_SaysWhoIsLeftWithoutAnyRole()
        {
            _fake.SeedTeamRole(Sales, CaseEurope);
            Load();
            _draft.Tick(Who(Sales), Role(CaseEurope), false);
            Assert.Equal("3 people can lose access. Sales will have no role left.", Plan().Loss);
            Assert.Contains("!  No role left", Plan().Details());

            // Another one that is not in the loaded list is still a role.
            _fake.SeedTeamRole(Sales, Guid.NewGuid());
            Load();
            _draft.Tick(Who(Sales), Role(CaseEurope), false);
            Assert.Equal("3 people can lose access.", Plan().Loss);
            Assert.DoesNotContain("No role left", Plan().Details());
        }

        private Guid Solution(string name, bool isManaged, bool isVisible, params Guid[] roles)
        {
            var id = Guid.NewGuid();
            _fake.Seed(new Entity("solution", id) { ["uniquename"] = name.Replace(" ", ""), ["friendlyname"] = name, ["ismanaged"] = isManaged, ["isvisible"] = isVisible });
            foreach (var role in roles)
                _fake.Seed(new Entity("solutioncomponent", Guid.NewGuid()) { ["solutionid"] = new EntityReference("solution", id), ["objectid"] = role, ["componenttype"] = new OptionSetValue(20) });
            return id;
        }

        [Fact]
        public void ASolution_HasEveryCopyOfItsRoles()
        {
            var service = Solution("Service", isManaged: true, isVisible: true, Case).ToString();
            Solution("Empty", isManaged: false, isVisible: true);
            Solution("Only Others", isManaged: false, isVisible: true, Guid.NewGuid());
            Solution("Default", isManaged: false, isVisible: true, Case, Reader);
            Solution("Hidden", isManaged: false, isVisible: false, Case);
            Load();

            Assert.Equal(new KeyValuePair<string, string>(service, "Service (managed)"), Assert.Single(_data.Solutions));
            Assert.Equal(new[] { Case, CaseEurope }.Select(id => id.ToString()).OrderBy(id => id), _data.Roles.Where(role => _data.IsIn(role.Id, service)).Select(role => role.Id).OrderBy(id => id));
        }

        [Fact]
        public void WithoutTheSolutions_TheRolesAreThere()
        {
            _fake.RetrieveMultipleFaultPredicate = query => query.EntityName.StartsWith("solution");
            Load();
            Assert.False(_data.HasSolutions);
            Assert.Empty(_data.Solutions);
            Assert.Equal(5, _data.Roles.Count);
        }

        [Fact]
        public void WhatIsSaved_IsNoChangeAnyMore()
        {
            _fake.SeedTeamRole(Sales, CaseEurope);
            Load();
            _draft.Tick(Who(Sales), Role(CaseEurope), false);
            _draft.Tick(Who(Sales), Role(ReaderEurope), true);
            _draft.Tick(Who(Legal), Role(Case), true);

            var result = Save();

            Assert.True(result.IsDone);
            Assert.Equal("Saved 3 of 3 changes.", result.Headline);
            Assert.Equal(new[] { ReaderEurope }, Holds(Sales));
            Assert.Equal(new[] { Case }, Holds(Legal));
            Assert.True(_draft.IsEmpty);
        }

        [Fact]
        public void AMove_GivesFirst()
        {
            Move(Sales, Case, Europe, Contoso);
            var order = new List<string>();
            _fake.FaultPredicate = (table, id, relationship, roles) => { order.Add(roles[0].Id == Case ? "give" : "take"); return false; };

            Assert.True(Save().IsDone);

            Assert.Equal(new[] { "give", "take" }, order);
            Assert.Equal(new[] { Case }, Holds(Sales));
        }

        [Fact]
        public void AMoveThatIsRefused_LeavesTheOldRole_AndStaysAChange()
        {
            Move(Sales, Case, Europe, Contoso);
            _fake.RefusalCode = unchecked((int)0x80040220);
            _fake.FaultPredicate = (table, id, relationship, roles) => roles.Any(role => role.Id == Case);

            var result = Save();

            Assert.Equal(new[] { CaseEurope }, Holds(Sales));
            Assert.True(result.HasErrors);
            Assert.Equal("Saved 0 of 2 changes, 1 failed, 1 not tried.", result.Headline);
            Assert.Contains("Not taken away", result.Summary());
            Assert.Equal(2, Open.Count);
        }

        [Fact]
        public void AMoveWhoseAnswerGotLost_TakesNothingAway()
        {
            Move(Sales, Case, Europe, Contoso);
            var calls = 0;
            _fake.FaultPredicate = (table, id, relationship, roles) => { calls++; throw new TimeoutException(); };

            var result = Save();

            Assert.Equal(1, calls);
            Assert.False(result.HasErrors);
            Assert.False(result.IsDone);
            Assert.StartsWith("Not known", result.Title);
            Assert.Equal(new[] { CaseEurope }, Holds(Sales));
        }

        [Fact]
        public void AStop_LeavesTheRestAsChanges()
        {
            Load();
            _draft.Tick(Who(Legal), Role(Case), true);
            _draft.Tick(Who(Sales), Role(Case), true);
            var writes = 0;
            _fake.FaultPredicate = (table, id, relationship, roles) => { writes++; return false; };

            var result = Save(stop: () => writes > 0);

            Assert.Equal(1, writes);
            Assert.Equal("Stopped", result.Title);
            Assert.Equal("Saved 1 of 2 changes, 1 not tried.", result.Headline);
            Assert.Single(Open);
        }

        [Fact]
        public void ACopyOfTheOwnBusinessUnitInstead_IsNotAskedForAgain()
        {
            Load(ModernizedBuStatus.Unknown);
            _draft.Tick(Who(Sales), Role(Case), true);
            _fake.FaultPredicate = (table, id, relationship, roles) => roles.Any(role => role.Id == Case);

            var result = Save();

            Assert.False(result.HasErrors);
            Assert.Equal(new[] { CaseEurope }, Holds(Sales));
            Assert.True(_draft.IsEmpty);
        }

        [Fact]
        public void EveryCopy_IsARowOfItsOwn_ThatSaysItsBusinessUnit()
        {
            foreach (var mode in new[] { ModernizedBuStatus.Yes, ModernizedBuStatus.Unknown })
            {
                Load(mode);
                Assert.Equal(new[] { "Case Escalation, Contoso", "Case Escalation, Europe", "Only Contoso, Contoso", "Reader, Contoso", "Reader, Europe" }, _data.Roles.Select(role => $"{role.Name}, {role.From}"));
                Assert.Equal(new[] { "Contoso", "Europe" }, _data.Units.Select(unit => unit.Value));
                Assert.Equal(2, _data.Roles.Count(role => _data.IsFrom(role.Id, Europe.ToString())));
            }
        }

        [Fact]
        public void WithClassicBusinessUnits_ARoleIsOneRow()
        {
            _fake.SeedTeamRole(Sales, Case);
            _fake.SeedTeamRole(Sales, CaseEurope);
            Load(ModernizedBuStatus.No);
            Assert.Equal(new[] { "Case Escalation", "Only Contoso", "Reader" }, _data.Roles.Select(role => role.Name + role.From));
            Assert.Empty(_data.Units);

            _draft.Tick(Who(Sales), Role(Case), false);
            Assert.Equal("Take Case Escalation from Sales?", Plan().Title);
            Assert.True(Save().IsDone);
            Assert.Empty(Holds(Sales));
        }

        [Fact]
        public void ATick_TakesOnlyThisCopy()
        {
            _fake.SeedTeamRole(Sales, Case);
            _fake.SeedTeamRole(Sales, CaseEurope);
            Load();
            _draft.Tick(Who(Sales), Role(Case), false);
            Assert.True(Save().IsDone);
            Assert.Equal(new[] { CaseEurope }, Holds(Sales));
        }

        [Fact]
        public void SameRolesAs_GivesTheCopyOfTheOwnBusinessUnit_AndOthersAsTheyAre()
        {
            // Legal is in Contoso, so its Case Escalation is from the own business unit, and Reader is not.
            _fake.SeedTeamRole(Legal, Case);
            _fake.SeedTeamRole(Legal, OnlyContoso);
            _fake.SeedTeamRole(Legal, ReaderEurope);
            Load();
            var model = new MirrorModel(new AssignerWords(), RoleData.Rules(() => _data), "Roles", "role", new Tab("teams", "Teams", "team") { Items = _data.Teams });
            model.Load(_data.Roles, _data.ToRows(), keepsChanges: false);
            model.Pick(Side.Who, new[] { Who(Sales) });
            model.GiveSame(Who(Legal));
            Assert.Equal(new[] { CaseEurope, OnlyContoso, ReaderEurope }.Select(id => id.ToString()).OrderBy(id => id), model.Draft.Wanted(Sales.ToString()).Keys.OrderBy(id => id));
            // Every one of them is there, so nothing is left out of what is asked.
            Assert.Empty(new ChangePlan(_data, model.Draft, model.Changes).LeftOut());
        }

        [Fact]
        public void ARoleWithoutACopyThere_IsLeftOut_AndSaid()
        {
            Load(ModernizedBuStatus.No);
            _draft.Tick(Who(Sales), Role(OnlyContoso), true);

            Assert.Equal(0, Plan().Changes);
            Assert.Contains("Sales + Only Contoso", Assert.Single(Plan().LeftOut()));
        }

        [Fact]
        public void WhatEverybodyHolds_IsReadPageByPage()
        {
            var users = Enumerable.Range(0, 5200).Select(i => Guid.NewGuid()).ToList();
            foreach (var user in users) _fake.SeedUserRole(user, Case);
            _fake.SeedTeamRole(Sales, CaseEurope);
            _fake.SeedTeamRole(Sales, Reader);
            var steps = new List<int>();

            var held = _service.RetrieveHeld(steps.Add);

            Assert.Equal(5201, held.Count);
            Assert.Equal(new HashSet<Guid> { CaseEurope, Reader }, held[Sales]);
            Assert.Equal(new[] { 2, 5002, 5202 }, steps);
        }

        [Fact]
        public void WithoutTheMembers_TheNumberOfPeopleIsLeftOut()
        {
            _fake.RetrieveMultipleFaultPredicate = query => query.EntityName == "teammembership";
            _fake.SeedTeamRole(Sales, CaseEurope);
            Load();
            _draft.Tick(Who(Sales), Role(CaseEurope), false);

            Assert.False(_data.HasMembers);
            Assert.Null(Who(Sales).People);
            Assert.Equal("Sales can lose access. Sales will have no role left.", Plan().Loss);
        }

        [Fact]
        public void AnotherBusinessUnitMode_IsAnotherPlan()
        {
            Load();
            var before = _data;
            Load();
            Assert.True(RoleData.IsSamePlan(before, _data));
            // A role from another business unit can't be given any more.
            Load(ModernizedBuStatus.No);
            Assert.False(RoleData.IsSamePlan(before, _data));
        }
    }
}
