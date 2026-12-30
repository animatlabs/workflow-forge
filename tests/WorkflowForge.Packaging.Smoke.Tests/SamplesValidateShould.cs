using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace WorkflowForge.Packaging.Smoke.Tests;

/// <summary>
/// Runs the samples host in <c>--validate</c> mode (the same gate CI runs) so a sample that stops
/// passing — for example after a persistence-provider migration — fails here instead of only in CI.
/// </summary>
[Collection(PackagingCollection.Name)]
public class SamplesValidateShould
{
    [Fact]
    public async Task ExitZero_GivenValidateMode()
    {
        var repoRoot = FindRepoRoot();
        AssertSamplesBuilt(repoRoot);
        var samplesProject = Path.Combine(
            repoRoot, "src", "samples", "WorkflowForge.Samples.BasicConsole",
            "WorkflowForge.Samples.BasicConsole.csproj");

        var (exitCode, output) = await RunDotnetAsync(
            repoRoot,
            $"run --project \"{samplesProject}\" -c Release --no-build -f net8.0 -- --validate");

        Assert.True(
            exitCode == 0,
            $"Samples --validate exited with {exitCode}:" + Environment.NewLine + output);
        Assert.Contains("ALL SAMPLES PASSED", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The run uses <c>--no-build</c>; fail with a clear message when the samples were not built in
    /// Release for net8.0 instead of letting <c>dotnet run</c> produce an obscure error.
    /// </summary>
    private static void AssertSamplesBuilt(string repoRoot)
    {
        var samplesAssembly = Path.Combine(
            repoRoot,
            "src", "samples", "WorkflowForge.Samples.BasicConsole",
            "bin", "Release", "net8.0", "WorkflowForge.Samples.BasicConsole.dll");
        Assert.True(
            File.Exists(samplesAssembly),
            "Samples Release output not found. The validate smoke test runs with --no-build; build "
                + "the solution in Release first (dotnet build WorkflowForge.sln -c Release). "
                + $"Missing: {samplesAssembly}");
    }

    private static async Task<(int ExitCode, string Output)> RunDotnetAsync(string workingDirectory, string arguments)
    {
        var startInfo = new ProcessStartInfo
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

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start dotnet process.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;

        return (process.ExitCode, new StringBuilder(output).AppendLine(error).ToString());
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
}
