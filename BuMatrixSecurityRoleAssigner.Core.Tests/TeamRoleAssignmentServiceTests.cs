using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class TeamRoleAssignmentServiceTests
    {
        private static readonly Guid RootBuId = Guid.NewGuid();

        [Fact]
        public void RetrieveTeams_ReturnsSeededTeams()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams();

            var teamItem = Assert.Single(teams);
            Assert.Equal("Sales Team", teamItem.Name);
            Assert.Equal("Owner", teamItem.TeamType);
        }

        [Fact]
        public void RetrieveTeams_ExcludesAccessTeams()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            fake.SeedTeam(Guid.NewGuid(), "Support Access Team", RootBuId, "Root BU", "Access");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams();

            Assert.Single(teams);
            Assert.DoesNotContain(teams, t => t.Name == "Support Access Team");
        }

        [Fact]
        public void RetrieveTeams_ExcludesPowerVirtualAgentTeamsByDefault()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner", "Used by Power Virtual Agents");
            fake.SeedTeam(Guid.NewGuid(), "Normal Team", RootBuId, "Root BU", "Owner", "Used by a business process");
            fake.SeedTeam(Guid.NewGuid(), "Undescribed Team", RootBuId, "Root BU", "Owner");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams();

            Assert.Equal(2, teams.Count);
            Assert.DoesNotContain(teams, t => t.Name == "Sales Team");
        }

        [Fact]
        public void RetrieveTeams_IncludesPowerVirtualAgentTeamsWhenIgnoreIsDisabled()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Agent Team", RootBuId, "Root BU", "Owner", "POWER VIRTUAL AGENTS managed team");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams(ignorePowerVirtualAgentTeams: false);

            Assert.Contains(teams, t => t.Name == "Agent Team");
        }

        [Fact]
        public void RetrieveUsers_ReportsTheRunningCountOncePerPage()
        {
            var fake = new FakeOrganizationService();
            for (var i = 0; i < 10001; i++)
                fake.SeedUser(Guid.NewGuid(), $"User {i:D5}", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);
            var reported = new List<int>();

            var users = sut.RetrieveUsers(progress: reported.Add);

            Assert.Equal(10001, users.Count);
            Assert.Equal(new[] { 5000, 10000, 10001 }, reported.ToArray());
        }

        [Fact]
        public void LongLists_AreComplete_WhenAllHaveTheSameName()
        {
            var fake = new FakeOrganizationService();
            for (var i = 0; i < 5001; i++)
            {
                fake.SeedTeam(Guid.NewGuid(), "Same", RootBuId, "Root BU", "Owner");
                fake.SeedUser(Guid.NewGuid(), "Same", RootBuId, "Root BU");
                fake.SeedRole(Guid.NewGuid(), "Same", RootBuId, "Root BU");
            }
            var sut = new TeamRoleAssignmentService(fake);

            Assert.Equal(5001, sut.RetrieveTeams().Select(t => t.Id).Distinct().Count());
            Assert.Equal(5001, sut.RetrieveUsers().Select(u => u.Id).Distinct().Count());
            Assert.Equal(5001, sut.RetrieveRoles().Select(r => r.Id).Distinct().Count());
        }

        [Fact]
        public void RetrieveTeams_ReportsProgress_AndIsOptional()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var sut = new TeamRoleAssignmentService(fake);
            var reported = new List<int>();

            Assert.Single(sut.RetrieveTeams());
            sut.RetrieveTeams(progress: reported.Add);

            Assert.Equal(new[] { 1 }, reported.ToArray());
        }

        [Fact]
        public void RetrieveRoles_ReportsProgress()
        {
            var fake = new FakeOrganizationService();
            fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);
            var reported = new List<int>();

            sut.RetrieveRoles(progress: reported.Add);

            Assert.Equal(new[] { 2 }, reported.ToArray());
        }

        [Fact]
        public void RetrieveRoles_FallsBackRootRoleIdToOwnId_WhenNoParentRoot()
        {
            var fake = new FakeOrganizationService();
            var roleId = Guid.NewGuid();
            fake.SeedRole(roleId, "Salesperson", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var role = Assert.Single(sut.RetrieveRoles());

            Assert.Equal(roleId, role.RootRoleId);
        }

        [Fact]
        public void RetrieveRoles_UsesParentRootRoleId_WhenBuCopy()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var rootRoleId = Guid.NewGuid();
            fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var buCopyId = Guid.NewGuid();
            fake.SeedRole(buCopyId, "Salesperson", childBuId, "Child BU", rootRoleId);
            var sut = new TeamRoleAssignmentService(fake);

            var buCopy = sut.RetrieveRoles().Single(r => r.Id == buCopyId);

            Assert.Equal(rootRoleId, buCopy.RootRoleId);
        }

        [Fact]
        public void RetrieveRoles_SortsByNameThenBusinessUnit()
        {
            var fake = new FakeOrganizationService();
            fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Zebra BU");
            var salespersonZebra = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Zebra BU");
            var salespersonAlpha = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Alpha BU");
            var sut = new TeamRoleAssignmentService(fake);

            var roles = sut.RetrieveRoles();

            Assert.Equal(
                new[] { "Sales Manager", "Salesperson", "Salesperson" },
                roles.Select(r => r.Name).ToArray());
            var salespersonRoles = roles.Where(r => r.Name == "Salesperson").ToArray();
            Assert.Equal(new[] { salespersonAlpha.Id, salespersonZebra.Id }, salespersonRoles.Select(r => r.Id).ToArray());
        }

        [Fact]
        public void AssignOrRemove_Add_AssignsExactRoleAndBu_AndSkipsAlreadyAssigned()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var newRole = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var alreadyAssignedRole = fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            fake.SeedTeamRole(team.Id, alreadyAssignedRole.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var teamItem = sut.RetrieveTeams().Single();
            var roles = sut.RetrieveRoles();
            var selected = roles.Where(r => r.Id == newRole.Id || r.Id == alreadyAssignedRole.Id).ToList();

            var log = sut.AssignOrRemove(new[] { teamItem }, selected, roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.AlreadyPresent);
            Assert.Empty(log.Errors);
            var teamRoles = sut.GetTeamRoleIds(team.Id);
            Assert.Contains(newRole.Id, teamRoles);
            Assert.Contains(alreadyAssignedRole.Id, teamRoles);
        }

        [Fact]
        public void AssignOrRemove_ReportsProgress_InRoleUnits_OpeningAtZero_ClosingAtTheTotal()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Team A", RootBuId, "Root BU", "Owner");
            fake.SeedTeam(Guid.NewGuid(), "Team B", RootBuId, "Root BU", "Owner");
            fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams().OrderBy(t => t.Name).ToList();
            var roles = sut.RetrieveRoles();
            var reported = new List<AssignRemoveProgress>();

            sut.AssignOrRemove(teams, roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Equal(3, reported.Count);
            Assert.Equal(0, reported[0].UnitsDone);
            Assert.Equal(2, reported[0].TotalUnits);
            Assert.Equal(0, reported[0].TargetsDone);
            Assert.Equal(2, reported[0].TotalTargets);
            Assert.Equal("Team A", reported[0].CurrentTargetName);

            Assert.Equal(1, reported[1].UnitsDone);
            Assert.Equal(1, reported[1].TargetsDone);
            Assert.Equal("Team B", reported[1].CurrentTargetName);

            Assert.Equal(2, reported[2].UnitsDone);
            Assert.Equal(2, reported[2].TargetsDone);
        }

        [Fact]
        public void AssignOrRemove_ReportsProgress_AtEveryTargetBoundary_EvenBelowTheThrottle()
        {
            var fake = new FakeOrganizationService();
            for (var i = 0; i < 4; i++)
                fake.SeedTeam(Guid.NewGuid(), $"Team {i}", RootBuId, "Root BU", "Owner");
            fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var roles = sut.RetrieveRoles();
            var reported = new List<AssignRemoveProgress>();

            sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Equal(new[] { 0, 1, 2, 3, 4 }, reported.Select(p => p.UnitsDone));
        }

        [Fact]
        public void AssignOrRemove_ReportsProgress_EveryTenRoleUnits_NotEveryRole()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            for (var i = 0; i < 25; i++)
                fake.SeedRole(Guid.NewGuid(), $"Role {i:00}", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var teams = sut.RetrieveTeams();
            var roles = sut.RetrieveRoles();
            var reported = new List<AssignRemoveProgress>();

            sut.AssignOrRemove(teams, roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Equal(new[] { 0, 10, 20, 25 }, reported.Select(p => p.UnitsDone));
            Assert.All(reported, p => Assert.Equal(25, p.TotalUnits));
        }

        [Fact]
        public void AssignOrRemove_ProgressTotalUnits_IsTargetsTimesRoles()
        {
            var fake = new FakeOrganizationService();
            for (var i = 0; i < 3; i++)
                fake.SeedTeam(Guid.NewGuid(), $"Team {i}", RootBuId, "Root BU", "Owner");
            for (var i = 0; i < 4; i++)
                fake.SeedRole(Guid.NewGuid(), $"Role {i}", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var roles = sut.RetrieveRoles();
            var reported = new List<AssignRemoveProgress>();

            sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Equal(12, reported[0].TotalUnits);
            Assert.Equal(12, reported[reported.Count - 1].UnitsDone);
        }

        [Fact]
        public void AssignOrRemove_ProgressTotalUnits_CountsTheRemoveFromAllBusWidening()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childBuId = Guid.NewGuid();
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);
            fake.SeedTeamRole(team.Id, rootRole.Id);
            fake.SeedTeamRole(team.Id, childCopy.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var allRoles = sut.RetrieveRoles();
            var selected = new[] { allRoles.Single(r => r.Id == rootRole.Id) };
            var reported = new List<AssignRemoveProgress>();

            sut.AssignOrRemove(sut.RetrieveTeams(), selected, allRoles, add: false,
                removeFromAllBus: true, progress: p => reported.Add(p));

            Assert.Equal(2, reported[0].TotalUnits);
            Assert.Equal(2, reported[reported.Count - 1].UnitsDone);
        }

        [Fact]
        public void AssignOrRemove_Progress_ReachesTheTotal_WhenEveryUnitIsSkipped()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            for (var i = 0; i < 3; i++)
                fake.SeedTeamRole(team.Id, fake.SeedRole(Guid.NewGuid(), $"Role {i}", RootBuId, "Root BU").Id);
            var sut = new TeamRoleAssignmentService(fake);

            var roles = sut.RetrieveRoles();
            var reported = new List<AssignRemoveProgress>();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Equal(0, log.Changed);
            Assert.Equal(3, log.AlreadyPresent.Count);
            Assert.Equal(3, reported[reported.Count - 1].UnitsDone);
            Assert.Equal(3, reported[reported.Count - 1].TotalUnits);
        }

        [Fact]
        public void AssignOrRemove_Progress_ReachesTheTotal_WhenReadingExistingRolesFails()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);
            var teams = sut.RetrieveTeams();
            var roles = sut.RetrieveRoles();

            fake.RetrieveMultipleFaultPredicate = q => q.EntityName == "role" && q.LinkEntities.Count > 0;
            var reported = new List<AssignRemoveProgress>();

            var log = sut.AssignOrRemove(teams, roles, roles, add: true, progress: p => reported.Add(p));

            Assert.Single(log.Errors);
            Assert.Equal(2, reported[reported.Count - 1].UnitsDone);
            Assert.Equal(2, reported[reported.Count - 1].TotalUnits);
        }

        [Fact]
        public void AssignOrRemove_SplitsAssociateIntoBatchesOfTen()
        {
            var fake = new FakeOrganizationService();
            fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            for (var i = 0; i < 25; i++)
                fake.SeedRole(Guid.NewGuid(), $"Role {i:00}", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true);

            Assert.Equal(25, log.Changed);
            Assert.Equal(new[] { 10, 10, 5 }, fake.AssociateBatchSizes);
        }

        [Fact]
        public void AssignOrRemove_ClassicBuFallback_SpanningSeveralBatches_WarnsOncePerTarget()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var childTeam = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");
            var rootRoleIds = new HashSet<Guid>();
            for (var i = 0; i < 12; i++)
            {
                var rootRoleId = Guid.NewGuid();
                rootRoleIds.Add(rootRoleId);
                fake.SeedRole(rootRoleId, $"Role {i:00}", RootBuId, "Root BU");
                fake.SeedRole(Guid.NewGuid(), $"Role {i:00}", childBuId, "Child BU", rootRoleId);
            }
            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => rootRoleIds.Contains(r.Id));
            var sut = new TeamRoleAssignmentService(fake);

            var allRoles = sut.RetrieveRoles();
            var selected = allRoles.Where(r => rootRoleIds.Contains(r.Id)).ToList();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), selected, allRoles, add: true);

            Assert.Equal(12, log.Changed);
            Assert.Empty(log.Errors);
            var warning = Assert.Single(log.ClassicBuDetected);
            Assert.Contains("Child BU Team", warning);
            Assert.Contains("Role 11 (Child BU) instead of Role 11 (Root BU)", warning);
            Assert.Equal(12, sut.GetTeamRoleIds(childTeam.Id).Count);
        }

        [Fact]
        public void AssignOrRemove_ClassicBuFallback_TwoSelectedCopiesOfOneRole_ResolveToOneRow()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var childTeam = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");
            var otherBuId = Guid.NewGuid();

            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var otherBuCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", otherBuId, "Other BU", rootRoleId);
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);

            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == rootRole.Id || r.Id == otherBuCopy.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var allRoles = sut.RetrieveRoles();
            var selected = allRoles.Where(r => r.Id == rootRole.Id || r.Id == otherBuCopy.Id).ToList();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), selected, allRoles, add: true);

            Assert.Empty(log.Errors);
            Assert.Equal(1, log.Changed);
            Assert.Equal(new[] { 2, 1, 1, 1 }, fake.AssociateBatchSizes);
            Assert.Equal(new[] { childCopy.Id }, sut.GetTeamRoleIds(childTeam.Id));
        }

        [Fact]
        public void AssignOrRemove_TargetThatFaultsEveryBatch_ReportsTheErrorOncePerTarget()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Broken Team", RootBuId, "Root BU", "Owner");
            for (var i = 0; i < 25; i++)
                fake.SeedRole(Guid.NewGuid(), $"Role {i:00}", RootBuId, "Root BU");
            fake.FaultPredicate = (entityName, entityId, relationship, related) => entityId == team.Id;
            var sut = new TeamRoleAssignmentService(fake);
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true);

            Assert.Equal(0, log.Changed);
            var error = Assert.Single(log.Errors);
            Assert.Contains("Broken Team", error);
        }

        [Fact]
        public void AssignOrRemove_Remove_RemovesAssignedRole_AndSkipsNotAssigned()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var assignedRole = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var neverAssignedRole = fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            fake.SeedTeamRole(team.Id, assignedRole.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var teamItem = sut.RetrieveTeams().Single();
            var roles = sut.RetrieveRoles();
            var selected = roles.Where(r => r.Id == assignedRole.Id || r.Id == neverAssignedRole.Id).ToList();

            var log = sut.AssignOrRemove(new[] { teamItem }, selected, roles, add: false);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.NotPresent);
            Assert.Empty(log.Errors);
            Assert.DoesNotContain(assignedRole.Id, sut.GetTeamRoleIds(team.Id));
        }

        [Fact]
        public void AssignOrRemove_Remove_Default_OnlyRemovesSelectedBuCopy_LeavesOtherCopiesAssigned()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var rootRoleId = Guid.NewGuid();
            var rootCopy = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childBuId = Guid.NewGuid();
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);
            fake.SeedTeamRole(team.Id, rootCopy.Id);
            fake.SeedTeamRole(team.Id, childCopy.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var teamItem = sut.RetrieveTeams().Single();
            var allRoles = sut.RetrieveRoles();
            var selected = allRoles.Where(r => r.Id == rootCopy.Id).ToList();

            var log = sut.AssignOrRemove(new[] { teamItem }, selected, allRoles, add: false);

            Assert.Equal(1, log.Changed);
            var remaining = sut.GetTeamRoleIds(team.Id);
            Assert.DoesNotContain(rootCopy.Id, remaining);
            Assert.Contains(childCopy.Id, remaining);
        }

        [Fact]
        public void AssignOrRemove_RemoveFromAllBus_RemovesEveryBuCopyPresentOnTeam_AndSkipsAbsentOnes()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var rootRoleId = Guid.NewGuid();
            var rootCopy = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childBuId = Guid.NewGuid();
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);
            var otherBuId = Guid.NewGuid();
            fake.SeedRole(Guid.NewGuid(), "Salesperson", otherBuId, "Other BU", rootRoleId);
            fake.SeedTeamRole(team.Id, rootCopy.Id);
            fake.SeedTeamRole(team.Id, childCopy.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var teamItem = sut.RetrieveTeams().Single();
            var allRoles = sut.RetrieveRoles();
            var selected = allRoles.Where(r => r.Id == rootCopy.Id).ToList();

            var log = sut.AssignOrRemove(new[] { teamItem }, selected, allRoles, add: false, removeFromAllBus: true);

            Assert.Equal(2, log.Changed);
            Assert.Empty(log.NotPresent);
            Assert.Empty(sut.GetTeamRoleIds(team.Id));
        }

        [Fact]
        public void AssignOrRemove_Add_AccessTeamFault_IsCapturedPerTeam_NotFatal()
        {
            var fake = new FakeOrganizationService();
            var accessTeam = fake.SeedTeam(Guid.NewGuid(), "Support Access Team", RootBuId, "Root BU", "Access");
            var ownerTeam = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var role = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            fake.FaultPredicate = (entityName, entityId, relationship, related) => entityId == accessTeam.Id;
            var sut = new TeamRoleAssignmentService(fake);

            var teams = new[]
            {
                new TeamItem { Id = accessTeam.Id, Name = "Support Access Team", BusinessUnitId = RootBuId, BusinessUnitName = "Root BU", TeamType = "Access" },
                new TeamItem { Id = ownerTeam.Id, Name = "Sales Team", BusinessUnitId = RootBuId, BusinessUnitName = "Root BU", TeamType = "Owner" },
            };
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(teams, roles, roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.Errors);
            Assert.Contains("Support Access Team", log.Errors[0]);
            Assert.Contains(role.Id, sut.GetTeamRoleIds(ownerTeam.Id));
            Assert.DoesNotContain(role.Id, sut.GetTeamRoleIds(accessTeam.Id));
        }

        [Fact]
        public void AssignOrRemove_ProbeSucceeds_AssignsExactRole_NoClassicBuWarning()
        {
            var fake = new FakeOrganizationService();
            var team = fake.SeedTeam(Guid.NewGuid(), "Sales Team", RootBuId, "Root BU", "Owner");
            var otherBuId = Guid.NewGuid();
            var role = fake.SeedRole(Guid.NewGuid(), "Salesperson", otherBuId, "Other BU");
            var sut = new TeamRoleAssignmentService(fake);

            var teamItem = sut.RetrieveTeams().Single();
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(new[] { teamItem }, roles, roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Empty(log.ClassicBuDetected);
            Assert.Contains(role.Id, sut.GetTeamRoleIds(team.Id));
        }

        [Fact]
        public void AssignOrRemove_ProbeFaults_FallsBackToTeamsBuCopy_AndWarns()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var childTeam = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");
            var otherBuId = Guid.NewGuid();
            var otherTeam = fake.SeedTeam(Guid.NewGuid(), "Other BU Team", otherBuId, "Other BU", "Owner");

            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);

            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == rootRoleId);

            var sut = new TeamRoleAssignmentService(fake);
            var teams = sut.RetrieveTeams();
            var allRoles = sut.RetrieveRoles();
            var selected = new[] { allRoles.Single(r => r.Id == rootRole.Id) };

            var log = sut.AssignOrRemove(teams, selected, allRoles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.ClassicBuDetected);
            Assert.Contains("Child BU Team", log.ClassicBuDetected[0]);
            Assert.Contains("Other BU Team", Assert.Single(log.Errors));
            Assert.Empty(log.NoRoleInBu);
            Assert.Contains(childCopy.Id, sut.GetTeamRoleIds(childTeam.Id));
            Assert.Empty(sut.GetTeamRoleIds(otherTeam.Id));
        }

        [Fact]
        public void AssignOrRemove_MixedBatch_SameBuRoleFaultsAlongsideResolvableRole_StillAssignedOnRetry()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var childTeam = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");

            var ownBuRole = fake.SeedRole(Guid.NewGuid(), "Marketing", childBuId, "Child BU");

            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);

            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == rootRoleId);

            var sut = new TeamRoleAssignmentService(fake);
            var teams = sut.RetrieveTeams();
            var allRoles = sut.RetrieveRoles();
            var selected = new[]
            {
                allRoles.Single(r => r.Id == ownBuRole.Id),
                allRoles.Single(r => r.Id == rootRole.Id),
            };

            var log = sut.AssignOrRemove(teams, selected, allRoles, add: true);

            Assert.Equal(2, log.Changed);
            Assert.Empty(log.Errors);
            Assert.Single(log.ClassicBuDetected);
            Assert.Contains(ownBuRole.Id, sut.GetTeamRoleIds(childTeam.Id));
            Assert.Contains(childCopy.Id, sut.GetTeamRoleIds(childTeam.Id));
        }

        [Fact]
        public void RetrieveUsers_ReturnsSeededUsers_WithDisabledFlag()
        {
            var fake = new FakeOrganizationService();
            fake.SeedUser(Guid.NewGuid(), "Alice Active", RootBuId, "Root BU");
            fake.SeedUser(Guid.NewGuid(), "Bob Disabled", RootBuId, "Root BU", isDisabled: true);
            var sut = new TeamRoleAssignmentService(fake);

            var users = sut.RetrieveUsers();

            Assert.Equal(2, users.Count);
            Assert.Contains(users, u => u.Name == "Alice Active" && !u.IsDisabled);
            Assert.Contains(users, u => u.Name == "Bob Disabled" && u.IsDisabled);
        }

        [Fact]
        public void AssignOrRemove_Users_AssignsExactRoleAndBu_AndSkipsAlreadyAssigned()
        {
            var fake = new FakeOrganizationService();
            var user = fake.SeedUser(Guid.NewGuid(), "Alice", RootBuId, "Root BU");
            var newRole = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var alreadyAssignedRole = fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            fake.SeedUserRole(user.Id, alreadyAssignedRole.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var userItem = sut.RetrieveUsers().Single();
            var roles = sut.RetrieveRoles();
            var selected = roles.Where(r => r.Id == newRole.Id || r.Id == alreadyAssignedRole.Id).ToList();

            var log = sut.AssignOrRemove(new[] { userItem }, selected, roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.AlreadyPresent);
            Assert.Empty(log.Errors);
            var userRoles = sut.GetUserRoleIds(user.Id);
            Assert.Contains(newRole.Id, userRoles);
            Assert.Contains(alreadyAssignedRole.Id, userRoles);
        }

        [Fact]
        public void AssignOrRemove_Users_Remove_RemovesAssignedRole_AndSkipsNotAssigned()
        {
            var fake = new FakeOrganizationService();
            var user = fake.SeedUser(Guid.NewGuid(), "Alice", RootBuId, "Root BU");
            var assignedRole = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var neverAssignedRole = fake.SeedRole(Guid.NewGuid(), "Sales Manager", RootBuId, "Root BU");
            fake.SeedUserRole(user.Id, assignedRole.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var userItem = sut.RetrieveUsers().Single();
            var roles = sut.RetrieveRoles();
            var selected = roles.Where(r => r.Id == assignedRole.Id || r.Id == neverAssignedRole.Id).ToList();

            var log = sut.AssignOrRemove(new[] { userItem }, selected, roles, add: false);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.NotPresent);
            Assert.Empty(log.Errors);
            Assert.DoesNotContain(assignedRole.Id, sut.GetUserRoleIds(user.Id));
        }

        [Fact]
        public void AssignOrRemove_Add_DisabledUser_StillAssigns_ButWarns()
        {
            var fake = new FakeOrganizationService();
            var user = fake.SeedUser(Guid.NewGuid(), "Bob Disabled", RootBuId, "Root BU", isDisabled: true);
            var role = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var sut = new TeamRoleAssignmentService(fake);

            var userItem = sut.RetrieveUsers().Single();
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(new[] { userItem }, roles, roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.DisabledUserWarnings);
            Assert.Contains("Bob Disabled", log.DisabledUserWarnings[0]);
            Assert.Contains(role.Id, sut.GetUserRoleIds(user.Id));
        }

        [Fact]
        public void AssignOrRemove_Remove_DisabledUser_DoesNotWarn()
        {
            var fake = new FakeOrganizationService();
            var user = fake.SeedUser(Guid.NewGuid(), "Bob Disabled", RootBuId, "Root BU", isDisabled: true);
            var role = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            fake.SeedUserRole(user.Id, role.Id);
            var sut = new TeamRoleAssignmentService(fake);

            var userItem = sut.RetrieveUsers().Single();
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(new[] { userItem }, roles, roles, add: false);

            Assert.Equal(1, log.Changed);
            Assert.Empty(log.DisabledUserWarnings);
        }

        [Fact]
        public void AssignOrRemove_Users_ProbeFaults_FallsBackToUsersBuCopy_AndWarns()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var user = fake.SeedUser(Guid.NewGuid(), "Alice", childBuId, "Child BU");

            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);

            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == rootRoleId);

            var sut = new TeamRoleAssignmentService(fake);
            var userItem = sut.RetrieveUsers().Single();
            var allRoles = sut.RetrieveRoles();
            var selected = new[] { allRoles.Single(r => r.Id == rootRole.Id) };

            var log = sut.AssignOrRemove(new[] { userItem }, selected, allRoles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Single(log.ClassicBuDetected);
            Assert.Contains(childCopy.Id, sut.GetUserRoleIds(user.Id));
        }

        [Fact]
        public void AssignOrRemove_ProbeFaults_ReRun_IsIdempotent_NoErrorOnSecondPass()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var childTeam = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");

            var rootRoleId = Guid.NewGuid();
            var rootRole = fake.SeedRole(rootRoleId, "Salesperson", RootBuId, "Root BU");
            var childCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", rootRoleId);

            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
                related.Any(r => r.Id == rootRoleId);

            var sut = new TeamRoleAssignmentService(fake);
            var teams = sut.RetrieveTeams();
            var allRoles = sut.RetrieveRoles();
            var selected = new[] { allRoles.Single(r => r.Id == rootRole.Id) };

            var firstRun = sut.AssignOrRemove(teams, selected, allRoles, add: true);
            Assert.Equal(1, firstRun.Changed);
            Assert.Empty(firstRun.Errors);

            var secondRun = sut.AssignOrRemove(teams, selected, allRoles, add: true);

            Assert.Equal(0, secondRun.Changed);
            Assert.Empty(secondRun.Errors);
            Assert.Equal(1, secondRun.Covered);
            Assert.Contains("(Child BU) instead of Salesperson (Root BU)", Assert.Single(secondRun.ClassicBuDetected));
            Assert.Contains(childCopy.Id, sut.GetTeamRoleIds(childTeam.Id));
        }

        /// <summary>A modernized environment: cross-BU assignments work, but one role is refused.</summary>
        private (FakeOrganizationService Fake, TeamRoleAssignmentService Sut, Guid Team, Guid Picked, Guid OwnCopy, Guid Refused) OneRefusedRole()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var team = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");
            var picked = fake.SeedRole(Guid.NewGuid(), "Salesperson", RootBuId, "Root BU");
            var ownCopy = fake.SeedRole(Guid.NewGuid(), "Salesperson", childBuId, "Child BU", picked.Id);
            var refused = fake.SeedRole(Guid.NewGuid(), "System Administrator", RootBuId, "Root BU");
            fake.FaultPredicate = (entityName, entityId, relationship, related) => related.Any(r => r.Id == refused.Id);
            return (fake, new TeamRoleAssignmentService(fake), team.Id, picked.Id, ownCopy.Id, refused.Id);
        }

        [Fact]
        public void AssignOrRemove_Add_ARefusedRole_DoesNotSwapTheOthersForAnotherBusinessUnitsCopy()
        {
            var (_, sut, team, picked, ownCopy, refused) = OneRefusedRole();
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked || r.Id == refused).ToList(), roles, add: true);

            Assert.Equal(new[] { picked }, sut.GetTeamRoleIds(team));
            Assert.Empty(log.ClassicBuDetected);
            Assert.Single(log.Errors);
        }

        [Fact]
        public void AssignOrRemove_Remove_AFailure_NeverRemovesACopyNobodyPicked()
        {
            var (fake, sut, team, picked, ownCopy, _) = OneRefusedRole();
            fake.SeedTeamRole(team, picked);
            fake.SeedTeamRole(team, ownCopy);
            fake.FaultPredicate = (entityName, entityId, relationship, related) => related.Any(r => r.Id == picked);
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add: false);

            Assert.Contains(ownCopy, sut.GetTeamRoleIds(team));
            Assert.Equal(0, log.Changed);
            Assert.Single(log.Errors);
        }

        [Fact]
        public void AssignOrRemove_Add_ARefusalWithoutAnOwnCopy_KeepsItsReason()
        {
            var (_, sut, _, _, _, refused) = OneRefusedRole();
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == refused).ToList(), roles, add: true);

            Assert.Contains("simulated fault", Assert.Single(log.Errors));
        }

        [Fact]
        public void AssignOrRemove_Add_SavedButTheAnswerGotLost_CountsAsChanged_AndAddsNoSecondCopy()
        {
            var (fake, sut, team, picked, _, _) = OneRefusedRole();
            fake.FaultPredicate = (entityName, entityId, relationship, related) =>
            {
                fake.SeedTeamRole(team, picked);
                throw new TimeoutException();
            };
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add: true);

            Assert.Equal(1, log.Changed);
            Assert.Empty(log.Errors);
            Assert.Equal(new[] { picked }, sut.GetTeamRoleIds(team));
        }

        [Fact]
        public void AssignOrRemove_ATimeoutWithNothingSavedYet_IsNotKnown_AndNothingElseIsTried()
        {
            var (fake, sut, team, picked, _, _) = OneRefusedRole();
            var calls = 0;
            fake.FaultPredicate = (entityName, entityId, relationship, related) => { calls++; throw new TimeoutException(); };
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add: true);

            Assert.Equal(1, calls);
            Assert.Empty(sut.GetTeamRoleIds(team));
            Assert.Contains("not known", Assert.Single(log.NotKnown));
        }

        [Fact]
        public void AFailureIsInTheTitle_EvenIfAnotherAnswerGotLost()
        {
            var log = new OperationLog();
            log.NotKnown.Add("A");
            Assert.StartsWith("Not known", log.Title);
            log.Errors.Add("B");
            Assert.Equal("Finished with errors", log.Title);
        }

        [Fact]
        public void AssignOrRemove_Remove_Refused_IsAnErrorEvenIfTheRoleCanNoLongerBeSeen()
        {
            var (fake, sut, team, picked, _, _) = OneRefusedRole();
            fake.SeedTeamRole(team, picked);
            fake.FaultPredicate = (entityName, entityId, relationship, related) => { fake.Hide("role"); return true; };
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add: false);

            Assert.Equal(0, log.Changed);
            Assert.Single(log.Errors);
        }

        [Fact]
        public void AssignOrRemove_Add_ALaterBatch_DoesNotResendWhatTheFallbackWrote()
        {
            var fake = new FakeOrganizationService();
            var childBuId = Guid.NewGuid();
            var team = fake.SeedTeam(Guid.NewGuid(), "Child BU Team", childBuId, "Child BU", "Owner");
            var refused = fake.SeedRole(Guid.NewGuid(), "A", RootBuId, "Root BU");
            var ownCopy = fake.SeedRole(Guid.NewGuid(), "Z", childBuId, "Child BU", refused.Id);
            for (var i = 0; i < 9; i++) fake.SeedRole(Guid.NewGuid(), "B" + i, childBuId, "Child BU");
            fake.FaultPredicate = (entityName, entityId, relationship, related) => related.Any(r => r.Id == refused.Id);
            var sut = new TeamRoleAssignmentService(fake);
            var roles = sut.RetrieveRoles().OrderBy(r => r.Name).ToList();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles, roles, add: true);

            Assert.Equal(10, log.Changed);
            Assert.Equal(10, sut.GetTeamRoleIds(team.Id).Count);
            Assert.Empty(log.Errors);
        }

        [Fact]
        public void AssignOrRemove_Modernized_NeverFallsBackToAnotherCopy()
        {
            var (fake, sut, team, picked, _, _) = OneRefusedRole();
            fake.FaultPredicate = (entityName, entityId, relationship, related) => related.Any(r => r.Id == picked);
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add: true, mode: ModernizedBuStatus.Yes);

            Assert.Empty(sut.GetTeamRoleIds(team));
            Assert.Single(log.Errors);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AssignOrRemove_Classic_ARowStandsForTheRoleInEveryBusinessUnit(bool add)
        {
            var (fake, sut, team, picked, ownCopy, _) = OneRefusedRole();
            if (!add) fake.SeedTeamRole(team, ownCopy);
            var roles = sut.RetrieveRoles();

            var log = sut.AssignOrRemove(sut.RetrieveTeams(), roles.Where(r => r.Id == picked).ToList(), roles, add, mode: ModernizedBuStatus.No);

            Assert.Equal(1, log.Changed);
            Assert.Equal(add ? new[] { ownCopy } : new Guid[0], sut.GetTeamRoleIds(team));
            Assert.Empty(log.Errors);
        }
    }
}
