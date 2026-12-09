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
    /// persists that stamp every <c>EventQueue.PersistStampInterval</c>, so the backlog reads a few
    /// events high between saves.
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
        // Stamp is a SQL Server rowversion; the persisted value is its 64-bit sequence. CAST(bigint AS
        // BINARY(8)) is big-endian, which orders the same way as rowversion. Created is UTC.
        private const string BacklogSql =
            "SELECT COUNT_BIG(*), MIN([Created]) FROM [EventQueue] WITH (NOLOCK) WHERE [Stamp] > CAST(@stamp AS BINARY(8))";

        private readonly IReadOnlyList<string> _databases;
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public SitecoreEventQueueBacklogSource(IReadOnlyList<string> databases) => _databases = databases;

        public DateTime UtcNow => DateTime.UtcNow;

        public IEnumerable<EventQueueBacklog> GetBacklogs()
        {
            foreach (var name in _databases)
            {
                var backlog = Read(name);
                if (backlog.HasValue)
                {
                    yield return backlog.Value;
                }
            }
        }

        private EventQueueBacklog? Read(string name)
        {
            var database = global::Sitecore.Configuration.Factory.GetDatabase(name, false);
            if (database == null)
            {
                SkipOnce(name, "no such database on this server");
                return null;
            }

            var connection = ConfigurationManager.ConnectionStrings[database.ConnectionStringName]?.ConnectionString;
            if (string.IsNullOrEmpty(connection))
            {
                SkipOnce(name, "connection string '" + database.ConnectionStringName + "' is not a SQL connection string in ConnectionStrings.config");
                return null;
            }

            var stampText = database.PropertyStore?.GetStringValue("EQStamp_" + global::Sitecore.Configuration.Settings.InstanceName);
            if (!long.TryParse(stampText, out var stamp))
            {
                SkipOnce(name, "this instance has not persisted an event queue stamp yet");
                return null;
            }

            using (var sql = new SqlConnection(connection))
            using (var command = new SqlCommand(BacklogSql, sql))
            {
                command.Parameters.AddWithValue("@stamp", stamp);
                command.CommandTimeout = 5;
                sql.Open();
                using (var reader = command.ExecuteReader())
                {
                    reader.Read();
                    var count = reader.GetInt64(0);
                    DateTime? oldest = reader.IsDBNull(1) ? (DateTime?)null : DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc);
                    return new EventQueueBacklog(name, count, oldest);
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
