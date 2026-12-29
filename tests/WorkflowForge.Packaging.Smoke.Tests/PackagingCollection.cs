using System.IO;

namespace WorkflowForge.Packaging.Smoke.Tests;

/// <summary>
/// Serializes the packaging tests: they each invoke <c>dotnet pack</c> against the repository and
/// would otherwise collide on the same intermediate output.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PackagingCollection
{
    public const string Name = "Packaging";
}

/// <summary>
/// Shared preconditions for the packaging tests.
/// </summary>
internal static class PackagingTestEnvironment
{
    /// <summary>
    /// The packaging tests pack with <c>--no-build</c>, reusing Release outputs. Fails with a
    /// clear message instead of an obscure pack error when the solution was not built in Release.
    /// </summary>
    public static void AssertReleaseOutputsBuilt(string repoRoot)
    {
        var coreAssembly = Path.Combine(
            repoRoot, "src", "core", "WorkflowForge", "bin", "Release", "netstandard2.0", "WorkflowForge.dll");
        Assert.True(
            File.Exists(coreAssembly),
            "Release outputs not found. The packaging smoke tests pack with --no-build; build the "
                + "solution in Release first (dotnet build WorkflowForge.sln -c Release). "
                + $"Missing: {coreAssembly}");
    }
}