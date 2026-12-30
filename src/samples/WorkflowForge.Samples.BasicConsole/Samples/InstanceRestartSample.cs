using WorkflowForge;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence.Sqlite;

namespace WorkflowForge.Samples.BasicConsole.Samples;

/// <summary>
/// Durable instance restart via the <c>WorkflowForge.Extensions.Persistence.Sqlite</c> package:
/// the snapshot lives in a real SQLite file, so a brand-new provider and runner over the same
/// file resume the instance — the same thing that would happen after a process exit.
/// </summary>
public sealed class InstanceRestartSample : ISample
{
    public string Name => "Instance restart (SQLite file)";
    public string Description => "Resume an instance from a SQLite file with a new runner";

    public async Task RunAsync()
    {
        Console.WriteLine(
            "Uses SqliteWorkflowPersistenceProvider (WorkflowForge.Extensions.Persistence.Sqlite).\n");

        var registry = new WorkflowRegistry();
        registry.Register("RestartDemo", 1, () => WorkflowForge.CreateWorkflow("RestartDemo")
            .AddOperation(new WaitForSignalWorkflowOperation("continue"))
            .AddOperation("Done", (foundry, _) =>
            {
                foundry.SetProperty("done", true);
                return Task.CompletedTask;
            })
            .Build());

        var sampleDir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "WorkflowForge.Samples"));
        Directory.CreateDirectory(sampleDir);
        var dbPath = Path.GetFullPath(Path.Combine(sampleDir, $"instance-restart-{Guid.NewGuid():N}.db"));

        try
        {
            // First "process": start the instance and let it pause on the signal.
            var provider1 = SqliteWorkflowPersistenceProvider.CreateFileBacked(dbPath);
            var runner1 = new WorkflowInstanceRunner(provider1, registry);
            var instanceId = await runner1.StartAsync("RestartDemo", 1, input: 42);
            var waiting = await runner1.TryGetAsync(instanceId);
            if (waiting?.Status != WorkflowInstanceStatus.Waiting)
            {
                throw new InvalidOperationException($"Expected Waiting after start; got {waiting?.Status}.");
            }

            Console.WriteLine("Simulating restart: new provider + runner over the same SQLite file...");
            // Second "process": nothing is shared with the first runner except the database file.
            var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked(dbPath);
            var runner2 = new WorkflowInstanceRunner(provider2, registry);

            var restored = await runner2.TryGetAsync(instanceId);
            if (restored?.Status != WorkflowInstanceStatus.Waiting)
            {
                throw new InvalidOperationException($"Expected Waiting after restart; got {restored?.Status}.");
            }

            // Typed input survives the JSON round-trip through the database.
            if (!restored.Properties.TryGetValue("__wf_instance_input__", out var input) || input is not 42)
            {
                throw new InvalidOperationException($"Expected typed input 42 after restart; got {input}.");
            }

            await runner2.SignalAsync(instanceId, "continue", true);

            var completed = await runner2.TryGetAsync(instanceId);
            if (completed?.Status != WorkflowInstanceStatus.Completed)
            {
                throw new InvalidOperationException($"Expected Completed; got {completed?.Status}.");
            }

            if (!completed.Properties.TryGetValue("done", out var doneFlag) || doneFlag is not true)
            {
                throw new InvalidOperationException("Expected 'done' property after resume.");
            }

            Console.WriteLine("Instance completed after the durable restart.");
        }
        finally
        {
            try
            {
                File.Delete(dbPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Temp DB cleanup is best-effort; a locked or protected file is left in the
                // OS temp directory rather than failing the sample.
            }
        }
    }
}
