using WorkflowForge;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;

namespace WorkflowForge.Samples.BasicConsole.Samples;

/// <summary>
/// Demonstrates pause → external signal → complete using the Instances extension.
/// </summary>
public sealed class InstanceSignalSample : ISample
{
    public string Name => "Instance signals";
    public string Description => "Start a workflow, pause for approval, then signal to finish";

    public async Task RunAsync()
    {
        Console.WriteLine("Instances extension: start → wait for 'approve' → ship.\n");

        var chargeCount = 0;
        var registry = new WorkflowRegistry();
        registry.Register("ApproveShip", 1, () => WorkflowForge.CreateWorkflow("ApproveShip")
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

        var runner = new WorkflowInstanceRunner(registry);
        var instanceId = await runner.StartAsync("ApproveShip", 1);

        var waiting = await runner.TryGetAsync(instanceId);
        Console.WriteLine($"After start: status={waiting?.Status}, expects={waiting?.ExpectedSignalName}");

        if (waiting?.Status != WorkflowInstanceStatus.Waiting)
        {
            throw new InvalidOperationException("Expected instance to be waiting for approval.");
        }

        Console.WriteLine("Simulating external approval...");
        await runner.SignalAsync(instanceId, "approve", payload: "manager-ok");

        var done = await runner.TryGetAsync(instanceId);
        object? charged = null;
        object? shipped = null;
        if (done != null)
        {
            done.Properties.TryGetValue("charged", out charged);
            done.Properties.TryGetValue("shipped", out shipped);
        }

        Console.WriteLine($"After signal: status={done?.Status}, charged={charged}, shipped={shipped}");

        if (done?.Status != WorkflowInstanceStatus.Completed)
        {
            throw new InvalidOperationException($"Expected Completed; got {done?.Status}.");
        }

        if (chargeCount != 1)
        {
            throw new InvalidOperationException($"Expected Charge to run once; got {chargeCount}.");
        }

        if (shipped is not true)
        {
            throw new InvalidOperationException("Expected shipped=true after approval.");
        }

        Console.WriteLine(
            "Note: default in-memory provider loses state when the process exits; use sample 39 for shared-provider restart.");
    }
}