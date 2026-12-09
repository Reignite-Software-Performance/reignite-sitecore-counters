using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Reignite.Sitecore.Counters.Hooks;
using Reignite.Sitecore.Counters.Tests.Infrastructure;
using Xunit;

namespace Reignite.Sitecore.Counters.Tests
{
    /// <summary>
    /// The package is compiled against Sitecore 9.0 and must run on every later version. Sitecore
    /// assemblies are not strong-named, so a newer one LOADS - but a member whose signature changed
    /// fails with MissingMethodException at the moment it is called. This resolves every Sitecore
    /// member the compiled package references against the real assemblies of each supported version.
    /// </summary>
    public class BinaryCompatibilityTests
    {
        public static TheoryData<string> Versions() => new TheoryData<string> { "9.0.180604", "9.3.0", "10.0.0", "10.4.0" };

        [Theory]
        [MemberData(nameof(Versions))]
        public void Every_Sitecore_member_resolves(string version)
        {
            var floor = version == "9.0.180604";
            var dirs = new List<string>
            {
                BuildPaths.PackageLib(floor ? "Sitecore.Kernel.NoReferences" : "Sitecore.Kernel", version, "Sitecore.Kernel.dll"),
                BuildPaths.PackageLib(floor ? "Sitecore.ContentSearch.NoReferences" : "Sitecore.ContentSearch", version, "Sitecore.ContentSearch.dll"),
            };

            var unresolved = Unresolved(typeof(StartCollector).Assembly.Location, dirs, scope => scope.StartsWith("Sitecore.Kernel") || scope.StartsWith("Sitecore.ContentSearch"), out var checkedCount);
            Assert.Empty(unresolved);
            // Guard against a vacuous pass (a scope filter that matches nothing would "pass").
            Assert.True(checkedCount >= 40, "only " + checkedCount + " Sitecore references were checked");
        }

        [Fact]
        public void Solr_hook_resolves_against_the_SolrNet_Sitecore_10_4_ships()
        {
            var dirs = new List<string> { BuildPaths.PackageLib("SolrNet.Core", "1.0.19", "SolrNet.dll") };
            Assert.Empty(Unresolved(typeof(SolrTimingRequestFactory).Assembly.Location, dirs, scope => scope == "SolrNet", out var checkedCount));
            Assert.True(checkedCount >= 40, "only " + checkedCount + " references were checked");
        }

        [Fact]
        public void XConnect_hook_resolves_against_Sitecore_10_4()
        {
            var dirs = new List<string> { BuildPaths.PackageLib("Sitecore.Xdb.Common.Web", "10.4.0", "Sitecore.Xdb.Common.Web.dll") };
            Assert.Empty(Unresolved(typeof(XConnectTimingHandler).Assembly.Location, dirs, scope => scope == "Sitecore.Xdb.Common.Web", out var checkedCount));
            Assert.True(checkedCount >= 1, "no xConnect references were checked");
        }

        /// <summary>
        /// JobManager.GetJobs is read by reflection (its return type changed in 9.2), so it is not a
        /// member reference; check the shape the reflection depends on instead.
        /// </summary>
        [Theory]
        [MemberData(nameof(Versions))]
        public void Job_manager_shape_the_reflection_reads(string version)
        {
            var dir = BuildPaths.PackageLib(version == "9.0.180604" ? "Sitecore.Kernel.NoReferences" : "Sitecore.Kernel", version, "Sitecore.Kernel.dll");
            var kernel = ModuleDefinition.ReadModule(System.IO.Path.Combine(dir, "Sitecore.Kernel.dll"));
            var manager = kernel.GetType("Sitecore.Jobs.JobManager");
            var getJobs = manager.Methods.Single(m => m.Name == "GetJobs" && m.IsStatic && m.IsPublic && !m.HasParameters);
            var element = ((ArrayType)getJobs.ReturnType).ElementType.Resolve();
            var status = FindProperty(element, "Status")!.PropertyType.Resolve();
            Assert.NotNull(FindProperty(status, "State"));
        }

        private static PropertyDefinition? FindProperty(TypeDefinition? type, string name)
        {
            for (; type != null; type = type.BaseType?.Resolve())
            {
                var property = type.Properties.FirstOrDefault(p => p.Name == name);
                if (property != null)
                {
                    return property;
                }
            }

            return null;
        }

        private static List<string> Unresolved(string assemblyPath, IEnumerable<string> searchDirectories, Func<string, bool> inScope, out int checkedCount)
        {
            // ONLY the version under test. The default resolver also searches "." and "bin" - the test
            // output, which holds the 9.0 floor copied in by the project reference - and resolving
            // against that made this test pass vacuously: a call to a member 10.4 removed went green.
            var resolver = new DefaultAssemblyResolver();
            resolver.RemoveSearchDirectory(".");
            resolver.RemoveSearchDirectory("bin");
            foreach (var dir in searchDirectories)
            {
                resolver.AddSearchDirectory(dir);
            }

            var path = assemblyPath;
            var module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver });

            var failures = new List<string>();
            checkedCount = 0;
            foreach (var reference in module.GetMemberReferences())
            {
                var scope = (reference.DeclaringType.Scope as AssemblyNameReference)?.Name ?? "";
                if (!inScope(scope))
                {
                    continue;
                }

                checkedCount++;
                try
                {
                    if (reference.Resolve() == null)
                    {
                        failures.Add(reference.FullName);
                    }
                }
                catch (AssemblyResolutionException ex)
                {
                    failures.Add(reference.FullName + " (" + ex.AssemblyReference.Name + " not found)");
                }
            }

            foreach (var type in module.GetTypeReferences())
            {
                var scope = (type.Scope as AssemblyNameReference)?.Name ?? "";
                if (!inScope(scope))
                {
                    continue;
                }

                checkedCount++;
                if (type.Resolve() == null)
                {
                    failures.Add(type.FullName);
                }
            }

            return failures;
        }
    }
}
