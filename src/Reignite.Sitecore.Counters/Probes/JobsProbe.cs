using System;
using System.Collections;
using System.Reflection;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>Jobs currently running and queued (publishing, indexing, scheduled tasks all run as jobs).</summary>
    internal sealed class JobsProbe : IProbe
    {
        private readonly IJobStateSource _source;

        public JobsProbe(IJobStateSource source) => _source = source;

        public string Name => "jobs";

        public void Collect(IMetricSink sink)
        {
            var running = 0;
            var queued = 0;
            foreach (var state in _source.GetJobStates())
            {
                if (string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase))
                {
                    running++;
                }
                else if (string.Equals(state, "Queued", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(state, "Initializing", StringComparison.OrdinalIgnoreCase))
                {
                    queued++;
                }
            }

            sink.Write(CounterNames.Jobs.RunningCount, running);
            sink.Write(CounterNames.Jobs.QueuedCount, queued);
        }
    }

    internal interface IJobStateSource
    {
        /// <summary>The <c>JobState</c> name of every job the job manager knows.</summary>
        System.Collections.Generic.IEnumerable<string> GetJobStates();
    }

    /// <summary>
    /// Reads <c>Sitecore.Jobs.JobManager.GetJobs()</c> by reflection: it returns <c>Job[]</c> on 9.0 and
    /// 9.1 and <c>BaseJob[]</c> from 9.2, so a direct call compiled against 9.0 fails with
    /// MissingMethodException on every later version. Both element types expose
    /// <c>Status.State</c> (verified 9.0 and 10.4).
    /// </summary>
    internal sealed class SitecoreJobStateSource : IJobStateSource
    {
        private readonly MethodInfo _getJobs;

        public SitecoreJobStateSource()
        {
            var manager = typeof(global::Sitecore.Configuration.Settings).Assembly.GetType("Sitecore.Jobs.JobManager", throwOnError: true)!;
            _getJobs = manager.GetMethod("GetJobs", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)
                ?? throw new MissingMethodException("Sitecore.Jobs.JobManager", "GetJobs");
        }

        public System.Collections.Generic.IEnumerable<string> GetJobStates()
        {
            if (!(_getJobs.Invoke(null, null) is IEnumerable jobs))
            {
                yield break;
            }

            foreach (var job in jobs)
            {
                var status = job?.GetType().GetProperty("Status")?.GetValue(job, null);
                var state = status?.GetType().GetProperty("State")?.GetValue(status, null);
                if (state != null)
                {
                    yield return state.ToString();
                }
            }
        }
    }
}
