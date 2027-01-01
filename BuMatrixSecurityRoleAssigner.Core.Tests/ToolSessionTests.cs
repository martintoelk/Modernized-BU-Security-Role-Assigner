using System.Linq;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class ToolSessionTests
    {
        private static readonly SessionJob[] Kinds = { SessionJob.Load, SessionJob.Read, SessionJob.Detail, SessionJob.Write };

        [Fact]
        public void OnlyALoadMayStart_WithoutUsableRows()
        {
            var session = new ToolSession();
            Assert.Equal(SessionJob.Load, Kinds.Single(session.MayStart));

            Load(session);
            Assert.True(Kinds.All(session.MayStart));

            session.ConnectionSwitched();
            Assert.Equal(SessionJob.Load, Kinds.Single(session.MayStart));
        }

        [Fact]
        public void SwitchingThereAndBack_DoesNotMakeAJobValidAgain()
        {
            var session = new ToolSession();
            Load(session);
            Assert.True(session.TryStart(SessionJob.Load, out var ticket));
            session.ConnectionSwitched();
            session.ConnectionSwitched();
            Assert.False(session.End(ticket, succeeded: true));
            Assert.Equal(SessionPhase.Stale, session.Phase);
        }

        [Fact]
        public void AReplacedDetail_CannotShowOrEndAnything()
        {
            var session = new ToolSession();
            Load(session);
            session.TryStart(SessionJob.Detail, out var first);
            session.TryStart(SessionJob.Detail, out var second);
            Assert.False(session.End(first, succeeded: true));
            Assert.True(session.IsCurrent(second));
            Assert.True(session.End(second, succeeded: true));
        }

        private static void Load(ToolSession session)
        {
            Assert.True(session.TryStart(SessionJob.Load, out var ticket));
            Assert.True(session.End(ticket, succeeded: true));
        }
    }
}
