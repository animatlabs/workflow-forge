using System;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using WorkflowForge.Loggers;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PauseTests;

public class ResumeShould
{
    private readonly Guid _foundryKey = Guid.NewGuid();
    private readonly Guid _workflowKey = Guid.NewGuid();
    private readonly TestPersistenceProvider _provider = new();
    private readonly PlainStep _charge = new("Charge");
    private readonly PlainStep _wait = new("Wait", _ => throw new WorkflowPausedException("approve"));
    private readonly RecoveryMiddlewareOptions _options = new() { MaxRetryAttempts = 3, BaseDelay = TimeSpan.FromMilliseconds(1) };

    [Fact]
    public async Task SaveProgress_GivenFailureCheckpointsAreOff()
    {
        using var foundry = CreateFoundry(new PersistenceOptions { PersistOnFailure = false, PersistOnOperationComplete = false });
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(CreateWorkflow(), foundry));

        var snapshot = await _provider.TryLoadAsync(_foundryKey, _workflowKey);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.NextOperationIndex);
    }

    [Fact]
    public async Task ReportStorageError_GivenPauseCannotBeSaved()
    {
        using var foundry = CreateFoundry(new PersistenceOptions { PersistOnOperationComplete = false });
        using var smith = WorkflowForge.CreateSmith();
        _provider.BeforeSave = _ => throw new TimeoutException("Storage is down");

        await Assert.ThrowsAsync<TimeoutException>(() => smith.ForgeAsync(CreateWorkflow(), foundry));
    }

    [Fact]
    public async Task RunWaitStepOnce_GivenForgeWithRecoveryPauses()
    {
        using var foundry = CreateFoundry();
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeWithRecoveryAsync(
            CreateWorkflow(), foundry, _provider, _foundryKey, _workflowKey, _options));

        Assert.Equal(1, _wait.Executions);
    }

    [Fact]
    public async Task RunWaitStepOncePerCall_GivenRecoveryFindsPausedWorkflow()
    {
        for (var call = 0; call < 2; call++)
        {
            using var foundry = CreateFoundry();
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeWithRecoveryAsync(
                CreateWorkflow(), foundry, _provider, _foundryKey, _workflowKey, _options));
        }

        Assert.Equal(2, _wait.Executions);
        Assert.Equal(1, _charge.Executions);
    }

    [Fact]
    public async Task RunWaitStepOnce_GivenCoordinatorResumesPausedWorkflow()
    {
        using (var foundry = CreateFoundry())
        using (var smith = WorkflowForge.CreateSmith())
        {
            await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(CreateWorkflow(), foundry));
        }

        var coordinator = new RecoveryCoordinator(_provider, NullLogger.Instance, _options);
        await Assert.ThrowsAsync<WorkflowPausedException>(
            () => coordinator.ResumeAsync(() => CreateFoundry(), CreateWorkflow, _foundryKey, _workflowKey));

        Assert.Equal(2, _wait.Executions);
        Assert.Equal(1, _charge.Executions);
    }

    private IWorkflow CreateWorkflow() =>
        WorkflowForge.CreateWorkflow("Order").AddOperation(_charge).AddOperation(_wait).Build();

    private IWorkflowFoundry CreateFoundry(PersistenceOptions? options = null)
    {
        var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(_provider, options ?? new PersistenceOptions());
        return foundry.BindPersistenceSnapshotKeys(_foundryKey, _workflowKey);
    }
}
