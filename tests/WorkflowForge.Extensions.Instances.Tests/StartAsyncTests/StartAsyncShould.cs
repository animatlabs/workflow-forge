using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using WorkflowForge.Extensions.Persistence;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.StartAsyncTests;

public class StartAsyncShould
{
    [Fact]
    public async Task ThrowInvalidOperation_GivenWorkflowNotRegistered()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.StartAsync("Missing", 1));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenProviderAlreadyHasInstance()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var provider = new InMemoryWorkflowPersistenceProvider();
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = Guid.NewGuid();
        await runner.StartAsync("A", 1, instanceId: id);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.StartAsync("A", 1, instanceId: id));
    }

    [Fact]
    public async Task ThrowOperationCanceledException_GivenCancellationDuringRun()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Wait", async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                return;
            })
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        using var cts = new CancellationTokenSource();
        var start = runner.StartAsync("A", 1, cancellationToken: cts.Token);
        await Task.Delay(50);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
    }

    [Fact]
    public async Task StoreInputOnFirstSnapshot_GivenStartWithInput()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var provider = new FirstSaveCapturePersistenceProvider();
        var runner = new WorkflowInstanceRunner(provider, registry);
        var input = new { OrderId = "ord-42" };
        await runner.StartAsync("A", 1, input: input);

        Assert.NotNull(provider.FirstSaved);
        Assert.True(provider.FirstSaved!.Properties.TryGetValue(InstancePropertyKeys.Input, out var stored));
        Assert.NotNull(stored);
    }

    [Fact]
    public async Task ExposeInputOnTryGet_GivenPausedAfterStartWithInput()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var input = new { OrderId = "ord-42" };
        var id = await runner.StartAsync("A", 1, input: input);

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.True(record!.Properties.TryGetValue(InstancePropertyKeys.Input, out var stored));
        Assert.NotNull(stored);
    }
}