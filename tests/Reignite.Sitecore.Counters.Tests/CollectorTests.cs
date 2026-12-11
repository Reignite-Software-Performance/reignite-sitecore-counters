using System;
using System.Linq;
using Reignite.Sitecore.Counters.Collection;
using Reignite.Sitecore.Counters.Configuration;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    [Collection(TimingsCollection.Name)]
    public class CollectorTests : IDisposable
    {
        private readonly CapturingLog _log = new CapturingLog();
        private readonly ILogWriter _original;

        public CollectorTests()
        {
            _original = CountersLog.Writer;
            CountersLog.Writer = _log;
        }

        public void Dispose() => CountersLog.Writer = _original;

        [Fact]
        public void A_failing_probe_does_not_stop_the_others_and_is_logged_once_per_message()
        {
            var sink = new CapturingSink();
            var collector = new MetricCollector(new[]
            {
                new DelegateProbe("broken", _ => throw new InvalidOperationException("boom")),
                new DelegateProbe("fine", s => s.Write("cache-hit-rate", 1)),
            }, sink);

            collector.Tick();
            collector.Tick();
            collector.Tick();

            Assert.Equal(3, sink.Writes.Count);
            Assert.Single(_log.Warnings, w => w.Contains("'broken'"));
        }

        [Fact]
        public void A_probe_reading_a_member_this_Sitecore_lacks_is_disabled()
        {
            var calls = 0;
            var collector = new MetricCollector(new[]
            {
                new DelegateProbe("old", _ => { calls++; throw new MissingMethodException("Sitecore.Jobs.JobManager", "GetJobs"); }),
            }, new CapturingSink());

            collector.Tick();
            collector.Tick();

            Assert.Equal(1, calls);
            Assert.Contains(_log.Warnings, w => w.Contains("disabled"));
        }

        [Fact]
        public void Settings_parse_with_defaults_and_overrides()
        {
            var defaults = CountersSettings.Parse(_ => null);
            Assert.True(defaults.Enabled);
            Assert.Equal(TimeSpan.FromSeconds(10), defaults.Interval);
            Assert.Equal(new[] { "core", "master", "web" }, defaults.EventQueueDatabases);

            var custom = CountersSettings.Parse(name =>
                name == CountersSettings.EnabledSetting ? "false"
                : name == CountersSettings.IntervalSetting ? "30"
                : name == CountersSettings.EventQueueDatabasesSetting ? " web | core " : null);
            Assert.False(custom.Enabled);
            Assert.Equal(TimeSpan.FromSeconds(30), custom.Interval);
            Assert.Equal(new[] { "web", "core" }, custom.EventQueueDatabases);

            Assert.Equal(TimeSpan.FromSeconds(10), CountersSettings.Parse(n => n == CountersSettings.IntervalSetting ? "0" : null).Interval);
            Assert.Empty(CountersSettings.Parse(n => n == CountersSettings.EventQueueDatabasesSetting ? "" : null).EventQueueDatabases);
        }

        [Fact]
        public void Disabled_by_setting_starts_nothing_and_says_why()
        {
            var built = false;
            var collectors = Hooks.StartCollector.Start(
                new CountersSettings { Enabled = false },
                _ => { built = true; return Array.Empty<IProbe>(); },
                _ => { built = true; return Array.Empty<IProbe>(); });
            Assert.Empty(collectors);
            Assert.False(built);
            Assert.Contains(_log.Infos, i => i.Contains(CountersSettings.EnabledSetting));
        }
    }
}
