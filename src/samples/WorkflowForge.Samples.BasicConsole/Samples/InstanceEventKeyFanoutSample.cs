using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Operations;

namespace WorkflowForge.Samples.BasicConsole.Samples;

/// <summary>
/// Demonstrates name+key correlation and fan-out publishing with the Instances extension.
/// </summary>
public sealed class InstanceEventKeyFanoutSample : ISample
{
    public string Name => "Instance event-key fan-out";
    public string Description => "Publish a keyed signal to every matching waiter, not just one instance";

    public async Task RunAsync()
    {
        Console.WriteLine("Instances extension: publish ('shipment-arrived', 'dock-A') to all dock-A waiters.\n");

        var unloaded = 0;
        var registry = new WorkflowRegistry();
        registry.Register("DockArrival", 1, () => WorkflowForge.CreateWorkflow("DockArrival")
            .AddOperation(new WaitForSignalWorkflowOperation("shipment-arrived", "dock-A"))
            .AddOperation(new RecordCargoOperation(() => Interlocked.Increment(ref unloaded)))
            .Build());
        registry.Register("DockBArrival", 1, () => WorkflowForge.CreateWorkflow("DockBArrival")
            .AddOperation(new WaitForSignalWorkflowOperation("shipment-arrived", "dock-B"))
            .AddOperation(new RecordCargoOperation(() => Interlocked.Increment(ref unloaded)))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        var dockAIds = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            dockAIds.Add(await runner.StartAsync("DockArrival", 1));
        }

        var dockBId = await runner.StartAsync("DockBArrival", 1);

        foreach (var id in dockAIds)
        {
            var record = await runner.TryGetAsync(id);
            Console.WriteLine($"Dock-A waiter {id}: status={record?.Status}, expects={record?.ExpectedSignalName}, key={record?.ExpectedEventKey}");
        }

        // A publish with the wrong key reaches nobody; the waiters keep waiting.
        var wrongKey = await runner.PublishSignalAsync("shipment-arrived", "dock-Z");
        Console.WriteLine($"\nPublish with wrong key 'dock-Z' delivered to {wrongKey.Count} waiter(s).");
        if (wrongKey.Count != 0)
        {
            throw new InvalidOperationException("Expected the wrong-key publish to reach no waiter.");
        }

        // One publish fans out to every waiter matching (name, key).
        var delivered = await runner.PublishSignalAsync("shipment-arrived", "dock-A", payload: "containers");
        Console.WriteLine($"Publish ('shipment-arrived', 'dock-A') delivered to {delivered.Count} waiter(s).");

        foreach (var id in dockAIds)
        {
            var record = await runner.TryGetAsync(id);
            object? cargo = null;
            record?.Properties.TryGetValue("cargo", out cargo);
            Console.WriteLine($"Dock-A waiter {id}: status={record?.Status}, cargo={cargo}");
            if (record?.Status != WorkflowInstanceStatus.Completed)
            {
                throw new InvalidOperationException($"Expected dock-A waiter {id} to complete; got {record?.Status}.");
            }
        }

        var dockB = await runner.TryGetAsync(dockBId);
        Console.WriteLine($"Dock-B waiter {dockBId}: status={dockB?.Status} (still waiting for its own key)");
        if (dockB?.Status != WorkflowInstanceStatus.Waiting)
        {
            throw new InvalidOperationException($"Expected dock-B waiter to stay waiting; got {dockB?.Status}.");
        }

        if (unloaded != 3)
        {
            throw new InvalidOperationException($"Expected Unload to run 3 times; got {unloaded}.");
        }

        Console.WriteLine("\nNote: publish requires a provider implementing IWorkflowInstanceQuery (the in-memory provider does).");
    }

    /// <summary>Records the wait's payload (the published cargo) and counts one unload per instance.</summary>
    private sealed class RecordCargoOperation : WorkflowOperationBase
    {
        private readonly Action _onUnloaded;

        public RecordCargoOperation(Action onUnloaded)
        {
            _onUnloaded = onUnloaded;
        }

        public override string Name => "Unload";

        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
        {
            _onUnloaded();
            foundry.SetProperty("unloaded", true);
            foundry.SetProperty("cargo", inputData);
            return Task.FromResult(inputData);
        }
    }
}
