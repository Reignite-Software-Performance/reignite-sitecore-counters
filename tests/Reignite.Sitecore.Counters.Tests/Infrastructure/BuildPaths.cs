using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Reignite.Sitecore.Counters.Tests.Infrastructure
{
    internal static class BuildPaths
    {
        public static string Metadata(string key) =>
            typeof(BuildPaths).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value!;

        /// <summary>The lib folder of a downloaded package that contains <paramref name="assemblyFile"/>.</summary>
        public static string PackageLib(string id, string version, string assemblyFile)
        {
            var root = Path.Combine(Metadata("NuGetPackageRoot"), id.ToLowerInvariant(), version.ToLowerInvariant(), "lib");
            var match = Directory.EnumerateFiles(root, assemblyFile, SearchOption.AllDirectories).FirstOrDefault()
                ?? throw new FileNotFoundException(assemblyFile + " not found under " + root);
            return Path.GetDirectoryName(match)!;
        }
    }
}
