using System;
using System.Collections.Generic;
using System.Linq;

namespace Reignite.Sitecore.Counters.Configuration
{
    /// <summary>
    /// Settings, read from Sitecore settings (<c>&lt;setting name="Reignite.Counters.*"&gt;</c> in the
    /// package's config patch; override with a later patch).
    /// </summary>
    internal sealed class CountersSettings
    {
        public const string EnabledSetting = "Reignite.Counters.Enabled";
        public const string IntervalSetting = "Reignite.Counters.IntervalSeconds";
        public const string EventQueueDatabasesSetting = "Reignite.Counters.EventQueueDatabases";
        public const string EventQueueIntervalSetting = "Reignite.Counters.EventQueueIntervalSeconds";

        public bool Enabled { get; set; } = true;

        public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(10);

        public IReadOnlyList<string> EventQueueDatabases { get; set; } = new[] { "core", "master", "web" };

        /// <summary>The event-queue probe queries SQL, so it runs on its own slower timer.</summary>
        public TimeSpan EventQueueInterval { get; set; } = TimeSpan.FromSeconds(60);

        public static CountersSettings FromSitecore() => Parse(name => global::Sitecore.Configuration.Settings.GetSetting(name));

        /// <summary>Parses from a setting lookup (null / empty = default). Separated for tests.</summary>
        public static CountersSettings Parse(Func<string, string?> get)
        {
            var settings = new CountersSettings();

            if (bool.TryParse(get(EnabledSetting), out var enabled))
            {
                settings.Enabled = enabled;
            }

            // Floor of 1 s: anything faster costs more than it tells.
            if (int.TryParse(get(IntervalSetting), out var seconds) && seconds >= 1)
            {
                settings.Interval = TimeSpan.FromSeconds(seconds);
            }

            // Floor of 10 s: it is a SQL query against a database every CD shares.
            if (int.TryParse(get(EventQueueIntervalSetting), out var queueSeconds) && queueSeconds >= 10)
            {
                settings.EventQueueInterval = TimeSpan.FromSeconds(queueSeconds);
            }

            var databases = get(EventQueueDatabasesSetting);
            if (databases != null)
            {
                settings.EventQueueDatabases = databases
                    .Split(new[] { '|', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(d => d.Trim())
                    .Where(d => d.Length > 0)
                    .ToArray();
            }

            return settings;
        }
    }
}
