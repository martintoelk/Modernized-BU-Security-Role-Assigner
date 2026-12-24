using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    public class ToolSessionTests
    {
        private static readonly SessionJob[] Kinds = { SessionJob.Load, SessionJob.Read, SessionJob.Detail, SessionJob.Write };

        /// <summary>
        /// A tool that uses the session as the plugins do. It keeps its own simple record of what is
        /// running and where the rows came from, and the session has to agree with it after every move.
        /// </summary>
        private sealed class World
        {
            public readonly ToolSession Session = new ToolSession();
            private readonly Dictionary<int, SessionJob> _running = new Dictionary<int, SessionJob>();
            private int _environment;

            /// <summary>Environment the rows came from. Also counts a return to an earlier one as another.</summary>
            private int? _rows;

            /// <summary>The job that counts, and the environment it started in.</summary>
            private int? _live;
            private int _liveEnvironment;

            private SessionJob LiveJob => _live == null ? SessionJob.None : _running[_live.Value];

            /// <summary>0-3 start a job, 4 switches, 5 drops a detail, 6-8 end the nth running job well, 9-11 end it with an error.</summary>
            public void Do(int move)
            {
                if (move < 4)
                {
                    var job = Kinds[move];
                    var allowed = (LiveJob == SessionJob.None || LiveJob == SessionJob.Detail) &&
                                  (job == SessionJob.Load || _rows == _environment);
                    Check(allowed == Session.TryStart(job, out var ticket), "Wrong decision about " + job);
                    if (!allowed) return;
                    _running[ticket] = job;
                    _live = ticket;
                    _liveEnvironment = _environment;
                }
                else if (move == 4)
                {
                    _environment++;
                    Session.ConnectionSwitched();
                }
                else if (move == 5)
                {
                    if (LiveJob == SessionJob.Detail) _live = null;
                    Session.CancelDetail();
                }
                else
                {
                    // Workers of replaced jobs go on in the background and end at any time.
                    var tickets = _running.Keys.OrderBy(t => t).ToList();
                    var n = (move - 6) % 3;
                    if (n >= tickets.Count) return;
                    var ticket = tickets[n];
                    var succeeded = move < 9;
                    var usable = succeeded && ticket == _live && _liveEnvironment == _environment;
                    Check(usable == Session.End(ticket, succeeded), "Wrong decision about a result");
                    if (usable && LiveJob == SessionJob.Load) _rows = _environment;
                    if (ticket == _live) _live = null;
                    _running.Remove(ticket);
                    Check(!Session.IsCurrent(ticket) && !Session.IsValid(ticket), "A job goes on after its end");
                }

                Check(Session.Job == LiveJob, "Wrong job");
                Check(Session.Phase == (_rows == null ? SessionPhase.Empty : _rows == _environment ? SessionPhase.Ready : SessionPhase.Stale), "Wrong phase");
                foreach (var ticket in _running.Keys)
                {
                    Check(Session.IsCurrent(ticket) == (ticket == _live), "Wrong current job");
                    Check(Session.IsValid(ticket) == (ticket == _live && _liveEnvironment == _environment), "Wrong valid job");
                }
            }

            private static void Check(bool holds, string message)
            {
                if (!holds) Assert.Fail(message);
            }
        }

        [Fact]
        public void EveryOrderOfFiveEvents_NeverMixesEnvironmentsOrOverlapsJobs()
        {
            const int moves = 12, length = 5;
            var phases = new HashSet<SessionPhase>();
            for (var code = 0; code < (int)Math.Pow(moves, length); code++)
            {
                var world = new World();
                for (int i = 0, rest = code; i < length; i++, rest /= moves)
                    world.Do(rest % moves);
                phases.Add(world.Session.Phase);
            }
            Assert.Equal(3, phases.Count);
        }

        [Fact]
        public void RandomLongRuns_KeepTheSameRules()
        {
            var random = new Random(1);
            for (var run = 0; run < 2000; run++)
            {
                var world = new World();
                for (var i = 0; i < 60; i++) world.Do(random.Next(12));
            }
        }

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
