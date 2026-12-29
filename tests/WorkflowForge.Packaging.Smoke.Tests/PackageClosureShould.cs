using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace WorkflowForge.Packaging.Smoke.Tests;

/// <summary>
/// Verifies that every assembly a packed library references externally is either merged into it by
/// ILRepack or declared as a NuGet dependency for that target framework, so a consumer restoring
/// the package cannot hit a missing assembly at runtime.
/// </summary>
[Collection(PackagingCollection.Name)]
public class PackageClosureShould
{
    /// <summary>Assemblies supplied by the platform, which never need a NuGet dependency.</summary>
    private static readonly string[] PlatformAssemblyNames =
    {
        "System",
        "mscorlib",
        "netstandard",
        "Microsoft.CSharp",
        "Microsoft.VisualBasic",
        "WindowsBase",
    };

    /// <summary>
    /// Platform assembly name prefixes. Deliberately excludes the broad "System" prefix so a
    /// missing package reference for a System.* NuGet assembly (for example System.Text.Json)
    /// cannot be mistaken for a platform assembly.
    /// </summary>
    private static readonly string[] PlatformAssemblyPrefixes =
    {
        "Microsoft.Win32",
    };

    [Fact]
    public async Task DeclareOrMergeEveryExternalReference_GivenPackedPackages()
    {
        var repoRoot = FindRepoRoot();
        PackagingTestEnvironment.AssertReleaseOutputsBuilt(repoRoot);
        var outputDirectory = Path.Combine(
            Path.GetTempPath(),
            "WorkflowForge.PackageClosure",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDirectory);

        try
        {
            // --no-build reuses the Release output this test run was built from: ILRepack runs
            // after Build, and rebuilding here would race the test host over obj/ and bin/.
            await RunDotnetAsync(
                repoRoot,
                $"pack \"{Path.Combine(repoRoot, "WorkflowForge.sln")}\" -c Release --no-build -o \"{outputDirectory}\"");

            var packages = Directory.GetFiles(outputDirectory, "*.nupkg");
            Assert.NotEmpty(packages);

            // A reference may be satisfied through another WorkflowForge package's own
            // dependencies, which NuGet resolves; third-party graphs are not available here, so
            // those must be declared directly.
            var ownPackages = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var package in packages)
            {
                using var archive = ZipFile.OpenRead(package);
                var nuspec = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
                var id = Path.GetFileNameWithoutExtension(nuspec.FullName);
                ownPackages[id] = ReadDeclaredDependencies(nuspec)
                    .Values
                    .SelectMany(ids => ids)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            var availableByPackage = ReadAvailableAssembliesByPackage(repoRoot);

            var violations = new List<string>();
            foreach (var package in packages)
            {
                violations.AddRange(FindUndeclaredReferences(package, ownPackages, availableByPackage));
                violations.AddRange(FindNoticeViolations(package, repoRoot));
            }

            Assert.True(
                violations.Count == 0,
                "Packed assemblies reference assemblies that are neither merged in nor declared as "
                    + "NuGet dependencies:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, violations));
        }
        finally
        {
            TryDeleteDirectory(outputDirectory);
        }
    }

    private static IEnumerable<string> FindUndeclaredReferences(
        string packagePath,
        IReadOnlyDictionary<string, HashSet<string>> ownPackages,
        IReadOnlyDictionary<string, Dictionary<string, HashSet<string>>> availableByPackage)
    {
        using var archive = ZipFile.OpenRead(packagePath);
        var packageId = Path.GetFileName(packagePath);

        var nuspecEntry = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        var packageKey = Path.GetFileNameWithoutExtension(nuspecEntry.FullName);
        var declared = ReadDeclaredDependencies(nuspecEntry);
        var hasAvailable = availableByPackage.TryGetValue(packageKey, out var availableForPackage);

        foreach (var entry in archive.Entries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (!path.StartsWith("lib/", StringComparison.Ordinal) || !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var targetFramework = path.Split('/')[1];
            var frameworkDependencies = declared.TryGetValue(targetFramework, out var forFramework)
                ? forFramework
                : declared.Values.SelectMany(v => v).ToHashSet(StringComparer.OrdinalIgnoreCase);

            frameworkDependencies = ExpandThroughOwnPackages(frameworkDependencies, ownPackages);
            var transitivelyAvailable = hasAvailable
                && availableForPackage!.TryGetValue(targetFramework, out var available)
                ? available
                : null;

            foreach (var reference in ReadAssemblyReferences(entry))
            {
                if (IsPlatformAssembly(reference)
                    || frameworkDependencies.Contains(reference)
                    || (transitivelyAvailable?.Contains(reference) ?? false))
                {
                    continue;
                }

                yield return $"  {packageId} :: {path} references '{reference}', "
                    + $"which is not merged in and not declared for {targetFramework}. "
                    + $"Declared: [{string.Join(", ", frameworkDependencies.OrderBy(d => d, StringComparer.Ordinal))}]";
            }
        }
    }

    /// <summary>
    /// Reads each packed project's restored dependency closure from obj/project.assets.json,
    /// keyed by package id and target framework. This is NuGet's own resolution, so references
    /// satisfied transitively (for example System.Threading.Channels pulling
    /// System.Threading.Tasks.Extensions) count as available without hiding a genuinely
    /// undeclared package.
    /// </summary>
    private static Dictionary<string, Dictionary<string, HashSet<string>>> ReadAvailableAssembliesByPackage(
        string repoRoot)
    {
        var result = new Dictionary<string, Dictionary<string, HashSet<string>>>(
            StringComparer.OrdinalIgnoreCase);
        var sourceRoot = Path.Combine(repoRoot, "src");

        foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var assetsPath = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
            if (!File.Exists(assetsPath))
            {
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(assetsPath));
            if (!document.RootElement.TryGetProperty("targets", out var targets))
            {
                continue;
            }

            var byFramework = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var target in targets.EnumerateObject())
            {
                var framework = target.Name.Split('/')[0];
                if (!byFramework.TryGetValue(framework, out var libraries))
                {
                    libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    byFramework[framework] = libraries;
                }

                foreach (var library in target.Value.EnumerateObject())
                {
                    libraries.Add(library.Name.Split('/')[0]);
                }
            }

            result[Path.GetFileNameWithoutExtension(project)] = byFramework;
        }

        return result;
    }

