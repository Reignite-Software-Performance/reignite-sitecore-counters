using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using Reignite.Sitecore.Counters.Telemetry;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>The wire contract a collector decodes: source name, event id 1, payload (name, value).</summary>
    public class EventSourceTests
    {
        [Fact]
        public void Metric_is_event_1_with_name_then_value()
        {
            using (var listener = new Listener())
            {
                SitecoreEventSource.Log.Metric(CounterNames.Cache.HitRate, 87.5);

                var written = listener.Events.Single(e => (string)e.Payload![0]! == CounterNames.Cache.HitRate);
                Assert.Equal(SitecoreEventSource.MetricEventId, written.EventId);
                Assert.Equal(1, written.EventId);
                Assert.Equal(new[] { "name", "value" }, written.PayloadNames);
                Assert.Equal(87.5, (double)written.Payload![1]!);
            }
        }

        [Fact]
        public void Source_is_named_Reignite_Sitecore_and_constructs_cleanly()
        {
            Assert.Equal("Reignite.Sitecore", SitecoreEventSource.Log.Name);
            // An EventSource whose manifest is invalid swallows the error and never writes.
            Assert.Null(SitecoreEventSource.Log.ConstructionException);
        }

        private sealed class Listener : EventListener
        {
            public List<EventWrittenEventArgs> Events { get; } = new List<EventWrittenEventArgs>();

            protected override void OnEventSourceCreated(EventSource source)
            {
                if (source.Name == CounterNames.EventSourceName)
                {
                    EnableEvents(source, EventLevel.Verbose);
                }
            }

            protected override void OnEventWritten(EventWrittenEventArgs eventData)
            {
                lock (Events)
                {
                    Events.Add(eventData);
                }
            }
        }
    }
}
