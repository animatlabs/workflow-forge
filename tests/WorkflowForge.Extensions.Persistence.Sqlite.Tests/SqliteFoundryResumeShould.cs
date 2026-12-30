using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

/// <summary>
/// Persistence-middleware resume against a real SQLite file: a paused run's checkpoint survives a
/// new provider and foundry, and the resume skips the completed operation. (A *failed* run is a
/// different case: compensation marks completed steps undone and the resume re-runs them — see
/// the at-least-once execution doc.)
/// </summary>
public class SqliteFoundryResumeShould
{
    [Fact]
    public async Task SkipCompletedOperation_GivenResumeFromDurableCheckpoint()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var firstRuns = 0;
            var workflow = WorkflowForge.CreateWorkflow("DurableResume")
                .AddOperation("First", (foundry, _) =>
                {
                    firstRuns++;
                    foundry.SetProperty("first", true);
                    return Task.CompletedTask;
                })
                .AddOperation("Second", (foundry, _) =>
                {
                    if (foundry.Properties.ContainsKey("resume"))
                    {
                        foundry.SetProperty("done", true);
                        return Task.CompletedTask;
                    }

                    throw new WorkflowPausedException("resume");
                })
                .Build();

            var options = new PersistenceOptions { InstanceId = "durable-resume-test", WorkflowKey = "DurableResume" };

            var provider1 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            using (var foundry1 = WorkflowForge.CreateFoundry("DurableResume"))
            {
                foundry1.UsePersistence(provider1, options);
                using var smith = WorkflowForge.CreateSmith();
                await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(workflow, foundry1));
            }

            Assert.Equal(1, firstRuns);

            // Resume with a brand-new provider and foundry over the same file: a simulated restart.
            var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            using (var foundry2 = WorkflowForge.CreateFoundry("DurableResume"))
            {
                foundry2.UsePersistence(provider2, options);
                foundry2.SetProperty("resume", true);
                using var smith = WorkflowForge.CreateSmith();
                await smith.ForgeAsync(workflow, foundry2);
            }

            // First ran once in total: the resume skipped it via the durable checkpoint.
            Assert.Equal(1, firstRuns);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }
}
