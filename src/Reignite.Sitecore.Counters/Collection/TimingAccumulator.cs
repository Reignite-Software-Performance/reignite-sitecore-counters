namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// Sum, count and failure count of timings recorded between two collection ticks. Written from
    /// request / event threads, drained by the collector.
    /// </summary>
    /// <remarks>
    /// A lock, not three Interlocked fields: separate atomics let a Record straddle a Drain, so a tick
    /// could report a count without its time (a mean of 0) and lose the time from the next. Contention
    /// is negligible: one short critical section per publish, query or session stage.
    /// </remarks>
    internal sealed class TimingAccumulator
    {
        private readonly object _gate = new object();
        private long _count;
        private long _failures;
        private double _totalMs;

        public void Record(double elapsedMs, bool failed = false)
        {
            lock (_gate)
            {
                _count++;
                _totalMs += elapsedMs;
                if (failed)
                {
                    _failures++;
                }
            }
        }

        public void RecordFailureOnly()
        {
            lock (_gate)
            {
                _failures++;
            }
        }

        /// <summary>Takes this tick's totals and resets them.</summary>
        public TimingSnapshot Drain()
        {
            lock (_gate)
            {
                var snapshot = new TimingSnapshot(_count, _failures, _totalMs);
                _count = 0;
                _failures = 0;
                _totalMs = 0;
                return snapshot;
            }
        }
    }

    internal readonly struct TimingSnapshot
    {
        public TimingSnapshot(long count, long failures, double totalMs)
        {
            Count = count;
            Failures = failures;
            TotalMs = totalMs;
        }

        public long Count { get; }

        public long Failures { get; }

        public double TotalMs { get; }

        /// <summary>Mean, or null when nothing was recorded (a mean of nothing is not zero).</summary>
        public double? MeanMs => Count == 0 ? (double?)null : TotalMs / Count;
    }
}
