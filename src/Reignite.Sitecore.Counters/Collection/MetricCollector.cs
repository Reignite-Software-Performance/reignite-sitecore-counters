using System;
using System.Collections.Generic;
using System.Threading;

namespace Reignite.Sitecore.Counters.Collection
{
    /// <summary>
    /// Reads every probe on a timer and writes the results to the sink.
    /// </summary>
    /// <remarks>
    /// Each probe is isolated: one that throws is logged (once per distinct message, so a broken probe
    /// cannot flood the log every ten seconds) and the others still report. A probe that throws
    /// <see cref="MissingMemberException"/> or <see cref="TypeLoadException"/> is running against a
    /// Sitecore version it does not support; it is logged and disabled for the life of the process.
    /// Ticks never overlap: a tick that is still running when the next is due skips that one.
    /// </remarks>
    internal sealed class MetricCollector : IDisposable
    {
        private readonly IReadOnlyList<IProbe> _probes;
        private readonly IMetricSink _sink;
        private readonly HashSet<string> _disabled = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _lastError = new Dictionary<string, string>(StringComparer.Ordinal);
        private Timer? _timer;
        private int _running;

        public MetricCollector(IReadOnlyList<IProbe> probes, IMetricSink sink)
        {
            _probes = probes;
            _sink = sink;
        }

        public void Start(TimeSpan interval)
        {
            _timer = new Timer(_ => Tick(), null, interval, interval);
            CountersLog.Info("collector started: " + _probes.Count + " probe(s), every " + interval.TotalSeconds + " s.");
        }

        /// <summary>One collection pass. Public so tests can drive it without a timer.</summary>
        public void Tick()
        {
            if (Interlocked.Exchange(ref _running, 1) == 1)
            {
                return;
            }

            try
            {
                foreach (var probe in _probes)
                {
                    if (_disabled.Contains(probe.Name))
                    {
                        continue;
                    }

                    try
                    {
                        probe.Collect(_sink);
                        _lastError.Remove(probe.Name);
                    }
                    catch (Exception ex) when (ex is MissingMemberException || ex is TypeLoadException)
                    {
                        _disabled.Add(probe.Name);
                        CountersLog.Warn("probe '" + probe.Name + "' disabled: this Sitecore version does not have a member it reads.", ex);
                    }
                    catch (Exception ex)
                    {
                        if (!_lastError.TryGetValue(probe.Name, out var last) || last != ex.Message)
                        {
                            _lastError[probe.Name] = ex.Message;
                            CountersLog.Warn("probe '" + probe.Name + "' failed; it will be retried every tick and logged again only if the error changes.", ex);
                        }
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        }

        public void Dispose()
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
