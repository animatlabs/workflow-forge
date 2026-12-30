using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Operations;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.RunWorkflowAsyncTests;

public class DisposeWorkflowShould
{
    [Fact]
    public async Task DisposeOperations_GivenRunCompletes()
    {
        var operation = new TrackingDisposableOperation();
        var registry = new WorkflowRegistry();
        registry.Register("Disposable", 1, () => WorkflowForge.CreateWorkflow("Disposable")
            .AddOperation(operation)
            .Build());
        var runner = new WorkflowInstanceRunner(registry);

        var id = await runner.StartAsync("Disposable", 1);

        Assert.True(operation.Disposed);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(id))!.Status);
    }

    [Fact]
    public async Task DisposeOperations_GivenRunPauses()
    {
        var operation = new TrackingDisposableOperation();
        var registry = new WorkflowRegistry();
        registry.Register("DisposablePause", 1, () => WorkflowForge.CreateWorkflow("DisposablePause")
            .AddOperation(operation)
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);

        var id = await runner.StartAsync("DisposablePause", 1);

        Assert.True(operation.Disposed);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(id))!.Status);
    }

    private sealed class TrackingDisposableOperation : WorkflowOperationBase
    {
        public bool Disposed { get; private set; }

        public override string Name => "Tracking";

        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
        }
    }
}
