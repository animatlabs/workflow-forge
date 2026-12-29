using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;
using WorkflowForge.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.Recovery;

public class CompensationResumeShould
{
    [Fact]
    public async Task PersistCompensationCheckpoint_GivenSlowProvider_BeforeForgeAsyncReturns()
    {
        var provider = new SlowSaveProvider(TimeSpan.FromMilliseconds(75));
        var options = new PersistenceOptions { InstanceId = "slow-cp-instance", WorkflowKey = "SlowCp" };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId!);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey!);

        var workflow = WorkflowForge.CreateWorkflow("SlowCp")
            .AddOperation(new ChargeStep(
                () => Task.CompletedTask,
                () => Task.CompletedTask))
            .AddOperation(new FlakyShipStep(() => { }, () => true))
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("SlowCp");
        foundry.UsePersistence(provider, options);
        var smith = WorkflowForge.CreateSmith();
        smith.EnableCompensationCheckpointing(provider);

        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));

        var snapshot = await provider.TryLoadAsync(foundryKey, workflowKey);
        Assert.NotNull(snapshot);
        Assert.True(
            snapshot.Properties.TryGetValue("__wf_persistence_compensated_indices__", out var raw)
            && raw is List<int> indices
            && indices.Contains(0),
            "Post-compensation checkpoint must be durable before ForgeAsync returns.");
    }

    private sealed class SlowSaveProvider : IWorkflowPersistenceProvider
    {
        private readonly InMemoryProvider _inner = new();
        private readonly TimeSpan _delay;

        public SlowSaveProvider(TimeSpan delay) => _delay = delay;

        public async Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            await Task.Delay(_delay, cancellationToken).ConfigureAwait(false);
            await _inner.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
            => _inner.TryLoadAsync(f, w, cancellationToken);

        public Task DeleteAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
            => _inner.DeleteAsync(f, w, cancellationToken);
    }

    private sealed class InMemoryProvider : IWorkflowPersistenceProvider
    {
        private readonly Dictionary<(Guid, Guid), WorkflowExecutionSnapshot> _store = new();

        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            _store[(snapshot.FoundryExecutionId, snapshot.WorkflowId)] = snapshot;
            return Task.CompletedTask;
        }

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
        {
            _store.TryGetValue((f, w), out var s);
            return Task.FromResult<WorkflowExecutionSnapshot?>(s);
        }

        public Task DeleteAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
        {
            _store.Remove((f, w));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ReExecuteCompensatedStep_GivenFailureCompensationAndRecovery()
    {
        var provider = new InMemoryProvider();
        var options = new PersistenceOptions { InstanceId = "charge-ship-instance", WorkflowKey = "ChargeShip" };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId!);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey!);

        var chargeUndone = false;
        var chargeExecutions = 0;
        var shipExecutions = 0;
        var shipFailuresBeforeSuccess = 0;

        var workflow = WorkflowForge.CreateWorkflow("ChargeShip")
            .AddOperation(new ChargeStep(() => { chargeExecutions++; return Task.CompletedTask; }, () =>
            {
                chargeUndone = true;
                return Task.CompletedTask;
            }))
            .AddOperation(new FlakyShipStep(() => shipExecutions++, () =>
            {
                if (shipFailuresBeforeSuccess < 1)
                {
                    shipFailuresBeforeSuccess++;
                    return true;
                }

                return false;
            }))
            .Build();

        using (var foundry = WorkflowForge.CreateFoundry("ChargeShip"))
        {
            foundry.UsePersistence(provider, options);
            var smith = WorkflowForge.CreateSmith();
            smith.EnableCompensationCheckpointing(provider);
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
            Assert.True(chargeUndone);
        }

        Assert.Equal(1, chargeExecutions);
        Assert.Equal(1, shipExecutions);

        using (var foundry = WorkflowForge.CreateFoundry("ChargeShip"))
        {
            foundry.UsePersistence(provider, options);
            var smith = WorkflowForge.CreateSmith();
            await smith.ForgeWithRecoveryAsync(
                workflow,
                foundry,
                provider,
                foundryKey,
                workflowKey,
                new RecoveryMiddlewareOptions { MaxRetryAttempts = 1 });

            Assert.Equal(2, chargeExecutions);
            Assert.Equal(2, shipExecutions);
        }
    }

    private sealed class ChargeStep : WorkflowOperationBase
    {
        private readonly Func<Task> _execute;
        private readonly Func<Task> _restore;

        public ChargeStep(Func<Task> execute, Func<Task> restore)
        {
            _execute = execute;
            _restore = restore;
        }

        public override string Name => "Charge";

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => _execute().ContinueWith(_ => (object?)null, cancellationToken, TaskContinuationOptions.None, TaskScheduler.Default);

        public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => _restore();
    }

    private sealed class FlakyShipStep : WorkflowOperationBase
    {
        private readonly Action _onExecute;
        private readonly Func<bool> _shouldFail;

        public FlakyShipStep(Action onExecute, Func<bool> shouldFail)
        {
            _onExecute = onExecute;
            _shouldFail = shouldFail;
        }

        public override string Name => "Ship";

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _onExecute();
            if (_shouldFail())
            {
                throw new InvalidOperationException("Ship failed");
            }

            return Task.FromResult<object?>(null);
        }
    }
}