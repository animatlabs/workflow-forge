using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.RecoveryExtensionsTests;

public class ForgeWithRecoveryAsyncShould
{
    private const string CompensatedIndicesKey = "__wf_persistence_compensated_indices__";
    private const string ResumeBlockedKey = "__wf_persistence_resume_blocked__";

    private readonly PersistenceOptions _matchingOptions = new()
    {
        InstanceId = Guid.NewGuid().ToString("N"),
        WorkflowKey = Guid.NewGuid().ToString("N")
    };

    private readonly Guid _foundryKey;
    private readonly Guid _workflowKey;

    public ForgeWithRecoveryAsyncShould()
    {
        _foundryKey = PersistenceMiddlewareShould.Deterministic(_matchingOptions.InstanceId!);
        _workflowKey = PersistenceMiddlewareShould.Deterministic(_matchingOptions.WorkflowKey!);
    }

    [Fact]
    public async Task ChargeBeforeShipping_GivenResumedRunFailsAndCompensates()
    {
        var provider = new TestPersistenceProvider();
        var charge = new ChargeStep();
        var balanceWhenShipped = -1;
        var ship = new PlainStep("Ship", attempt =>
        {
            if (attempt <= 2)
            {
                throw new InvalidOperationException("Ship failed");
            }

            balanceWhenShipped = charge.Balance;
        });
        var workflow = Build(charge, ship);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider));
        await RunAsync(workflow, provider);

        Assert.Equal(1, balanceWhenShipped);
        Assert.Equal(1, charge.Balance);
    }

    [Fact]
    public async Task SkipFinishedStep_GivenKeysArePassedOnlyToRecovery()
    {
        var provider = new TestPersistenceProvider();
        var first = new PlainStep("First");
        var second = new PlainStep("Second", FailOnFirstAttempt);
        var workflow = Build(first, second);
        var optionsWithoutKeys = new PersistenceOptions();

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider, optionsWithoutKeys));
        await RunAsync(workflow, provider, optionsWithoutKeys);

        Assert.Equal(1, first.Executions);
        Assert.Equal(2, second.Executions);
    }

    [Fact]
    public async Task NotRefundTwice_GivenChargeFailsAfterItWasCompensated()
    {
        var provider = new TestPersistenceProvider();
        var charge = new ChargeStep(attempt =>
        {
            if (attempt == 2)
            {
                throw new InvalidOperationException("Charge failed");
            }
        });
        var workflow = Build(charge, new PlainStep("Ship", FailOnFirstAttempt));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider));
        Assert.Equal(0, charge.Balance);

        await RunAsync(workflow, provider);

        Assert.Equal(1, charge.Balance);
    }

    [Fact]
    public async Task NotRepeatLaterFinishedStep_GivenEarlierStepWasCompensated()
    {
        var provider = new TestPersistenceProvider();
        var charge = new ChargeStep();
        var email = new PlainStep("Email");
        var workflow = Build(charge, email, new PlainStep("Ship", FailOnFirstAttempt));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider));
        await RunAsync(workflow, provider);

        Assert.Equal(2, charge.Executions);
        Assert.Equal(1, email.Executions);
    }

    [Fact]
    public async Task NotRepeatLaterFinishedStep_GivenCompensatedStepFailsWhenReRun()
    {
        var provider = new TestPersistenceProvider();
        var charge = new ChargeStep(attempt =>
        {
            if (attempt == 2)
            {
                throw new InvalidOperationException("Charge failed");
            }
        });
        var email = new PlainStep("Email");
        var workflow = Build(charge, email, new PlainStep("Ship", FailOnFirstAttempt));

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider));
        await RunAsync(workflow, provider);

        Assert.Equal(1, charge.Balance);
        Assert.Equal(1, email.Executions);
    }

    public static IEnumerable<object[]> SerializedIndexShapes()
    {
        yield return new object[] { (Func<object>)(() => new List<long> { 0L }) };
        yield return new object[] { (Func<object>)(() => new[] { 0L }) };
        yield return new object[] { (Func<object>)(() => new List<object> { 0L }) };
        yield return new object[] { (Func<object>)(() => new[] { 0 }) };
        yield return new object[] { (Func<object>)(() => new RawJson("[0]")) };
    }

    [Theory]
    [MemberData(nameof(SerializedIndexShapes))]
    public async Task ReRunCompensatedStepOnce_GivenIndicesChangedTypeInStorage(Func<object> create)
    {
        var provider = new TestPersistenceProvider((key, value) => key == CompensatedIndicesKey ? create() : value);
        var charge = new ChargeStep();
        var ship = new PlainStep("Ship", FailOnFirstAttempt);
        var audit = new PlainStep("Audit", FailOnFirstAttempt);
        var workflow = Build(charge, ship, audit);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(workflow, provider));
        Assert.Equal(0, charge.Balance);

        using var foundry = WorkflowForge.CreateFoundry("Resume");
        foundry.UsePersistence(provider, _matchingOptions);
        var smith = WorkflowForge.CreateSmith();
        WorkflowExecutionSnapshot? afterCharge = null;
        provider.BeforeSave = snapshot => afterCharge ??= snapshot;
        await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow, foundry));

        // The compensated charge step re-ran exactly once during the resume, even though the
        // stored compensated-indices value is not the in-memory list shape. The resume then
        // failed at the audit step and its own compensation refunded the re-made charge.
        Assert.Equal(2, charge.Executions);
        Assert.Equal(0, charge.Balance);
        Assert.NotNull(afterCharge);
        Assert.False(afterCharge!.Properties.ContainsKey(CompensatedIndicesKey));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenSnapshotIsInstanceOrchestrationMarked()
    {
        var provider = new TestPersistenceProvider();
        await provider.SaveAsync(new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = _foundryKey,
            WorkflowId = _workflowKey,
            NextOperationIndex = 1,
            Properties = new Dictionary<string, object?>
            {
                [PersistenceOrchestrationMarkers.InstanceOrchestration] = true
            }
        });
        var step = new PlainStep("First");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunAsync(Build(step, new PlainStep("Second")), provider));

        Assert.Contains("instance orchestration", error.Message);
        Assert.Equal(0, step.Executions);
    }

    [Fact]
    public async Task ThrowResumeBlocked_GivenReasonChangedTypeInStorage()
    {
        var provider = new TestPersistenceProvider((key, value) =>
            key == ResumeBlockedKey ? new RawJson(value!.ToString()!) : value);
        await provider.SaveAsync(new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = _foundryKey,
            WorkflowId = _workflowKey,
            NextOperationIndex = 1,
            Properties = new Dictionary<string, object?> { [ResumeBlockedKey] = "Refund failed" }
        });
        var step = new PlainStep("First");

        await Assert.ThrowsAsync<WorkflowPersistenceResumeBlockedException>(
            () => RunAsync(Build(step, new PlainStep("Second")), provider));

        Assert.Equal(0, step.Executions);
    }

    private static void FailOnFirstAttempt(int attempt)
    {
        if (attempt == 1)
        {
            throw new InvalidOperationException("First attempt failed");
        }
    }

    private static IWorkflow Build(params IWorkflowOperation[] steps)
    {
        var builder = WorkflowForge.CreateWorkflow("Order");
        foreach (var step in steps)
        {
            builder.AddOperation(step);
        }

        return builder.Build();
    }

    private async Task RunAsync(IWorkflow workflow, IWorkflowPersistenceProvider provider, PersistenceOptions? options = null)
    {
        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider, options ?? _matchingOptions);
        using var smith = WorkflowForge.CreateSmith();
        await smith.ForgeWithRecoveryAsync(
            workflow,
            foundry,
            provider,
            _foundryKey,
            _workflowKey,
            new RecoveryMiddlewareOptions { MaxRetryAttempts = 1, BaseDelay = TimeSpan.FromMilliseconds(1) });
    }

    /// <summary>Imitates a JSON element: not enumerable and not convertible, but ToString returns its text.</summary>
    private sealed class RawJson
    {
        private readonly string _text;

        public RawJson(string text) => _text = text;

        public override string ToString() => _text;
    }
}
