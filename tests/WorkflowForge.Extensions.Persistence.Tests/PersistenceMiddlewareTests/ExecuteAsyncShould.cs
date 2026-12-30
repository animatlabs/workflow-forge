using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceMiddlewareTests;

public class ExecuteAsyncShould
{
    private readonly Guid _foundryKey = Guid.NewGuid();
    private readonly Guid _workflowKey = Guid.NewGuid();

    [Fact]
    public async Task SaveCheckpointAndKeepOriginalError_GivenTokenIsCancelledWhenStepFails()
    {
        var provider = new TestPersistenceProvider();
        using var cancellation = new CancellationTokenSource();
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(new PlainStep("First"))
            .AddOperation(new PlainStep("Second", _ =>
            {
                cancellation.Cancel();
                throw new InvalidOperationException("Original error");
            }))
            .Build();
        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider, new PersistenceOptions { PersistOnOperationComplete = false })
            .BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
        using var smith = WorkflowForge.CreateSmith();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => smith.ForgeAsync(workflow, foundry, cancellation.Token));

        Assert.Equal("Original error", error.Message);
        var snapshot = await provider.TryLoadAsync(_foundryKey, _workflowKey);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.NextOperationIndex);
    }

    [Fact]
    public async Task RecordFinishedStep_GivenTokenIsCancelledAsTheStepFinishes()
    {
        var provider = new TestPersistenceProvider();
        using var cancellation = new CancellationTokenSource();
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(new PlainStep("First", _ => cancellation.Cancel()))
            .AddOperation(new PlainStep("Second"))
            .Build();
        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider).BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => smith.ForgeAsync(workflow, foundry, cancellation.Token));

        var snapshot = await provider.TryLoadAsync(_foundryKey, _workflowKey);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.NextOperationIndex);
    }

    [Fact]
    public async Task ResumeAtInterruptedStep_GivenCallerCancelsMidStep()
    {
        var provider = new TestPersistenceProvider();
        using var cancellation = new CancellationTokenSource();
        var first = new PlainStep("First");
        var second = new PlainStep("Second", attempt =>
        {
            if (attempt == 1)
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            }
        });
        var third = new PlainStep("Third");
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(first)
            .AddOperation(second)
            .AddOperation(third)
            .Build();

        using (var foundry = WorkflowForge.CreateFoundry("Order"))
        {
            foundry.UsePersistence(provider).BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => smith.ForgeAsync(workflow, foundry, cancellation.Token));
        }

        var snapshot = await provider.TryLoadAsync(_foundryKey, _workflowKey);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.NextOperationIndex);

        using var resumedFoundry = WorkflowForge.CreateFoundry("Order");
        resumedFoundry.UsePersistence(provider).BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
        using var resumeSmith = WorkflowForge.CreateSmith();
        await resumeSmith.ForgeAsync(workflow, resumedFoundry);

        Assert.Equal(1, first.Executions);
        Assert.Equal(2, second.Executions);
        Assert.Equal(1, third.Executions);
    }

    [Fact]
    public async Task RecordFailedStepNotTheNextOne_GivenCurrentOperationIndexWhenHandInvokingMiddleware()
    {
        var provider = new TestPersistenceProvider();
        var middleware = new PersistenceMiddleware(provider);
        var workflow = WorkflowForge.CreateWorkflow("HandInvoked")
            .AddOperation(new PlainStep("First"))
            .AddOperation(new PlainStep("Second", _ => throw new InvalidOperationException("boom")))
            .AddOperation(new PlainStep("Third"))
            .Build();

        var foundryExecutionId = Guid.Empty;
        using (var foundry = WorkflowForge.CreateFoundry("HandInvoked"))
        {
            foundryExecutionId = foundry.ExecutionId;
            foundry.SetCurrentWorkflow(workflow);

            // Hand invocation must publish the position exactly as the production foundry does:
            // the middleware reads CurrentOperationIndex and has no other position source.
            foundry.Properties[FoundryPropertyKeys.CurrentOperationIndex] = 0;
            await middleware.ExecuteAsync(
                workflow.Operations[0], foundry, null, _ => Task.FromResult<object?>(null));

            foundry.Properties[FoundryPropertyKeys.CurrentOperationIndex] = 1;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                middleware.ExecuteAsync(
                    workflow.Operations[1], foundry, null, _ => throw new InvalidOperationException("boom")));
        }

        var snapshot = await provider.TryLoadAsync(foundryExecutionId, workflow.Id);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.NextOperationIndex);
    }

    [Fact]
    public async Task UseSeparateKeys_GivenTwoWorkflowsOnOneFoundryWithoutBoundKeys()
    {
        var provider = new TestPersistenceProvider();
        var savedWorkflowIds = new System.Collections.Generic.HashSet<Guid>();
        provider.BeforeSave = snapshot => savedWorkflowIds.Add(snapshot.WorkflowId);
        var first = WorkflowForge.CreateWorkflow("First").AddOperation(new PlainStep("A")).Build();
        var second = WorkflowForge.CreateWorkflow("Second").AddOperation(new PlainStep("B")).Build();
        using var foundry = WorkflowForge.CreateFoundry("Shared");
        foundry.UsePersistence(provider);
        using var smith = WorkflowForge.CreateSmith();

        await smith.ForgeAsync(first, foundry);
        await smith.ForgeAsync(second, foundry);

        Assert.Equal(2, savedWorkflowIds.Count);
    }

    [Fact]
    public async Task KeepOriginalError_GivenFailureCheckpointCannotBeSaved()
    {
        var provider = new TestPersistenceProvider { BeforeSave = _ => throw new IOException("Disk full") };
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(new PlainStep("First", _ => throw new InvalidOperationException("Original error")))
            .Build();
        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider);
        using var smith = WorkflowForge.CreateSmith();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.Equal("Original error", error.Message);
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenBoundKeysConflictWithOptions()
    {
        var step = new PlainStep("First");
        var workflow = WorkflowForge.CreateWorkflow("Order").AddOperation(step).Build();
        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(new TestPersistenceProvider(), new PersistenceOptions { InstanceId = "order-1" })
            .BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.Equal(0, step.Executions);
    }

    [Fact]
    public async Task RestoreProperties_GivenCheckpointAtFirstOperation()
    {
        var provider = new TestPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(new PlainStep("First"))
            .Build();
        await provider.SaveAsync(new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Order",
            NextOperationIndex = 0,
            Properties = new System.Collections.Generic.Dictionary<string, object?> { ["orderId"] = "A-42" },
        });

        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider).BindPersistenceSnapshotKeys(foundryKey, workflowKey);
        using var smith = WorkflowForge.CreateSmith();

        await smith.ForgeAsync(workflow, foundry);

        Assert.Equal("A-42", foundry.Properties["orderId"]);
    }
}
