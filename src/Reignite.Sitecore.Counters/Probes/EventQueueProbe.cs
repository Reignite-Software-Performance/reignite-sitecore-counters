using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.Probes
{
    /// <summary>
    /// How far behind this server is in processing the event queue: the number of events newer than
    /// the last one it processed, and how old the oldest of those is. On a CD server a growing backlog
    /// means stale content and cache clears that have not happened yet.
    /// </summary>
    /// <remarks>
    /// <c>IEventQueue.GetQueuedEventCount()</c> is NOT this: it is <c>SELECT COUNT(*)</c> of the whole
    /// table. The backlog is computed from this instance's persisted stamp,
    /// <c>EQStamp_&lt;InstanceName&gt;</c> in the database property store (verified 9.0 - 10.4). Sitecore
    /// persists that stamp only when processing runs after <c>EventQueue.PersistStampInterval</c>
    /// (default 10 s), so on a HEALTHY server the backlog reads roughly "event rate x 10 s" and the lag
    /// saw-tooths between 0 and about 12 s; during a large publish that can be hundreds of events.
    /// Alert on a sustained level well above that, not on any non-zero value. The count stops at
    /// <see cref="SitecoreEventQueueBacklogSource.BacklogCap"/>. Runs on its own, slower timer
    /// (<c>Reignite.Counters.EventQueueIntervalSeconds</c>) so a slow database cannot stall the
    /// other probes.
    /// </remarks>
    internal sealed class EventQueueProbe : IProbe
    {
        private readonly IEventQueueBacklogSource _source;

        public EventQueueProbe(IEventQueueBacklogSource source) => _source = source;

        public string Name => "eventqueue";

        public void Collect(IMetricSink sink)
        {
            long backlog = 0;
            double lagMs = 0;
            var any = false;
            foreach (var queue in _source.GetBacklogs())
            {
                any = true;
                backlog += queue.Count;
                if (queue.OldestUnprocessedUtc is DateTime oldest)
                {
                    var lag = (_source.UtcNow - oldest).TotalMilliseconds;
                    if (lag > lagMs)
                    {
                        lagMs = lag;
                    }
                }
            }

            if (!any)
            {
                return;
            }

            sink.Write(CounterNames.EventQueue.BacklogCount, backlog);
            sink.Write(CounterNames.EventQueue.LagMs, lagMs);
        }
    }

    internal readonly struct EventQueueBacklog
    {
        public EventQueueBacklog(string database, long count, DateTime? oldestUnprocessedUtc)
        {
            Database = database;
            Count = count;
            OldestUnprocessedUtc = oldestUnprocessedUtc;
        }

        public string Database { get; }

        public long Count { get; }

        public DateTime? OldestUnprocessedUtc { get; }
    }

    internal interface IEventQueueBacklogSource
    {
        DateTime UtcNow { get; }

        IEnumerable<EventQueueBacklog> GetBacklogs();
    }

    internal sealed class SitecoreEventQueueBacklogSource : IEventQueueBacklogSource
    {
        /// <summary>The backlog count stops at this; beyond it, "very behind" is all that matters.</summary>
        internal const int BacklogCap = 10000;

        // Stamp is a SQL Server rowversion; the persisted value is its 64-bit sequence. CAST(bigint AS
        // BINARY(8)) is big-endian and orders like rowversion - Sitecore's own query does the same.
        // Two cheap statements rather than COUNT + MIN over the whole backlog: the oldest unprocessed
        // event is the first by Stamp, and the count is capped so a huge backlog costs a bounded scan.
        private const string BacklogSql =
            "SELECT TOP (1) [Created] FROM [EventQueue] WITH (NOLOCK) WHERE [Stamp] > CAST(@stamp AS BINARY(8)) ORDER BY [Stamp];" +
            "SELECT COUNT_BIG(*) FROM (SELECT TOP (@cap) 1 AS [x] FROM [EventQueue] WITH (NOLOCK) WHERE [Stamp] > CAST(@stamp AS BINARY(8))) AS [q];";

        private readonly IReadOnlyList<string> _databases;
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastError = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SitecoreEventQueueBacklogSource(IReadOnlyList<string> databases) => _databases = databases;

        public DateTime UtcNow => DateTime.UtcNow;

        public IEnumerable<EventQueueBacklog> GetBacklogs()
        {
            // Materialized, each database isolated: one that throws (a NullPropertyStore, SQL down)
            // must not lose the others for this tick.
            var backlogs = new List<EventQueueBacklog>();
            foreach (var name in _databases)
            {
                try
                {
                    var backlog = Read(name);
                    if (backlog.HasValue)
                    {
                        backlogs.Add(backlog.Value);
                    }

                    _lastError.Remove(name);
                }
                catch (Exception ex)
                {
                    if (!_lastError.TryGetValue(name, out var last) || last != ex.Message)
                    {
                        _lastError[name] = ex.Message;
                        CountersLog.Warn("event queue backlog for '" + name + "' could not be read; retried next tick, logged again only if the error changes.", ex);
                    }
                }
            }

            return backlogs;
        }

        private EventQueueBacklog? Read(string name)
        {
            var database = global::Sitecore.Configuration.Factory.GetDatabase(name, false);
            if (database == null)
            {
                SkipOnce(name, "no such database on this server");
                return null;
            }

            var configured = ConfigurationManager.ConnectionStrings[database.ConnectionStringName]?.ConnectionString;
            if (string.IsNullOrEmpty(configured))
            {
                SkipOnce(name, "connection string '" + database.ConnectionStringName + "' is not in ConnectionStrings.config");
                return null;
            }

            var stampText = database.PropertyStore?.GetStringValue("EQStamp_" + global::Sitecore.Configuration.Settings.InstanceName);
            if (!long.TryParse(stampText, out var stamp))
            {
                SkipOnce(name, "this instance has not persisted an event queue stamp yet");
                return null;
            }

            // A short connect timeout: this runs on the collector's own timer, but a SQL outage should
            // cost seconds per tick, not the default fifteen per database.
            var connection = new SqlConnectionStringBuilder(configured) { ConnectTimeout = 3 }.ConnectionString;
            using (var sql = new SqlConnection(connection))
            using (var command = new SqlCommand(BacklogSql, sql))
            {
                command.Parameters.AddWithValue("@stamp", stamp);
                command.Parameters.AddWithValue("@cap", BacklogCap);
                command.CommandTimeout = 5;
                sql.Open();
                using (var reader = command.ExecuteReader())
                {
                    DateTime? oldest = reader.Read() && !reader.IsDBNull(0)
                        ? DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc)
                        : (DateTime?)null;
                    reader.NextResult();
                    reader.Read();
                    return new EventQueueBacklog(name, reader.GetInt64(0), oldest);
                }
            }
        }

        private void SkipOnce(string database, string reason)
        {
            if (_reported.Add(database))
            {
                CountersLog.Info("event queue backlog for '" + database + "' is not measured: " + reason + ".");
            }
        }
    }
}
