using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests;
using WorkflowForge.Extensions.Persistence.Abstractions;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.TryGetAsyncTests;

public class TryGetAsyncShould
{
    [Fact]
    public async Task ReturnNull_GivenUnknownInstance()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        var record = await runner.TryGetAsync(Guid.NewGuid());

        Assert.Null(record);
    }

    [Fact]
    public async Task ReturnWaitingRecord_GivenPausedWorkflow()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        var record = await runner.TryGetAsync(id);

        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.Equal("go", record.ExpectedSignalName);
    }

    [Fact]
    public async Task ReturnParsedVersion_GivenJsonBackedProvider()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Pay", 2, () => WorkflowForge.CreateWorkflow("Pay")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());

        var runner = new WorkflowInstanceRunner(new JsonRoundTripPersistenceProvider(), registry);
        var id = await runner.StartAsync("Pay", 2);

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.Equal("Pay", record!.WorkflowName);
        Assert.Equal(2, record.WorkflowVersion);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record.Status);
    }

    [Fact]
    public async Task ReportFailed_GivenUnrecognizedStoredStatus()
    {
        var runner = new WorkflowInstanceRunner(new CorruptStatusPersistenceProvider(), new WorkflowRegistry());

        var record = await runner.TryGetAsync(Guid.NewGuid());

        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Failed, record!.Status);
    }

    private sealed class CorruptStatusPersistenceProvider : IWorkflowPersistenceProvider
    {
        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
            => Task.FromResult<WorkflowExecutionSnapshot?>(new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = foundryExecutionId,
                WorkflowId = workflowId,
                WorkflowName = "Corrupt",
                Properties = new Dictionary<string, object?>
                {
                    [InstanceSnapshotKeys.Status] = "NotAStatus",
                },
            });

        public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}