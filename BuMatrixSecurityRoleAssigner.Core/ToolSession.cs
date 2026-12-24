namespace BuMatrixSecurityRoleAssigner.Core
{
    public enum SessionPhase
    {
        /// <summary>Nothing loaded yet.</summary>
        Empty,
        /// <summary>The rows belong to the current connection.</summary>
        Ready,
        /// <summary>The connection was switched. Only a load may follow.</summary>
        Stale
    }

    public enum SessionJob
    {
        None,
        Load,
        Read,
        /// <summary>Reads one record. Any newer job replaces it, and its late answer is dropped.</summary>
        Detail,
        Write
    }

    /// <summary>
    /// Which connection the rows belong to, and what is running, as a plain state machine so that
    /// every order of events can be tested (ToolSessionTests). XrmToolBox itself guards neither:
    /// WorkAsync starts a new worker per call without locking the plugin, and a switched connection
    /// only shows as a ConnectionUpdated event.
    /// <para>
    /// Empty -- load ends well --> Ready -- connection switched --> Stale -- load ends well --> Ready.
    /// Load, Read and Write exclude each other. A switch makes the running job invalid: it still has
    /// to end, but nothing it brings may be shown.
    /// </para>
    /// <para>
    /// Only used on the UI thread. The same file is in all three XrmToolBox role tools; the PPTB
    /// versions have it as src/domain/session.ts.
    /// </para>
    /// </summary>
    public sealed class ToolSession
    {
        private bool _valid;

        /// <summary>Number of the newest job. Never reused.</summary>
        private int _ticket;

        public SessionPhase Phase { get; private set; } = SessionPhase.Empty;

        public SessionJob Job { get; private set; } = SessionJob.None;

        public bool MayStart(SessionJob job) =>
            job != SessionJob.None &&
            (Job == SessionJob.None || Job == SessionJob.Detail) &&
            (job == SessionJob.Load || Phase == SessionPhase.Ready);

        /// <summary>Starts a job, or returns false if something else is running or the rows are not usable.</summary>
        public bool TryStart(SessionJob job, out int ticket)
        {
            ticket = 0;
            if (!MayStart(job)) return false;
            Job = job;
            _valid = true;
            ticket = ++_ticket;
            return true;
        }

        public void ConnectionSwitched()
        {
            if (Phase != SessionPhase.Empty) Phase = SessionPhase.Stale;
            _valid = false;
        }

        /// <summary>Whether this job has neither ended nor been replaced.</summary>
        public bool IsCurrent(int ticket) => Job != SessionJob.None && ticket == _ticket;

        /// <summary>Whether this job is current and its connection has not been switched since it started.</summary>
        public bool IsValid(int ticket) => IsCurrent(ticket) && _valid;

        /// <summary>
        /// Ends a job. Returns whether its result may be shown. False for one that was replaced, that
        /// failed, or whose connection was switched meanwhile.
        /// </summary>
        public bool End(int ticket, bool succeeded)
        {
            if (!IsCurrent(ticket)) return false;
            var usable = succeeded && _valid;
            if (usable && Job == SessionJob.Load) Phase = SessionPhase.Ready;
            Job = SessionJob.None;
            return usable;
        }

        /// <summary>Drops a running detail, for when the user has moved on.</summary>
        public void CancelDetail()
        {
            if (Job == SessionJob.Detail) Job = SessionJob.None;
        }
    }
}
