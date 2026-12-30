using WorkflowForge;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Delivery;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;

namespace WorkflowForge.Samples.BasicConsole.Samples;

/// <summary>
/// Demonstrates Direct and Channel signal delivery with the Instances extension.
/// </summary>
public sealed class InstanceSignalDeliverySample : ISample
{
    public string Name => "Instance signal delivery";
    public string Description => "Deliver instance-addressed envelopes directly and publish keyed envelopes through a channel";

    public async Task RunAsync()
    {
        Console.WriteLine("Instances extension: Direct delivery to one instance, Channel delivery to many.\n");

        var registry = new WorkflowRegistry();
        registry.Register("Approval", 1, () => WorkflowForge.CreateWorkflow("Approval")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "batch-7"))
            .AddOperation("Done", (foundry, _) =>
            {
                foundry.SetProperty("approved", true);
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);

        // Direct delivery: an envelope with an instance id resumes exactly that instance.
        var direct = new DirectWorkflowSignalDelivery(runner);
        var directId = await runner.StartAsync("Approval", 1);
        await direct.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = directId,
            SignalName = "approve",
            EventKey = "batch-7",
            Payload = "manager-ok",
        });
        var directRecord = await runner.TryGetAsync(directId);
        Console.WriteLine($"Direct delivery: instance {directId} status={directRecord?.Status}");
        if (directRecord?.Status != WorkflowInstanceStatus.Completed)
        {
            throw new InvalidOperationException($"Expected the direct delivery to complete the instance; got {directRecord?.Status}.");
        }

        // Channel delivery: producers queue envelopes; a drain loop delivers them.
        using var channel = new ChannelWorkflowSignalDelivery(runner);
        var channelIds = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            channelIds.Add(await runner.StartAsync("Approval", 1));
        }

        // An envelope without an instance id publishes by (name, key) to every matching waiter.
        await channel.DeliverAsync(new WorkflowSignalEnvelope
        {
            SignalName = "approve",
            EventKey = "batch-7",
            Payload = "batch-approved",
        });

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var allDone = true;
            foreach (var id in channelIds)
            {
                if ((await runner.TryGetAsync(id))?.Status != WorkflowInstanceStatus.Completed)
                {
                    allDone = false;
                }
            }

            if (allDone)
            {
                break;
            }

            await Task.Delay(25);
        }

        foreach (var id in channelIds)
        {
            var record = await runner.TryGetAsync(id);
            Console.WriteLine($"Channel publish: instance {id} status={record?.Status}");
            if (record?.Status != WorkflowInstanceStatus.Completed)
            {
                throw new InvalidOperationException($"Expected the channel publish to complete instance {id}; got {record?.Status}.");
            }
        }

        Console.WriteLine("\nNote: the channel isolates failures per envelope via the SignalFailed callback; the drain loop keeps going.");
    }
}
