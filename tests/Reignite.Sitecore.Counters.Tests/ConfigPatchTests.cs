using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Reignite.Sitecore.Counters.Configuration;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>
    /// The config patches name types, methods and properties by string. A typo there is a hook
    /// Sitecore silently never calls (or a startup error), so every reference is checked against the
    /// real assemblies.
    /// </summary>
    public class ConfigPatchTests
    {
        private static readonly string Source = BuildPaths.Metadata("SourceDirectory");

        private static readonly Assembly[] Assemblies =
        {
            typeof(StartCollector).Assembly,
            typeof(SolrTimingRequestFactory).Assembly,
            typeof(XConnectTimingHandler).Assembly,
        };

        private static string MainPatch => Path.Combine(Source, "Reignite.Sitecore.Counters", "content", "App_Config", "Include", "zzz.Reignite", "Reignite.Sitecore.Counters.config");

        private static string SolrPatch => Path.Combine(Source, "Reignite.Sitecore.Counters.Solr", "content", "App_Config", "Include", "zzz.Reignite", "Reignite.Sitecore.Counters.Solr.config");

        public static TheoryData<string> PatchFiles() => new TheoryData<string> { MainPatch, SolrPatch };

        [Theory]
        [MemberData(nameof(PatchFiles))]
        public void Every_type_method_and_property_the_patch_names_exists(string file)
        {
            var document = XDocument.Load(file);
            var typed = document.Descendants().Where(e => e.Attribute("type") != null).ToList();
            Assert.NotEmpty(typed);

            foreach (var element in typed)
            {
                var parts = element.Attribute("type")!.Value.Split(',').Select(p => p.Trim()).ToArray();
                var assembly = Assemblies.SingleOrDefault(a => a.GetName().Name == parts[1]);
                Assert.True(assembly != null, parts[1] + " is not one of this repository's assemblies");
                var type = assembly!.GetType(parts[0], throwOnError: false);
                Assert.True(type != null, parts[0] + " does not exist in " + parts[1]);
                Assert.True(type!.IsPublic, parts[0] + " must be public for Sitecore's factory");
                Assert.NotNull(type.GetConstructor(Type.EmptyTypes));

                var method = element.Attribute("method")?.Value ?? (element.Name.LocalName == "processor" ? "Process" : null);
                if (method != null)
                {
                    Assert.True(type.GetMethod(method) != null, parts[0] + "." + method + " does not exist");
                }

                foreach (var property in element.Elements())
                {
                    Assert.True(type.GetProperty(property.Name.LocalName) != null, parts[0] + " has no property " + property.Name.LocalName);
                }
            }
        }

        [Fact]
        public void Commented_out_properties_in_the_Solr_patch_exist_too()
        {
            // The Solr patch documents Username / Password / InnerFactoryType as comments; a renamed
            // property would leave a customer uncommenting something that silently does nothing.
            var comments = XDocument.Load(SolrPatch).DescendantNodes().OfType<XComment>()
                .Select(c => c.Value.Trim())
                .Where(c => c.StartsWith("<") && !c.StartsWith("<!"))
                .Select(c => XElement.Parse(c).Name.LocalName)
                .ToList();
            Assert.Equal(new[] { "Username", "Password", "InnerFactoryType" }, comments);
            foreach (var name in comments)
            {
                Assert.NotNull(typeof(SolrTimingRequestFactory).GetProperty(name));
            }
        }

        [Fact]
        public void Settings_in_the_patch_are_the_ones_the_code_reads()
        {
            var names = XDocument.Load(MainPatch).Descendants("setting").Select(s => s.Attribute("name")!.Value).OrderBy(n => n).ToList();
            var expected = new[]
            {
                CountersSettings.EnabledSetting, CountersSettings.IntervalSetting,
                CountersSettings.EventQueueDatabasesSetting, CountersSettings.EventQueueIntervalSetting,
            }.OrderBy(n => n).ToList();
            Assert.Equal(expected, names);
        }

        [Fact]
        public void Main_patch_wires_initialize_and_the_publish_and_indexing_events()
        {
            var document = XDocument.Load(MainPatch);
            Assert.Single(document.Descendants("initialize").Elements("processor"));
            var events = document.Descendants("event").Select(e => e.Attribute("name")!.Value).ToList();
            Assert.Equal(new[] { "publish:begin", "publish:end", "publish:fail", "indexing:start", "indexing:end" }, events);
        }

        [Fact]
        public void Main_package_does_not_reference_the_opt_in_dependencies()
        {
            // The point of the split: a site without SolrNet or xConnect never has a type in bin that
            // cannot load.
            var references = typeof(StartCollector).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
            Assert.DoesNotContain("SolrNet", references);
            Assert.DoesNotContain("Sitecore.Xdb.Common.Web", references);
            Assert.DoesNotContain("System.Net.Http", references);
        }
    }
}
