using System.Linq;
using System.Text.RegularExpressions;
using Reignite.Sitecore.Counters.Telemetry;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>The naming convention, enforced: lowercase kebab-case, a known area prefix, the branded source.</summary>
    public class NamingConventionTests
    {
        private static readonly Regex Kebab = new Regex("^[a-z][a-z0-9]*(-[a-z0-9]+)+$");

        public static TheoryData<string> AllNames()
        {
            var data = new TheoryData<string>();
            foreach (var name in CounterNames.Platform.Concat(CounterNames.RenderingHostCounters))
            {
                data.Add(name);
            }

            return data;
        }

        [Theory]
        [MemberData(nameof(AllNames))]
        public void Name_is_kebab_case_with_a_known_area_prefix(string name)
        {
            Assert.Matches(Kebab, name);
            Assert.Contains(CounterNames.AreaPrefixes, prefix => name.StartsWith(prefix));
        }

        [Theory]
        [MemberData(nameof(AllNames))]
        public void Name_carries_a_unit_suffix(string name)
        {
            Assert.True(
                name.EndsWith("-ms") || name.EndsWith("-count") || name.EndsWith("-hit-rate") || name.EndsWith("-bytes"),
                name + " has no unit suffix (-ms, -count, -hit-rate, -bytes)");
        }

        [Fact]
        public void Source_and_meter_names_are_the_published_contract()
        {
            Assert.Equal("Reignite.Sitecore", CounterNames.EventSourceName);
            Assert.Equal("Reignite.Sitecore.RenderingHost", CounterNames.MeterName);
        }

        [Fact]
        public void Names_are_unique_and_each_belongs_to_exactly_one_package()
        {
            var all = CounterNames.Platform.Concat(CounterNames.RenderingHostCounters).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }

        [Fact]
        public void Every_constant_is_published_by_a_package()
        {
            // Every public const string on the nested area classes must appear in a published list:
            // a name defined but never published is a dashboard tile that will never fill.
            var constants = typeof(CounterNames).GetNestedTypes()
                .SelectMany(t => t.GetFields())
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetRawConstantValue())
                .ToList();
            var published = CounterNames.Platform.Concat(CounterNames.RenderingHostCounters).ToList();
            Assert.Empty(constants.Except(published));
            Assert.Empty(published.Except(constants));
        }
    }
}
