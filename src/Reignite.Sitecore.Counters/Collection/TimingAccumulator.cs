using System.Threading;

namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// Thread-safe sum, count and failure count of timings recorded between two collection ticks.
    /// Written from request / event threads, drained by the collector.
    /// </summary>
    internal sealed class TimingAccumulator
    {
        private long _count;
        private long _failures;
        private long _sumMicros;

        public void Record(double elapsedMs, bool failed = false)
        {
            Interlocked.Increment(ref _count);
            Interlocked.Add(ref _sumMicros, (long)(elapsedMs * 1000d));
            if (failed)
            {
                Interlocked.Increment(ref _failures);
            }
        }

        public void RecordFailureOnly() => Interlocked.Increment(ref _failures);

        /// <summary>Takes this tick's totals and resets them.</summary>
        public TimingSnapshot Drain()
        {
            var count = Interlocked.Exchange(ref _count, 0);
            var failures = Interlocked.Exchange(ref _failures, 0);
            var sum = Interlocked.Exchange(ref _sumMicros, 0);
            return new TimingSnapshot(count, failures, sum / 1000d);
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