    /// <summary>
    /// Packages that ILRepack-merge a third-party library, and the libraries each one merges.
    /// Merged libraries are redistributed in binary form, so their licence notices must ship too.
    /// </summary>
    private static readonly Dictionary<string, string[]> MergedLibrariesByPackage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WorkflowForge.Extensions.Resilience.Polly"] = new[] { "Polly", "Polly.Core" },
        ["WorkflowForge.Extensions.Logging.Serilog"] = new[] { "Serilog", "Serilog.Sinks.Console" },
    };

    /// <summary>
    /// Maps each merged library to the <c>src/Directory.Packages.props</c> pin that controls the
    /// version actually merged in. Polly.Core has no pin of its own: Polly 8.x always references
    /// the same-version Polly.Core, so its version is read from the Polly pin.
    /// </summary>
    private static readonly Dictionary<string, string> MergedLibraryVersionPins = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Polly"] = "Polly",
        ["Polly.Core"] = "Polly",
        ["Serilog"] = "Serilog",
        ["Serilog.Sinks.Console"] = "Serilog.Sinks.Console",
    };

    /// <summary>
    /// Asserts that a package carries a third-party notice when — and only when — it merges
    /// something, and that the notice names every library actually merged into it.
    /// </summary>
    private static IEnumerable<string> FindNoticeViolations(string packagePath, string repoRoot)
    {
        using var archive = ZipFile.OpenRead(packagePath);
        var nuspecEntry = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        var packageId = Path.GetFileNameWithoutExtension(nuspecEntry.FullName);

        var noticeEntry = archive.Entries.FirstOrDefault(
            e => e.FullName.EndsWith("THIRD-PARTY-NOTICES.txt", StringComparison.OrdinalIgnoreCase));

        if (!MergedLibrariesByPackage.TryGetValue(packageId, out var mergedLibraries))
        {
            if (noticeEntry != null)
            {
                yield return $"  {packageId} ships THIRD-PARTY-NOTICES.txt but merges nothing.";
            }

            yield break;
        }

        if (noticeEntry == null)
        {
            yield return $"  {packageId} merges {string.Join(", ", mergedLibraries)} but ships no THIRD-PARTY-NOTICES.txt.";
            yield break;
        }

        using var reader = new StreamReader(noticeEntry.Open());
        var notice = reader.ReadToEnd();
        foreach (var violation in mergedLibraries
            .Where(library => !notice.Contains(library, StringComparison.Ordinal))
            .Select(library => $"  {packageId} merges '{library}' but its THIRD-PARTY-NOTICES.txt does not mention it."))
        {
            yield return violation;
        }

        // The notice must name the version actually merged, so a dependency bump that silently
        // outdates the notice fails here instead of shipping stale attribution.
        var noticeVersions = ReadNoticeVersions(notice);
        var pinnedVersions = ReadPinnedPackageVersions(repoRoot);
        foreach (var library in mergedLibraries)
        {
            if (!MergedLibraryVersionPins.TryGetValue(library, out var pin)
                || !pinnedVersions.TryGetValue(pin, out var expectedVersion))
            {
                continue;
            }

            if (!noticeVersions.TryGetValue(library, out var noticeVersion))
            {
                yield return $"  {packageId} THIRD-PARTY-NOTICES.txt does not state a version for '{library}'.";
            }
            else if (!noticeVersion.Equals(expectedVersion, StringComparison.Ordinal))
            {
                yield return $"  {packageId} THIRD-PARTY-NOTICES.txt names '{library} {noticeVersion}', "
                    + $"but the build merges {expectedVersion} (pin '{pin}' in src/Directory.Packages.props).";
            }
        }
    }

    /// <summary>Extracts "Library Version" pairs from a third-party notice's summary lines.</summary>
    private static Dictionary<string, string> ReadNoticeVersions(string notice)
    {
        var matches = Regex.Matches(notice, @"^(\S+) (\d+(?:\.\d+)+)", RegexOptions.Multiline);
        return matches
            .Where(m => m.Success)
            .GroupBy(m => m.Groups[1].Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Groups[2].Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reads the central package version pins from src/Directory.Packages.props.</summary>
    private static Dictionary<string, string> ReadPinnedPackageVersions(string repoRoot)
    {
        var propsPath = Path.Combine(repoRoot, "src", "Directory.Packages.props");
        var document = XDocument.Load(propsPath);
        XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;

        return document.Descendants(ns + "PackageVersion")
            .Select(element => (Id: (string?)element.Attribute("Include"), Version: (string?)element.Attribute("Version")))
            .Where(pair => !string.IsNullOrEmpty(pair.Id) && !string.IsNullOrEmpty(pair.Version))
            .ToDictionary(pair => pair.Id!, pair => pair.Version!, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Walks the declared set through the other packages in this pack output, so a reference
    /// satisfied by a sibling package's own dependencies counts as resolved. Only WorkflowForge
    /// packages are followed — third-party graphs are not available offline, so a reference to a
    /// third-party assembly must be declared directly.
    /// </summary>
    private static HashSet<string> ExpandThroughOwnPackages(
        HashSet<string> declared,
        IReadOnlyDictionary<string, HashSet<string>> ownPackages)
    {
        var resolved = new HashSet<string>(declared, StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>(declared);

        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (!ownPackages.TryGetValue(current, out var transitive))
            {
                continue;
            }

            foreach (var id in transitive)
            {
                if (resolved.Add(id))
                {
                    pending.Enqueue(id);
                }
            }
        }

        return resolved;
    }

    /// <summary>
    /// Maps each nuspec dependency group's target framework to the package ids it declares.
    /// </summary>
    private static Dictionary<string, HashSet<string>> ReadDeclaredDependencies(ZipArchiveEntry nuspecEntry)
    {
        using var stream = nuspecEntry.Open();
        var document = XDocument.Load(stream);
        XNamespace ns = document.Root?.Name.Namespace ?? XNamespace.None;

        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in document.Descendants(ns + "group"))
        {
            var framework = NormalizeFramework((string?)group.Attribute("targetFramework") ?? string.Empty);
            if (!result.TryGetValue(framework, out var ids))
            {
                ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                result[framework] = ids;
            }

            foreach (var id in group.Elements(ns + "dependency").Select(d => (string?)d.Attribute("id")))
            {
                if (!string.IsNullOrEmpty(id))
                {
                    ids.Add(id!);
                }
            }
        }

        return result;
    }

    /// <summary>Maps a nuspec group moniker (".NETStandard2.0") to a lib folder name ("netstandard2.0").</summary>
    private static string NormalizeFramework(string moniker) => moniker switch
    {
        ".NETStandard2.0" => "netstandard2.0",
        ".NETStandard2.1" => "netstandard2.1",
        ".NETFramework4.8" => "net48",
        _ => moniker,
    };

    private static IEnumerable<string> ReadAssemblyReferences(ZipArchiveEntry entry)
    {
        using var entryStream = entry.Open();
        using var buffer = new MemoryStream();
        entryStream.CopyTo(buffer);
        buffer.Position = 0;

        using var peReader = new PEReader(buffer);
        if (!peReader.HasMetadata)
        {
            yield break;
        }

        var metadata = peReader.GetMetadataReader();
        foreach (var handle in metadata.AssemblyReferences)
        {
            yield return metadata.GetString(metadata.GetAssemblyReference(handle).Name);
        }
    }

    private static bool IsPlatformAssembly(string name) =>
        PlatformAssemblyNames.Contains(name, StringComparer.Ordinal)
        || PlatformAssemblyPrefixes.Any(prefix =>
            name.Equals(prefix, StringComparison.Ordinal)
            || name.StartsWith(prefix + ".", StringComparison.Ordinal));

    private static async Task RunDotnetAsync(string workingDirectory, string arguments)
    {
        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        // Reused build processes outlive this command and keep its output open, which stalls the reads below.
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        startInfo.Environment["UseSharedCompilation"] = "false";

        using var process = System.Diagnostics.Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start dotnet process.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var standardOutput = await outputTask;
        var standardError = await errorTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                new StringBuilder()
                    .AppendLine($"dotnet {arguments} failed with exit code {process.ExitCode}.")
                    .AppendLine(standardOutput)
                    .AppendLine(standardError)
                    .ToString());
        }
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "WorkflowForge.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate WorkflowForge.sln from the test base directory.");
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort: a stray temp directory must not fail the run.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort: a stray temp directory must not fail the run.
        }
    }
}
