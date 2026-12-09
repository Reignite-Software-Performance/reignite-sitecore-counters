using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>Tests that touch the static <c>Timings</c> accumulators must not run in parallel.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class TimingsCollection
    {
        public const string Name = "timings";
    }
}
