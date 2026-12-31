using System;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class RoleHandoffTests
    {
        [Fact]
        public void RoundTrips_AUserHandoff()
        {
            var id = Guid.NewGuid();
            var buId = Guid.NewGuid();
            var payload = new RoleHandoff
            {
                Entity = "systemuser",
                Id = id,
                Name = "Ada Lovelace",
                BusinessUnitId = buId,
                BusinessUnitName = "Contoso"
            }.ToPayload();

            Assert.True(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Equal("systemuser", parsed.Entity);
            Assert.Equal(id, parsed.Id);
            Assert.Equal("Ada Lovelace", parsed.Name);
            Assert.Equal(buId, parsed.BusinessUnitId);
            Assert.Equal("Contoso", parsed.BusinessUnitName);
        }

        [Fact]
        public void RoundTrips_ATeamHandoff()
        {
            var payload = RoleHandoff.ForTarget(new TeamItem
            {
                Id = Guid.NewGuid(),
                Name = "Sales Managers",
                BusinessUnitId = Guid.NewGuid(),
                BusinessUnitName = "Sales"
            }).ToPayload();

            Assert.True(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Equal("team", parsed.Entity);
            Assert.Equal("Sales Managers", parsed.Name);
        }

        [Fact]
        public void ForTarget_MapsEachTargetKindToItsEntityLogicalName()
        {
            Assert.Equal("team", RoleHandoff.ForTarget(new TeamItem { Name = "T" }).Entity);
            Assert.Equal("systemuser", RoleHandoff.ForTarget(new UserItem { Name = "U" }).Entity);
        }

        [Theory]
        [InlineData("A & B = C")]
        [InlineData("name?with&every=separator")]
        [InlineData("  leading and trailing  ")]
        [InlineData("Ünïcöde 名前")]
        [InlineData("")]
        public void RoundTrips_NamesContainingSeparatorsAndNonAsciiCharacters(string name)
        {
            var payload = new RoleHandoff { Entity = "team", Id = Guid.NewGuid(), Name = name }.ToPayload();

            Assert.True(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Equal(name, parsed.Name);
        }

        [Fact]
        public void ParsesAHandoffWithNoBusinessUnitContext()
        {
            var payload = new RoleHandoff { Entity = "team", Id = Guid.NewGuid(), Name = "T" }.ToPayload();

            Assert.True(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Null(parsed.BusinessUnitId);
            Assert.Null(parsed.BusinessUnitName);
        }

        [Fact]
        public void IgnoresKeysItDoesNotKnow()
        {
            var id = Guid.NewGuid();

            Assert.True(RoleHandoff.TryParse($"xtbrolehandoff:v=1&entity=team&id={id}&name=T&somethingnew=x", out var parsed));
            Assert.Equal(id, parsed.Id);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("some other tool's string payload")]
        [InlineData("xtbrolehandoff:v=1&entity=team")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=not-a-guid")]
        [InlineData("xtbrolehandoff:v=1&id=00000000-0000-0000-0000-000000000001")]
        [InlineData("xtbrolehandoff:v=2&entity=team&id=00000000-0000-0000-0000-000000000001")]
        public void RejectsAnythingItCannotSafelyAct(string payload)
        {
            Assert.False(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Null(parsed);
        }

        [Fact]
        public void RejectsANonStringPayload()
        {
            Assert.False(RoleHandoff.TryParse(new object(), out var parsed));
            Assert.Null(parsed);
        }

        [Fact]
        public void ToPayload_ProducesTheDocumentedWireFormat()
        {
            var payload = new RoleHandoff
            {
                Entity = "systemuser",
                Id = new Guid("11111111-1111-1111-1111-111111111111"),
                Name = "Ada Lovelace",
                BusinessUnitId = new Guid("22222222-2222-2222-2222-222222222222"),
                BusinessUnitName = "Contoso Ltd"
            }.ToPayload();

            Assert.Equal(
                "xtbrolehandoff:v=1&entity=systemuser&id=11111111-1111-1111-1111-111111111111" +
                "&name=Ada%20Lovelace&buid=22222222-2222-2222-2222-222222222222&bu=Contoso%20Ltd",
                payload);
        }

        [Fact]
        public void RejectsAnAllZeroId()
        {
            Assert.False(RoleHandoff.TryParse($"xtbrolehandoff:v=1&entity=team&id={Guid.Empty}", out _));
        }

        [Theory]
        [InlineData("account")]
        [InlineData("Team")]
        [InlineData("businessunit")]
        public void RejectsHandoffsForEntitiesThatCannotBeInspected(string entity)
        {
            var payload = $"xtbrolehandoff:v=1&entity={entity}&id=11111111-1111-1111-1111-111111111111";

            Assert.False(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Null(parsed);
        }

        [Theory]
        [InlineData("xtbrolehandoff:v=1&entity=team%ZZ&id=11111111-1111-1111-1111-111111111111")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&name=bad%ZZ")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&buid=22222222-2222-2222-2222-222222222222&bu=bad%ZZ")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&garbage")]
        [InlineData("xtbrolehandoff:v=1&entity=team&entity=systemuser&id=11111111-1111-1111-1111-111111111111")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&buid=not-a-guid")]
        [InlineData("xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&buid=00000000-0000-0000-0000-000000000000")]
        public void RejectsHandoffsWithMalformedEscapedValues(string payload)
        {
            Assert.False(RoleHandoff.TryParse(payload, out var parsed));
            Assert.Null(parsed);
        }

        private const string TakeOverPayload =
            "xtbrolehandoff:v=1&entity=systemuser&id=11111111-1111-1111-1111-111111111111&name=Ada%20Lovelace" +
            "&roles=33333333-3333-3333-3333-333333333333,44444444-4444-4444-4444-444444444444";

        [Fact]
        public void ReadsAndWritesRolesToTakeOver()
        {
            Assert.True(RoleHandoff.TryParse(TakeOverPayload, out var handoff));
            Assert.Equal(new[] { new Guid("33333333-3333-3333-3333-333333333333"), new Guid("44444444-4444-4444-4444-444444444444") }, handoff.RoleIds);
            Assert.Equal(TakeOverPayload, handoff.ToPayload());
        }

        [Theory]
        [InlineData("")]
        [InlineData("not-a-guid")]
        [InlineData("33333333-3333-3333-3333-333333333333,")]
        [InlineData("00000000-0000-0000-0000-000000000000")]
        public void RejectsRolesItCannotRead(string roles) =>
            Assert.False(RoleHandoff.TryParse($"xtbrolehandoff:v=1&entity=team&id=11111111-1111-1111-1111-111111111111&roles={roles}", out _));

        [Fact]
        public void RowsFor_IsTheExactCopy_OrTheRowThatStandsForAllCopies()
        {
            RoleItem Role(string name, Guid? root = null)
            {
                var id = Guid.NewGuid();
                return new RoleItem { Id = id, Name = name, RootRoleId = root ?? id };
            }
            var root = Role("Sales");
            var copy = Role("Sales", root.Id);
            var other = Role("Support");
            var all = new[] { root, copy, other };
            var handoff = new RoleHandoff { RoleIds = new[] { copy.Id, root.Id, Guid.NewGuid(), copy.Id } };

            Assert.Equal(new[] { copy, root }, handoff.RowsFor(all, all, out var missing));
            Assert.Equal(1, missing);
            Assert.Equal(new[] { root }, handoff.RowsFor(all, new[] { root, other }, out _));
        }
    }
}
