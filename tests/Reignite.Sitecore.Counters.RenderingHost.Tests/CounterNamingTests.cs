using System.Text.RegularExpressions;
using Reignite.Sitecore.Counters.Telemetry;

namespace Reignite.Sitecore.Counters.RenderingHost.Tests;

public sealed class CounterNamingTests
{
    private static readonly Regex Kebab = new("^[a-z][a-z0-9]*(-[a-z0-9]+)+$", RegexOptions.CultureInvariant);

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (var name in CounterNames.RenderingHostCounters)
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Name_is_lowercase_kebab_case(string name) => Assert.Matches(Kebab, name);

    [Theory]
    [MemberData(nameof(Names))]
    public void Name_starts_with_a_known_area_prefix(string name) =>
        Assert.Contains(CounterNames.AreaPrefixes, prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(Names))]
    public void Name_has_a_unit_suffix(string name) =>
        Assert.True(name.EndsWith("-ms", StringComparison.Ordinal) || name.EndsWith("-count", StringComparison.Ordinal), name);

    [Fact]
    public void Names_are_unique() =>
        Assert.Equal(CounterNames.RenderingHostCounters.Count, CounterNames.RenderingHostCounters.Distinct().Count());

    [Fact]
    public void Source_and_meter_names_differ_so_no_subscription_collects_both()
    {
        Assert.Equal("Reignite.Sitecore", CounterNames.EventSourceName);
        Assert.Equal("Reignite.Sitecore.RenderingHost", CounterNames.MeterName);
        Assert.Equal(CounterNames.EventSourceName, Telemetry.RenderingHostEventSource.Log.Name);
        Assert.Equal(CounterNames.MeterName, Telemetry.RenderingHostMeter.Instance.Meter.Name);
    }
}
