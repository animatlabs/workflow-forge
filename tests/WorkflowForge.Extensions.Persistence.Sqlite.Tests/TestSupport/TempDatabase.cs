using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;

internal static class TempDatabase
{
    public static string NewPath([CallerMemberName] string? testName = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkflowForge.SqliteTests");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"{testName}-{Guid.NewGuid():N}.db");
    }

    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a locked temp file must not fail the test run.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort: a protected temp file must not fail the test run.
        }
    }
}
