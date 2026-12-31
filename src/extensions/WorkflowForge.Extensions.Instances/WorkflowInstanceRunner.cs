using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Instances.Abstractions;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances
{
    /// <summary>
    /// Starts workflow instances and resumes them when signals arrive. State is stored in
    /// <see cref="IWorkflowPersistenceProvider"/> (in-memory by default).
    /// </summary>
    public sealed class WorkflowInstanceRunner
    {
        private static readonly Guid WorkflowSnapshotId = InstancePersistence.WorkflowSnapshotId;

        private readonly IWorkflowPersistenceProvider _provider;
        private readonly IWorkflowRegistry _registry;
        private readonly Func<IWorkflowSmith> _smithFactory;
        private readonly Action<IWorkflowFoundry, Guid>? _configureFoundry;

        /// <summary>Raised when an instance is registered and its first run starts. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? Started;

        /// <summary>Raised when a run pauses on a wait step. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? Waiting;

        /// <summary>Raised when a signal is accepted for a waiting instance, before the resume run. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? SignalReceived;

        /// <summary>Raised when an instance transitions back to running via a signal or an explicit resume. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? Resumed;

        /// <summary>Raised when a run reaches the end of the workflow. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? Completed;

        /// <summary>Raised when a run fails or a wait times out; carries the exception. Observers must not throw; exceptions are isolated.</summary>
        public event EventHandler<WorkflowInstanceLifecycleEventArgs>? Failed;

        /// <summary>Creates a runner with an in-memory persistence provider.</summary>
        /// <param name="registry">Workflow name/version resolution.</param>
        public WorkflowInstanceRunner(IWorkflowRegistry registry)
            : this(new InMemoryWorkflowPersistenceProvider(), registry)
        {
        }

        /// <summary>Creates a runner with the supplied provider.</summary>
        /// <param name="provider">Persistence store for instance snapshots.</param>
        /// <param name="registry">Workflow name/version resolution.</param>
        public WorkflowInstanceRunner(IWorkflowPersistenceProvider provider, IWorkflowRegistry registry)
            : this(provider, registry, () => WorkflowForge.CreateSmith(), configureFoundry: null)
        {
        }

        /// <summary>Creates a runner with optional smith and foundry hooks (tests and extra middleware).</summary>
        /// <param name="provider">Persistence store for instance snapshots.</param>
        /// <param name="registry">Workflow name/version resolution.</param>
        /// <param name="smithFactory">Factory used for each run (other constructors use the default smith from the core library).</param>
        /// <param name="configureFoundry">Optional callback invoked after the foundry is created and before execution starts.</param>
        public WorkflowInstanceRunner(
            IWorkflowPersistenceProvider provider,
            IWorkflowRegistry registry,
            Func<IWorkflowSmith> smithFactory,
            Action<IWorkflowFoundry, Guid>? configureFoundry = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _smithFactory = smithFactory ?? throw new ArgumentNullException(nameof(smithFactory));
            _configureFoundry = configureFoundry;
        }

        /// <summary>
        /// Registers a new instance, persists initial orchestration metadata, and runs the workflow to completion,
        /// a <see cref="Models.WorkflowInstanceStatus.Waiting"/> pause, failure, or cancellation.
        /// </summary>
        /// <param name="workflowName">Registered workflow name.</param>
        /// <param name="workflowVersion">Registered workflow version.</param>
        /// <param name="input">Optional payload stored on the snapshot (<see cref="InstancePropertyKeys.Input"/>).</param>
        /// <param name="instanceId">Optional stable id; when omitted a new <see cref="Guid"/> is assigned.</param>
        /// <param name="cancellationToken">Token observed during the run; cancellation marks the instance <see cref="Models.WorkflowInstanceStatus.Interrupted"/>.</param>
        /// <returns>The instance identifier.</returns>
        /// <exception cref="InvalidOperationException">Workflow is not registered, or the instance id already exists. Duplicate detection is atomic when the provider implements <see cref="IWorkflowPersistenceConditionalSave"/>; other providers only check before the run starts.</exception>
        /// <exception cref="OperationCanceledException">The run was cancelled via <paramref name="cancellationToken"/>.</exception>
        public async Task<Guid> StartAsync(
            string workflowName,
            int workflowVersion,
            object? input = null,
            Guid? instanceId = null,
            CancellationToken cancellationToken = default)
        {
            if (!_registry.TryResolve(workflowName, workflowVersion, out var factory) || factory == null)
            {
                throw new InvalidOperationException(
                    $"Workflow '{workflowName}' version {workflowVersion} is not registered.");
            }

            var id = instanceId ?? Guid.NewGuid();
            var existing = await _provider.TryLoadAsync(id, WorkflowSnapshotId, cancellationToken).ConfigureAwait(false);
            if (existing != null)
            {
                throw new InvalidOperationException($"Instance '{id}' already exists.");
            }

            var initial = BuildSnapshot(id, workflowName, workflowVersion, WorkflowInstanceStatus.Running, null);
            ApplyOrchestrationMetadata(initial, input);
            await EnsureCreatedAsync(initial, cancellationToken).ConfigureAwait(false);
            RaiseTransition(Started, id, workflowName, workflowVersion, WorkflowInstanceTransition.Started);

            await RunWorkflowAsync(id, workflowName, workflowVersion, factory, cancellationToken).ConfigureAwait(false);
            return id;
        }

        /// <summary>
        /// Delivers an external signal to a <see cref="Models.WorkflowInstanceStatus.Waiting"/> instance and resumes execution.
        /// Signals arriving while the instance is still <see cref="Models.WorkflowInstanceStatus.Running"/> are rejected,
        /// not buffered — redeliver them after the instance pauses. The instance id addresses the target, so the
        /// wait's event key (when present) is not matched here; use <see cref="PublishSignalAsync"/> for key correlation.
        /// </summary>
        /// <param name="instanceId">Target instance.</param>
        /// <param name="signalName">Must match the name passed to <see cref="Operations.WaitForSignalWorkflowOperation"/>.</param>
        /// <param name="payload">Optional value stored for the wait operation before resume.</param>
        /// <param name="cancellationToken">Token observed while resuming the workflow.</param>
        /// <exception cref="ArgumentException"><paramref name="signalName"/> is null or whitespace.</exception>
        /// <exception cref="InvalidOperationException">Instance not found, not waiting, wrong signal, workflow unregistered, or concurrent update.</exception>
        public async Task SignalAsync(
            Guid instanceId,
            string signalName,
            object? payload = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            var delivery = await TryDeliverSignalAsync(instanceId, signalName, payload, cancellationToken).ConfigureAwait(false);
            switch (delivery.Status)
            {
                case SignalDeliveryStatus.NotWaiting:
                    throw new InvalidOperationException(
                        $"Instance '{instanceId}' is not waiting for a signal (status={delivery.ObservedStatus}).");
                case SignalDeliveryStatus.ConcurrentConflict:
                    throw new InvalidOperationException(
                        $"Concurrent update detected for instance '{instanceId}'. Retry the signal.");
            }

            RaiseTransition(
                SignalReceived,
                instanceId, delivery.WorkflowName, delivery.WorkflowVersion,
                WorkflowInstanceTransition.SignalReceived,
                signalName, delivery.ExpectedEventKey, payload);
            RaiseTransition(
                Resumed,
                instanceId, delivery.WorkflowName, delivery.WorkflowVersion,
                WorkflowInstanceTransition.Resumed,
                signalName, delivery.ExpectedEventKey);

            await RunWorkflowAsync(
                    instanceId, delivery.WorkflowName, delivery.WorkflowVersion, delivery.Factory, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Publishes a signal to every waiting instance that matches the signal name and event key, resuming each
        /// one. Waits without an event key match a publish without a key; keyed waits match only the exact key.
        /// Instances that are still <see cref="Models.WorkflowInstanceStatus.Running"/> are skipped, not buffered —
        /// republish after they pause. Each delivery is guarded by the provider's conditional save, so concurrent
        /// publishes deliver to an instance at most once.
        /// </summary>
        /// <param name="signalName">Signal name to match.</param>
        /// <param name="eventKey">Optional event key; when null only keyless waits match.</param>
        /// <param name="payload">Optional value stored for every matched wait operation before resume.</param>
        /// <param name="cancellationToken">Token observed while resuming the workflows.</param>
        /// <returns>Ids of the instances this call delivered to; instances that lost a concurrent race or moved on are absent.</returns>
        /// <exception cref="ArgumentException"><paramref name="signalName"/> is null or whitespace, or <paramref name="eventKey"/> is empty or whitespace.</exception>
        /// <exception cref="NotSupportedException">The persistence provider does not implement <see cref="IWorkflowInstanceQuery"/>.</exception>
        /// <exception cref="AggregateException">Collected per-instance failures, thrown after every waiter was attempted. Delivered instances keep their new status; inspect them with <see cref="TryGetAsync"/>.</exception>
        public async Task<IReadOnlyList<Guid>> PublishSignalAsync(
            string signalName,
            string? eventKey = null,
            object? payload = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            if (eventKey != null && string.IsNullOrWhiteSpace(eventKey))
            {
                throw new ArgumentException("Event key must not be empty or whitespace; pass null to match keyless waits.", nameof(eventKey));
            }

            if (_provider is not IWorkflowInstanceQuery query)
            {
                throw new NotSupportedException(
                    $"'{_provider.GetType().Name}' does not implement IWorkflowInstanceQuery, so waiting instances cannot be looked up by signal. " +
                    "Use SignalAsync with an instance id instead.");
            }

            var waiters = await query.FindWaitingAsync(signalName, eventKey, cancellationToken).ConfigureAwait(false);
            var delivered = new List<Guid>();
            var failures = new List<Exception>();
            foreach (var waiter in waiters)
            {
                try
                {
                    var delivery = await TryDeliverSignalAsync(
                        waiter, signalName, payload, cancellationToken, eventKey, validateEventKey: true).ConfigureAwait(false);
                    if (delivery.Status != SignalDeliveryStatus.Delivered)
                    {
                        // Another delivery won the instance between the query and this save, or the
                        // instance moved on; it was signaled at most once either way.
                        continue;
                    }

                    delivered.Add(waiter);
                    RaiseTransition(
                        SignalReceived,
                        waiter, delivery.WorkflowName, delivery.WorkflowVersion,
                        WorkflowInstanceTransition.SignalReceived,
                        signalName, delivery.ExpectedEventKey, payload);
                    RaiseTransition(
                        Resumed,
                        waiter, delivery.WorkflowName, delivery.WorkflowVersion,
                        WorkflowInstanceTransition.Resumed,
                        signalName, delivery.ExpectedEventKey);
                    await RunWorkflowAsync(
                            waiter, delivery.WorkflowName, delivery.WorkflowVersion, delivery.Factory, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    failures.Add(ex);
                }
            }

            if (failures.Count > 0)
            {
                throw new AggregateException(
                    $"Publishing signal '{signalName}' failed for {failures.Count} waiter(s); {delivered.Count} were delivered.",
                    failures);
            }

            return delivered;
        }

        /// <summary>
        /// Fails every waiting instance whose <see cref="Operations.WaitForSignalWorkflowOperation"/> wait timeout has
        /// elapsed. The runner runs no timer of its own; hosts call this on a schedule (or before handling requests)
        /// so expiry stays explicit. Waits without a timeout are never expired. Each expiry is guarded by the
        /// provider's conditional save, so an instance that was signaled concurrently is left to that delivery.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Ids of the instances this call expired; instances that lost a race are retried on the next sweep.</returns>
        /// <exception cref="NotSupportedException">The persistence provider does not implement <see cref="IWorkflowInstanceQuery"/>.</exception>
        public async Task<IReadOnlyList<Guid>> ExpireTimedOutWaitsAsync(CancellationToken cancellationToken = default)
        {
            if (_provider is not IWorkflowInstanceQuery query)
            {
                throw new NotSupportedException(
                    $"'{_provider.GetType().Name}' does not implement IWorkflowInstanceQuery, so waiting instances cannot be scanned for expiry.");
            }

            var waiting = await query.FindWaitingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var expired = new List<Guid>();
            foreach (var instanceId in waiting)
            {
                var (snapshot, expectedVersion) = await LoadWithVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
                if (snapshot == null
                    || !TryReadWaitingSince(snapshot.Properties, out var waitingSince)
                    || !TryReadWaitTimeout(snapshot.Properties, out var waitTimeout))
                {
                    continue;
                }

                if (DateTimeOffset.UtcNow - waitingSince < waitTimeout)
                {
                    continue;
                }

                var record = ToRecord(instanceId, snapshot, expectedVersion);
                // Keep the expected signal and event key so the failed record still shows what
                // the instance was waiting on when the deadline passed.
                ApplyStatus(snapshot, WorkflowInstanceStatus.Failed, record.ExpectedSignalName, record.ExpectedEventKey);
                snapshot.Properties.Remove(InstancePropertyKeys.WaitTimeout);
                if (!await TryConditionalSaveAsync(snapshot, expectedVersion, cancellationToken).ConfigureAwait(false))
                {
                    // A concurrent signal or expiry won this instance; it is no longer waiting.
                    continue;
                }

                expired.Add(instanceId);
                RaiseTransition(
                    Failed,
                    instanceId, record.WorkflowName, record.WorkflowVersion,
                    WorkflowInstanceTransition.Failed,
                    record.ExpectedSignalName,
                    record.ExpectedEventKey,
                    exception: new TimeoutException(
                        $"Wait for signal '{record.ExpectedSignalName}' exceeded its timeout of {waitTimeout}."));
            }

            return expired;
        }

        private static bool TryReadWaitingSince(Dictionary<string, object?> properties, out DateTimeOffset waitingSince)
        {
            if (properties.TryGetValue(InstanceSnapshotKeys.WaitingSince, out var raw) && raw != null)
            {
                var text = raw as string;
                if (text == null && raw is JsonElement element && element.ValueKind == JsonValueKind.String)
                {
                    text = element.GetString();
                }

                if (text != null && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out waitingSince))
                {
                    return true;
                }
            }

            waitingSince = default;
            return false;
        }

        private static bool TryReadWaitTimeout(Dictionary<string, object?> properties, out TimeSpan waitTimeout)
        {
            if (properties.TryGetValue(InstancePropertyKeys.WaitTimeout, out var raw) && raw != null)
            {
                long ticks;
                switch (raw)
                {
                    case long l:
                        ticks = l;
                        break;
                    case int i:
                        ticks = i;
                        break;
                    case JsonElement number when number.ValueKind == JsonValueKind.Number && number.TryGetInt64(out var jsonTicks):
                        ticks = jsonTicks;
                        break;
                    case string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                        ticks = parsed;
                        break;
                    default:
                        waitTimeout = default;
                        return false;
                }

                if (ticks > 0)
                {
                    waitTimeout = TimeSpan.FromTicks(ticks);
                    return true;
                }
            }

            waitTimeout = default;
            return false;
        }

        /// <summary>
        /// Resumes a run that stopped without a terminal status (for example <see cref="Models.WorkflowInstanceStatus.Interrupted"/> or <see cref="Models.WorkflowInstanceStatus.Waiting"/>).
        /// </summary>
        /// <param name="instanceId">Target instance.</param>
        /// <param name="cancellationToken">Token observed while resuming the workflow.</param>
        /// <exception cref="InvalidOperationException">Instance not found, already completed or failed, workflow unregistered, or a concurrent resume or signal won the transition to running.</exception>
        public async Task ResumeAsync(Guid instanceId, CancellationToken cancellationToken = default)
        {
            var (snapshot, expectedVersion) = await LoadWithVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
            if (snapshot == null)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var record = ToRecord(instanceId, snapshot, expectedVersion);
            if (record.Status is WorkflowInstanceStatus.Running
                or WorkflowInstanceStatus.Completed
                or WorkflowInstanceStatus.Failed)
            {
                throw new InvalidOperationException(
                    $"Instance '{instanceId}' cannot be resumed (status={record.Status}).");
            }

            if (!_registry.TryResolve(record.WorkflowName, record.WorkflowVersion, out var factory) || factory == null)
            {
                throw new InvalidOperationException(
                    $"Workflow '{record.WorkflowName}' version {record.WorkflowVersion} is not registered.");
            }

            snapshot.Properties[InstanceSnapshotKeys.Status] = WorkflowInstanceStatus.Running.ToString();
            snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedSignal);
            snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedEventKey);
            snapshot.Properties.Remove(InstanceSnapshotKeys.WaitingSince);
            if (!await TryConditionalSaveAsync(snapshot, expectedVersion, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException(
                    $"Concurrent update detected for instance '{instanceId}'. Retry the resume.");
            }

            RaiseTransition(
                Resumed,
                instanceId, record.WorkflowName, record.WorkflowVersion,
                WorkflowInstanceTransition.Resumed);

            await RunWorkflowAsync(instanceId, record.WorkflowName, record.WorkflowVersion, factory, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Deletes persisted orchestration state for an instance.</summary>
        /// <param name="instanceId">Target instance.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the snapshot is removed.</returns>
        public Task DeleteAsync(Guid instanceId, CancellationToken cancellationToken = default)
            => _provider.DeleteAsync(instanceId, WorkflowSnapshotId, cancellationToken);

        /// <summary>Loads orchestration metadata for an instance when it exists.</summary>
        /// <param name="instanceId">Target instance.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A record when persisted; otherwise <c>null</c>.</returns>
        public async Task<WorkflowInstanceRecord?> TryGetAsync(Guid instanceId, CancellationToken cancellationToken = default)
        {
            var (snapshot, concurrencyVersion) = await LoadWithVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
            return snapshot == null ? null : ToRecord(instanceId, snapshot, concurrencyVersion);
        }

        private async Task<SignalDelivery> TryDeliverSignalAsync(
            Guid instanceId,
            string signalName,
            object? payload,
            CancellationToken cancellationToken,
            string? expectedEventKey = null,
            bool validateEventKey = false)
        {
            var (snapshot, expectedVersion) = await LoadWithVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
            if (snapshot == null)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var record = ToRecord(instanceId, snapshot, expectedVersion);
            if (record.Status != WorkflowInstanceStatus.Waiting)
            {
                return new SignalDelivery { Status = SignalDeliveryStatus.NotWaiting, ObservedStatus = record.Status };
            }

            if (!string.Equals(record.ExpectedSignalName, signalName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Instance '{instanceId}' expects signal '{record.ExpectedSignalName}', not '{signalName}'.");
            }

            if (validateEventKey && !string.Equals(record.ExpectedEventKey, expectedEventKey, StringComparison.Ordinal))
            {
                return new SignalDelivery { Status = SignalDeliveryStatus.NotWaiting, ObservedStatus = record.Status };
            }

            if (!_registry.TryResolve(record.WorkflowName, record.WorkflowVersion, out var factory) || factory == null)
            {
                throw new InvalidOperationException(
                    $"Workflow '{record.WorkflowName}' version {record.WorkflowVersion} is not registered.");
            }

            var payloadKey = InstancePropertyKeys.SignalPayload(signalName);
            snapshot.Properties[payloadKey] = payload;
            snapshot.Properties[InstanceSnapshotKeys.Status] = WorkflowInstanceStatus.Running.ToString();
            snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedSignal);
            snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedEventKey);
            snapshot.Properties.Remove(InstanceSnapshotKeys.WaitingSince);

            if (!await TryConditionalSaveAsync(snapshot, expectedVersion, cancellationToken).ConfigureAwait(false))
            {
                return new SignalDelivery { Status = SignalDeliveryStatus.ConcurrentConflict, ObservedStatus = record.Status };
            }

            return new SignalDelivery
            {
                Status = SignalDeliveryStatus.Delivered,
                WorkflowName = record.WorkflowName,
                WorkflowVersion = record.WorkflowVersion,
                ExpectedEventKey = record.ExpectedEventKey,
                Factory = factory,
            };
        }

        private enum SignalDeliveryStatus
        {
            Delivered,
            NotWaiting,
            ConcurrentConflict,
        }

        private sealed class SignalDelivery
        {
            public SignalDeliveryStatus Status { get; set; }
            public WorkflowInstanceStatus ObservedStatus { get; set; }
            public string WorkflowName { get; set; } = string.Empty;
            public int WorkflowVersion { get; set; }
            public string? ExpectedEventKey { get; set; }
            public Func<IWorkflow> Factory { get; set; } = null!;
        }

        private async Task RunWorkflowAsync(
            Guid instanceId,
            string workflowName,
            int workflowVersion,
            Func<IWorkflow> factory,
            CancellationToken cancellationToken)
        {
            IWorkflow? workflow = null;
            IWorkflowFoundry? foundry = null;
            IWorkflowSmith? smith = null;
            try
            {
                workflow = factory();
                foundry = WorkflowForge.CreateFoundry(workflowName);
                foundry.BindPersistenceSnapshotKeys(instanceId, WorkflowSnapshotId);
                foundry.Properties[PersistenceOrchestrationMarkers.InstanceOrchestration] = true;
                foundry.Properties[InstanceSnapshotKeys.WorkflowName] = workflowName;
                foundry.Properties[InstanceSnapshotKeys.WorkflowVersion] = workflowVersion;
                smith = _smithFactory();

                var existingSnapshot = await _provider
                    .TryLoadAsync(instanceId, WorkflowSnapshotId, cancellationToken)
                    .ConfigureAwait(false);
                if (existingSnapshot != null)
                {
                    ApplyDeliveredSignals(existingSnapshot, foundry);
                    ApplyInstanceSnapshotMetadata(existingSnapshot, foundry);
                }

                _configureFoundry?.Invoke(foundry, instanceId);

                var persistenceOptions = InstancePersistence.CreateOptions();
                foundry.UsePersistence(_provider, persistenceOptions);
                foundry.SetCurrentWorkflow(workflow);

                await smith.ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
                await UpdateStatusAsync(instanceId, WorkflowInstanceStatus.Completed, null, null, CancellationToken.None)
                    .ConfigureAwait(false);
                RaiseTransition(Completed, instanceId, workflowName, workflowVersion, WorkflowInstanceTransition.Completed);
            }
            catch (WorkflowPausedException pause)
            {
                await UpdateStatusAsync(
                        instanceId,
                        WorkflowInstanceStatus.Waiting,
                        pause.SignalName,
                        pause.EventKey,
                        CancellationToken.None)
                    .ConfigureAwait(false);
                RaiseTransition(
                    Waiting,
                    instanceId, workflowName, workflowVersion,
                    WorkflowInstanceTransition.Waiting,
                    pause.SignalName, pause.EventKey);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await UpdateStatusAsync(
                        instanceId,
                        WorkflowInstanceStatus.Interrupted,
                        null,
                        null,
                        CancellationToken.None)
                    .ConfigureAwait(false);
                throw;
            }
            catch (Exception failure)
            {
                await UpdateStatusAsync(instanceId, WorkflowInstanceStatus.Failed, null, null, CancellationToken.None)
                    .ConfigureAwait(false);
                RaiseTransition(
                    Failed,
                    instanceId, workflowName, workflowVersion,
                    WorkflowInstanceTransition.Failed,
                    exception: failure);
                throw;
            }
            finally
            {
                smith?.Dispose();
                foundry?.Dispose();
                workflow?.Dispose();
            }
        }

        private void RaiseTransition(
            EventHandler<WorkflowInstanceLifecycleEventArgs>? handlers,
            Guid instanceId,
            string workflowName,
            int workflowVersion,
            WorkflowInstanceTransition transition,
            string? signalName = null,
            string? eventKey = null,
            object? payload = null,
            Exception? exception = null)
        {
            if (handlers == null)
            {
                return;
            }

            var args = new WorkflowInstanceLifecycleEventArgs(
                instanceId, workflowName, workflowVersion, transition, signalName, eventKey, payload, exception);
            foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<WorkflowInstanceLifecycleEventArgs>>())
            {
                try
                {
                    handler(this, args);
                }
                catch
                {
                    // Lifecycle handlers are observers; a throwing handler must not fail the run
                    // or block the remaining handlers.
                }
            }
        }

        private async Task UpdateStatusAsync(
            Guid instanceId,
            WorkflowInstanceStatus status,
            string? expectedSignal,
            string? expectedEventKey,
            CancellationToken cancellationToken)
        {
            const int maxSaveAttempts = 5;

            for (var attempt = 1; attempt <= maxSaveAttempts; attempt++)
            {
                var (snapshot, expectedVersion) = await LoadWithVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
                if (snapshot == null)
                {
                    return;
                }

                ApplyStatus(snapshot, status, expectedSignal, expectedEventKey);
                if (await TryConditionalSaveAsync(snapshot, expectedVersion, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                if (attempt == maxSaveAttempts)
                {
                    // A terminal status must eventually persist; after repeated conflicts fall
                    // back to an unconditional save rather than leave the instance Running.
                    await _provider.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
                    return;
                }
            }
        }

        private static void ApplyStatus(
            WorkflowExecutionSnapshot snapshot,
            WorkflowInstanceStatus status,
            string? expectedSignal,
            string? expectedEventKey)
        {
            snapshot.Properties[InstanceSnapshotKeys.Status] = status.ToString();
            if (expectedSignal == null)
            {
                snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedSignal);
                snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedEventKey);
            }
            else
            {
                snapshot.Properties[InstanceSnapshotKeys.ExpectedSignal] = expectedSignal;
                if (expectedEventKey == null)
                {
                    snapshot.Properties.Remove(InstanceSnapshotKeys.ExpectedEventKey);
                }
                else
                {
                    snapshot.Properties[InstanceSnapshotKeys.ExpectedEventKey] = expectedEventKey;
                }
            }

            if (status == WorkflowInstanceStatus.Waiting)
            {
                snapshot.Properties[InstanceSnapshotKeys.WaitingSince] = DateTimeOffset.UtcNow.ToString("O");
            }
            else
            {
                snapshot.Properties.Remove(InstanceSnapshotKeys.WaitingSince);
            }
        }

        private async Task EnsureCreatedAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken)
        {
            if (_provider is IWorkflowPersistenceConditionalSave conditional)
            {
                if (!await conditional.TrySaveIfVersionAsync(snapshot, 0, cancellationToken).ConfigureAwait(false))
                {
                    throw new InvalidOperationException($"Instance '{snapshot.FoundryExecutionId}' already exists.");
                }

                return;
            }

            await _provider.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }

        private async Task<bool> TryConditionalSaveAsync(
            WorkflowExecutionSnapshot snapshot,
            long expectedVersion,
            CancellationToken cancellationToken)
        {
            if (_provider is IWorkflowPersistenceConditionalSave conditional)
            {
                return await conditional.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken)
                    .ConfigureAwait(false);
            }

            await _provider.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
            return true;
        }

        private static void ApplyDeliveredSignals(WorkflowExecutionSnapshot snapshot, IWorkflowFoundry foundry)
        {
            foreach (var pair in snapshot.Properties.Where(
                         p => p.Key.StartsWith(InstancePropertyKeys.SignalPayloadPrefix, StringComparison.Ordinal)))
            {
                foundry.Properties[pair.Key] = pair.Value;
            }
        }

        private static void ApplyInstanceSnapshotMetadata(WorkflowExecutionSnapshot snapshot, IWorkflowFoundry foundry)
        {
            foreach (var pair in snapshot.Properties.Where(
                         p => p.Key.StartsWith(InstanceSnapshotKeys.ReservedPrefix, StringComparison.Ordinal)))
            {
                foundry.Properties[pair.Key] = pair.Value;
            }
        }

        private async Task<long> GetStoredConcurrencyVersionAsync(Guid instanceId, CancellationToken cancellationToken)
        {
            if (_provider is IWorkflowPersistenceConditionalSave conditional)
            {
                return await conditional.GetStoredVersionAsync(instanceId, WorkflowSnapshotId, cancellationToken)
                    .ConfigureAwait(false);
            }

            return 0L;
        }

        private async Task<(WorkflowExecutionSnapshot? Snapshot, long Version)> LoadWithVersionAsync(
            Guid instanceId,
            CancellationToken cancellationToken)
        {
            // Version before content: if a concurrent writer lands between the two reads, the
            // content is newer than the version we observed and the conditional save rejects it,
            // so the stale content is never written over the concurrent update.
            var version = await GetStoredConcurrencyVersionAsync(instanceId, cancellationToken).ConfigureAwait(false);
            var snapshot = await _provider.TryLoadAsync(instanceId, WorkflowSnapshotId, cancellationToken)
                .ConfigureAwait(false);
            return (snapshot, version);
        }

        private static WorkflowExecutionSnapshot BuildSnapshot(
            Guid instanceId,
            string workflowName,
            int workflowVersion,
            WorkflowInstanceStatus status,
            string? expectedSignal)
        {
            var snapshot = new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = instanceId,
                WorkflowId = WorkflowSnapshotId,
                WorkflowName = workflowName,
                NextOperationIndex = 0,
                Properties = new Dictionary<string, object?>
                {
                    [PersistenceOrchestrationMarkers.InstanceOrchestration] = true,
                    [InstanceSnapshotKeys.Status] = status.ToString(),
                    [InstanceSnapshotKeys.WorkflowName] = workflowName,
                    [InstanceSnapshotKeys.WorkflowVersion] = workflowVersion,
                },
            };

            if (expectedSignal != null)
            {
                snapshot.Properties[InstanceSnapshotKeys.ExpectedSignal] = expectedSignal;
            }

            return snapshot;
        }

        private static void ApplyOrchestrationMetadata(WorkflowExecutionSnapshot snapshot, object? input)
        {
            if (input != null)
            {
                snapshot.Properties[InstancePropertyKeys.Input] = input;
            }
        }

        private static int ReadInt32(object? value)
        {
            return value switch
            {
                int i => i,
                long l => (int)l,
                JsonElement je when je.ValueKind == JsonValueKind.Number => je.GetInt32(),
                string s when int.TryParse(s, out var parsed) => parsed,
                _ => 0
            };
        }

        private WorkflowInstanceRecord ToRecord(Guid instanceId, WorkflowExecutionSnapshot snapshot, long concurrencyVersion)
        {
            var properties = new Dictionary<string, object?>(snapshot.Properties);
            var status = WorkflowInstanceStatus.Running;
            if (properties.TryGetValue(InstanceSnapshotKeys.Status, out var statusObj) && statusObj != null)
            {
                // An unreadable status is safer to surface as Failed (terminal, not resumable) than as Running.
                status = Enum.TryParse(statusObj.ToString(), ignoreCase: true, out WorkflowInstanceStatus parsed)
                    ? parsed
                    : WorkflowInstanceStatus.Failed;
            }

            properties.TryGetValue(InstanceSnapshotKeys.ExpectedSignal, out var expected);
            properties.TryGetValue(InstanceSnapshotKeys.ExpectedEventKey, out var expectedKey);
            var workflowName = properties.TryGetValue(InstanceSnapshotKeys.WorkflowName, out var nameObj)
                ? nameObj?.ToString() ?? snapshot.WorkflowName
                : snapshot.WorkflowName;
            var version = 0;
            if (properties.TryGetValue(InstanceSnapshotKeys.WorkflowVersion, out var versionObj))
            {
                version = ReadInt32(versionObj);
            }

            return new WorkflowInstanceRecord
            {
                InstanceId = instanceId,
                WorkflowName = workflowName ?? string.Empty,
                WorkflowVersion = version,
                Status = status,
                ExpectedSignalName = expected?.ToString(),
                ExpectedEventKey = expectedKey?.ToString(),
                ConcurrencyVersion = concurrencyVersion,
                Properties = properties,
            };
        }
    }
}
