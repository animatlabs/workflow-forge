using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceMiddlewareTests;

/// <summary>
/// Regression tests for the default failure checkpoint: a plain <c>UsePersistence</c> foundry must
/// capture what compensation undid, without the host opting into
/// <see cref="PersistenceSmithExtensions.EnableCompensationCheckpointing"/> or the Recovery package.
/// </summary>
public class DefaultCompensationCheckpointShould
{
    [Fact]
    public async Task ReExecuteCompensatedStep_GivenPlainUsePersistenceResume()
    {
        var provider = new TestPersistenceProvider();
        var options = new PersistenceOptions { InstanceId = "plain-cp-instance", WorkflowKey = "PlainCp" };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId!);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey!);

        var charge = new ChargeStep();
        var workflow = WorkflowForge.CreateWorkflow("PlainCp")
            .AddOperation(charge)
            .AddOperation(new PlainStep("Ship", _ => throw new InvalidOperationException("Ship failed")))
            .Build();

        using (var foundry = WorkflowForge.CreateFoundry("PlainCp"))
        {
            foundry.UsePersistence(provider, options);
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        }

        var snapshot = await provider.TryLoadAsync(foundryKey, workflowKey);
        Assert.NotNull(snapshot);
        Assert.True(
            snapshot!.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var raw)
            && raw is List<int> indices
            && indices.Contains(0),
            "The default failure checkpoint must capture post-compensation state when the foundry lease ends.");

        using (var resume = WorkflowForge.CreateFoundry("PlainCp"))
        {
            resume.UsePersistence(provider, options);
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, resume));
        }

        Assert.Equal(2, charge.Executions);
    }

    [Fact]
    public async Task NotResurrectFailureCheckpoint_GivenSameFoundryCompletesAfterEarlierFailure()
    {
        var provider = new TestPersistenceProvider();
        var options = new PersistenceOptions { InstanceId = "disarm-instance", WorkflowKey = "Disarm" };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId!);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey!);

        var attempts = 0;
        var first = new PlainStep("First");
        var workflow = WorkflowForge.CreateWorkflow("Disarm")
            .AddOperation(first)
            .AddOperation(new PlainStep("Flaky", _ =>
            {
                if (attempts++ == 0)
                {
                    throw new InvalidOperationException("Flaky failed");
                }
            }))
            .Build();

        using (var foundry = WorkflowForge.CreateFoundry("Disarm"))
        {
            foundry.UsePersistence(provider, options);
            using var smith = WorkflowForge.CreateSmith();

            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
            await smith.ForgeAsync(workflow, foundry);
        }

        Assert.Equal(1, first.Executions);
        var snapshot = await provider.TryLoadAsync(foundryKey, workflowKey);
        Assert.Null(snapshot);
    }

    [Fact]
    public async Task KeepPauseCheckpoint_GivenDifferentWorkflowPausesAfterEarlierFailure()
    {
        var provider = new TestPersistenceProvider();
        var failing = WorkflowForge.CreateWorkflow("Failing")
            .AddOperation(new PlainStep("First"))
            .AddOperation(new PlainStep("Second", _ => throw new InvalidOperationException("fail")))
            .Build();
        var pausing = WorkflowForge.CreateWorkflow("Pausing")
            .AddOperation(new PlainStep("Wait", _ => throw new WorkflowPausedException("approve")))
            .Build();

        Guid foundryKey;
        using (var foundry = WorkflowForge.CreateFoundry("Shared"))
        {
            foundryKey = foundry.ExecutionId;
            foundry.UsePersistence(provider);
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(failing, foundry));
            await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(pausing, foundry));
        }

        var snapshot = await provider.TryLoadAsync(foundryKey, pausing.Id);
        Assert.NotNull(snapshot);
        Assert.Equal("Pausing", snapshot!.WorkflowName);
        Assert.Equal(0, snapshot.NextOperationIndex);
    }

    [Fact]
    public async Task NotThrowOnDispose_GivenFlushSaveFails()
    {
        var provider = new TestPersistenceProvider { BeforeSave = _ => throw new IOException("Disk full") };
        var workflow = WorkflowForge.CreateWorkflow("BrokenDisk")
            .AddOperation(new PlainStep("First"))
            .AddOperation(new PlainStep("Second", _ => throw new InvalidOperationException("Original error")))
            .Build();

        using (var foundry = WorkflowForge.CreateFoundry("BrokenDisk"))
        {
            foundry.UsePersistence(provider);
            using var smith = WorkflowForge.CreateSmith();
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        }
    }
}
