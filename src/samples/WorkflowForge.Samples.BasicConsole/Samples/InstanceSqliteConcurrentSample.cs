using System.Text.Json;
using WorkflowForge;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence.Sqlite;

namespace WorkflowForge.Samples.BasicConsole.Samples;

/// <summary>
/// SQLite-backed persistence with optimistic concurrency when two approvers signal at once,
/// using the <c>WorkflowForge.Extensions.Persistence.Sqlite</c> package provider. Each persistence
/// operation opens its own connection, so the race is resolved by the database's conditional
/// update — exactly what would happen with two separate processes.
/// </summary>
public sealed class InstanceSqliteConcurrentSample : ISample
{
    public string Name => "Instance SQLite concurrency";
    public string Description => "Only one concurrent approve signal wins; charge runs once";

    public async Task RunAsync()
    {
        Console.WriteLine(
            "Uses SqliteWorkflowPersistenceProvider (WorkflowForge.Extensions.Persistence.Sqlite).\n");

        var chargeCount = 0;
        var registry = new WorkflowRegistry();
        registry.Register("SqliteApprove", 1, () => WorkflowForge.CreateWorkflow("SqliteApprove")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .AddOperation("Charge", (foundry, _) =>
            {
                chargeCount++;
                foundry.SetProperty("charged", true);
                return Task.CompletedTask;
            })
            .AddOperation("Ship", (foundry, _) =>
            {
                foundry.SetProperty("shipped", true);
                return Task.CompletedTask;
            })
            .Build());

        var sampleDir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "WorkflowForge.Samples"));
        Directory.CreateDirectory(sampleDir);
        var dbPath = Path.GetFullPath(Path.Combine(sampleDir, $"sqlite-concurrent-{Guid.NewGuid():N}.db"));

        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(dbPath);
            var runner = new WorkflowInstanceRunner(provider, registry);
            var instanceId = await runner.StartAsync("SqliteApprove", 1);

            var waiting = await runner.TryGetAsync(instanceId);
            if (waiting?.Status != WorkflowInstanceStatus.Waiting)
            {
                throw new InvalidOperationException($"Expected Waiting; got {waiting?.Status}.");
            }

            Console.WriteLine("Firing two approve signals in parallel...");
            var outcomes = await Task.WhenAll(
                TrySignalAsync(runner, instanceId, "approve", "approver-a"),
                TrySignalAsync(runner, instanceId, "approve", "approver-b"));

            var wins = outcomes.Count(o => o);
            if (wins != 1)
            {
                throw new InvalidOperationException($"Expected exactly one winning signal; got {wins}.");
            }

            var done = await runner.TryGetAsync(instanceId);
            if (done?.Status != WorkflowInstanceStatus.Completed)
            {
                throw new InvalidOperationException($"Expected Completed; got {done?.Status}.");
            }

            // Charge sits after WaitForSignal, so this count now proves only the winning
            // resume executed the post-approval operations.
            if (chargeCount != 1)
            {
                throw new InvalidOperationException($"Expected Charge once; got {chargeCount}.");
            }

            if (!TryGetBool(done.Properties, "shipped"))
            {
                throw new InvalidOperationException("Expected shipped=true after approval.");
            }

            Console.WriteLine("Concurrent approve handled: one winner, single charge, shipped.");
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

    private static bool TryGetBool(IReadOnlyDictionary<string, object?> properties, string key)
    {
        if (!properties.TryGetValue(key, out var value))
        {
            return false;
        }

        return value switch
        {
            true => true,
            JsonElement element when element.ValueKind == JsonValueKind.True => true,
            _ => false,
        };
    }

    /// <summary>
    /// Delivers one approve signal and reports whether it won.
    /// The library currently reports both losing outcomes (a concurrent-update conflict and a
    /// signal against a non-waiting instance) as plain <see cref="InvalidOperationException"/>
    /// with English message text from <c>WorkflowInstanceRunner.SignalAsync</c>. Until a typed
    /// conflict exception exists, this helper is the single place coupled to those messages.
    /// </summary>
    private static async Task<bool> TrySignalAsync(
        WorkflowInstanceRunner runner,
        Guid instanceId,
        string signalName,
        object? payload)
    {
        try
        {
            await runner.SignalAsync(instanceId, signalName, payload).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (
            ex.Message.Contains("Concurrent update", StringComparison.Ordinal)
            || ex.Message.Contains("is not waiting for a signal", StringComparison.Ordinal))
        {
            return false;
        }
    }
}
