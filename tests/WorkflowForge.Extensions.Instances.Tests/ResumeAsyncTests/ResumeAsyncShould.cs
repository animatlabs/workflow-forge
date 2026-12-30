using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ResumeAsyncTests;

public class ResumeAsyncShould
{
    [Fact]
    public async Task ThrowInvalidOperation_GivenUnknownInstance()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.ResumeAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenCompletedInstance()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(id));
    }

    [Fact]
    public async Task CompleteInstance_GivenInterruptedRun()
    {
        var runAttempts = 0;
        var workStarted = new TaskCompletionSource<bool>();
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Work", async (_, ct) =>
            {
                runAttempts++;
                if (runAttempts == 1)
                {
                    workStarted.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                }
            })
            .AddOperation("Done", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var run = runner.StartAsync("A", 1, instanceId: id, cancellationToken: cts.Token);
        await workStarted.Task;
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        var interrupted = await runner.TryGetAsync(id);
        Assert.NotNull(interrupted);
        Assert.Equal(WorkflowInstanceStatus.Interrupted, interrupted!.Status);

        await runner.ResumeAsync(id);

        var done = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }

    [Fact]
    public async Task ReturnToWaiting_GivenResumeWhilePausedForSignal()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await runner.ResumeAsync(id);

        var waiting = await runner.TryGetAsync(id);
        Assert.NotNull(waiting);
        Assert.Equal(WorkflowInstanceStatus.Waiting, waiting!.Status);
        Assert.Equal("go", waiting.ExpectedSignalName);
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenWorkflowUnregisteredAtResumeTime()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = await runner.StartAsync("A", 1);

        var emptyRegistryRunner = new WorkflowInstanceRunner(provider, new WorkflowRegistry());
        await Assert.ThrowsAsync<InvalidOperationException>(() => emptyRegistryRunner.ResumeAsync(id));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenRunAlreadyInFlight()
    {
        var release = new TaskCompletionSource<bool>();
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Block", async (_, _) => await release.Task)
            .Build());
        var provider = new InMemoryWorkflowPersistenceProvider();
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = Guid.NewGuid();
        var run = runner.StartAsync("A", 1, instanceId: id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ResumeAsync(id));

        release.SetResult(true);
        await run;
    }

    [Fact]
    public async Task MarkInterrupted_GivenCancellationDuringInitialSnapshotLoad()
    {
        using var cts = new CancellationTokenSource();
        var provider = new CancelOnRunLoadProvider(cts);
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = Guid.NewGuid();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runner.StartAsync("A", 1, instanceId: id, cancellationToken: cts.Token));

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Interrupted, record!.Status);
    }

    private sealed class CancelOnRunLoadProvider : IWorkflowPersistenceProvider
    {
        private readonly InMemoryWorkflowPersistenceProvider _inner = new();
        private readonly CancellationTokenSource _cts;
        private int _loadCount;

        public CancelOnRunLoadProvider(CancellationTokenSource cts)
        {
            _cts = cts;
        }

        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
            => _inner.SaveAsync(snapshot, cancellationToken);

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            // StartAsync loads once to detect duplicates, then RunWorkflowAsync loads
            // again inside its guarded try. Cancel that second load.
            if (Interlocked.Increment(ref _loadCount) == 2)
            {
                _cts.Cancel();
                throw new OperationCanceledException(_cts.Token);
            }

            return _inner.TryLoadAsync(foundryExecutionId, workflowId, cancellationToken);
        }

        public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
            => _inner.DeleteAsync(foundryExecutionId, workflowId, cancellationToken);
    }
}