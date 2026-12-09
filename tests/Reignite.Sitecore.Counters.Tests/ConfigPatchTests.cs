using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Reignite.Sitecore.Counters.Configuration;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>
    /// The config patches name types and methods by string. A typo there is a hook Sitecore silently
    /// never calls (or a startup error), so every reference is checked against the real assembly.
    /// </summary>
    public class ConfigPatchTests
    {
        private static readonly string Directory = BuildPaths.Metadata("ConfigPatchDirectory");

        public static TheoryData<string> PatchFiles()
        {
            var data = new TheoryData<string>();
            foreach (var file in System.IO.Directory.GetFiles(Directory))
            {
                data.Add(Path.GetFileName(file));
            }

            return data;
        }

        [Theory]
        [MemberData(nameof(PatchFiles))]
        public void Every_type_and_method_the_patch_names_exists(string file)
        {
            var document = XDocument.Load(Path.Combine(Directory, file));
            var assembly = typeof(StartCollector).Assembly;
            var typed = document.Descendants().Where(e => e.Attribute("type") != null).ToList();
            Assert.NotEmpty(typed);

            foreach (var element in typed)
            {
                var parts = element.Attribute("type")!.Value.Split(',').Select(p => p.Trim()).ToArray();
                Assert.Equal(assembly.GetName().Name, parts[1]);
                var type = assembly.GetType(parts[0], throwOnError: false);
                Assert.True(type != null, parts[0] + " does not exist");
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
        public void Settings_in_the_patch_are_the_ones_the_code_reads()
        {
            var document = XDocument.Load(Path.Combine(Directory, "Reignite.Sitecore.Counters.config"));
            var names = document.Descendants("setting").Select(s => s.Attribute("name")!.Value).OrderBy(n => n).ToList();
            Assert.Equal(new[] { CountersSettings.EnabledSetting, CountersSettings.EventQueueDatabasesSetting, CountersSettings.IntervalSetting }.OrderBy(n => n), names);
        }

        [Fact]
        public void Default_patch_wires_initialize_and_the_publish_and_indexing_events()
        {
            var document = XDocument.Load(Path.Combine(Directory, "Reignite.Sitecore.Counters.config"));
            Assert.Single(document.Descendants("initialize").Elements("processor"));
            var events = document.Descendants("event").Select(e => e.Attribute("name")!.Value).ToList();
            Assert.Equal(new[] { "publish:begin", "publish:end", "publish:fail", "indexing:start", "indexing:end" }, events);
        }

        [Fact]
        public void Solr_patch_ships_disabled()
        {
            Assert.True(File.Exists(Path.Combine(Directory, "Reignite.Sitecore.Counters.Solr.config.disabled")));
            Assert.False(File.Exists(Path.Combine(Directory, "Reignite.Sitecore.Counters.Solr.config")));
        }
    }
}
