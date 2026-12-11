using System;
using System.Diagnostics.Tracing;

namespace Reignite.Sitecore.Counters.Telemetry
{
    /// <summary>
    /// The <c>Reignite.Sitecore</c> EventSource. On .NET Framework there is no EventCounter, so every
    /// measurement is one raw event: <c>Metric(string name, double value)</c>, event id 1.
    /// </summary>
    /// <remarks>
    /// Wire contract (what a collector decodes): event id <see cref="MetricEventId"/>, two payload
    /// fields in this order - <c>name</c> (string, a <see cref="CounterNames"/> constant) and
    /// <c>value</c> (double). One event per counter per collection tick. Self-describing format, the
    /// same as the Reignite Optimizely .NET Framework bridge, so one decoder serves both.
    /// </remarks>
    [EventSource(Name = CounterNames.EventSourceName)]
    internal sealed class SitecoreEventSource : EventSource
    {
        /// <summary>The event id of <see cref="Metric"/>. Part of the wire contract.</summary>
        public const int MetricEventId = 1;

        /// <summary>Process-wide instance. An EventSource name may be registered once per process.</summary>
        public static readonly SitecoreEventSource Log = new SitecoreEventSource();

        private SitecoreEventSource() : base(EventSourceSettings.EtwSelfDescribingEventFormat)
        {
        }

        /// <summary>
        /// Writes one measurement.
        /// </summary>
        /// <remarks>
        /// WriteEventCore, not <c>WriteEvent(1, name, value)</c>: there is no (string, double)
        /// overload, so that call binds to <c>params object[]</c> and allocates and boxes on every
        /// measurement. The payload shape still comes from this method's signature.
        /// </remarks>
        [Event(MetricEventId, Level = EventLevel.Informational, Message = "{0} = {1}")]
        public unsafe void Metric(string name, double value)
        {
            if (!IsEnabled())
            {
                return;
            }

            var text = name ?? string.Empty;
            fixed (char* pName = text)
            {
                var data = stackalloc EventData[2];
                data[0].DataPointer = (IntPtr)pName;
                data[0].Size = checked((text.Length + 1) * sizeof(char));
                data[1].DataPointer = (IntPtr)(&value);
                data[1].Size = sizeof(double);
                WriteEventCore(MetricEventId, 2, data);
            }
        }
    }
}
