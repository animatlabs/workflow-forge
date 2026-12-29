using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceMiddlewareTests;

/// <summary>
/// Regression tests for provider load counts: a run loads the snapshot once at its first operation
/// instead of once per operation, and a new run on the same foundry loads again.
/// </summary>
public class LoadOncePerRunShould
{
    private sealed class CountingProvider : IWorkflowPersistenceProvider
    {
        private readonly TestPersistenceProvider _inner = new();

        public int Loads { get; private set; }

        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
            => _inner.SaveAsync(snapshot, cancellationToken);

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
        {
            Loads++;
            return _inner.TryLoadAsync(foundryExecutionId, workflowId, cancellationToken);
        }

        public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
            => _inner.DeleteAsync(foundryExecutionId, workflowId, cancellationToken);
    }

    [Fact]
    public async Task LoadSnapshotOnce_GivenMultiOperationRun()
    {
        var provider = new CountingProvider();
        var workflow = WorkflowForge.CreateWorkflow("ThreeSteps")
            .AddOperation(new PlainStep("First"))
            .AddOperation(new PlainStep("Second"))
            .AddOperation(new PlainStep("Third"))
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("ThreeSteps");
        foundry.UsePersistence(provider);
        using var smith = WorkflowForge.CreateSmith();

        await smith.ForgeAsync(workflow, foundry);

        Assert.Equal(1, provider.Loads);
    }

    [Fact]
    public async Task ReloadSnapshot_GivenSecondRunOnSameFoundry()
    {
        var provider = new CountingProvider();
        var attempts = 0;
        var first = new PlainStep("First");
        var workflow = WorkflowForge.CreateWorkflow("TwoSteps")
            .AddOperation(first)
            .AddOperation(new PlainStep("Flaky", _ =>
            {
                if (attempts++ == 0)
                {
                    throw new InvalidOperationException("Flaky failed");
                }
            }))
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("TwoSteps");
        foundry.UsePersistence(provider);
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        await smith.ForgeAsync(workflow, foundry);

        Assert.Equal(2, provider.Loads);
        Assert.Equal(1, first.Executions);
    }
}
