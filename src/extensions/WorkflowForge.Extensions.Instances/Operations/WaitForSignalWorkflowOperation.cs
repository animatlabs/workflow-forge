using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Extensions.Instances.Operations
{
    /// <summary>
    /// Blocks until the signal payload exists on the foundry, otherwise pauses without compensation.
    /// An optional event key narrows which published signals satisfy the wait; instance-addressed
    /// delivery via <see cref="WorkflowInstanceRunner.SignalAsync"/> ignores the key. An optional
    /// wait timeout lets <see cref="WorkflowInstanceRunner.ExpireTimedOutWaitsAsync"/> fail the
    /// instance once the deadline passes.
    /// </summary>
    public sealed class WaitForSignalWorkflowOperation : WorkflowOperationBase
    {
        private readonly string _signalName;
        private readonly TimeSpan? _waitTimeout;

        /// <summary>Creates a wait step for the given signal.</summary>
        /// <param name="signalName">Name matched by <see cref="WorkflowInstanceRunner.SignalAsync"/>.</param>
        /// <param name="eventKey">Optional correlation key; when set, publishing a signal wakes this wait only when the key matches.</param>
        /// <param name="waitTimeout">Optional deadline for the wait; when it elapses, <see cref="WorkflowInstanceRunner.ExpireTimedOutWaitsAsync"/> marks the instance failed.</param>
        public WaitForSignalWorkflowOperation(string signalName, string? eventKey = null, TimeSpan? waitTimeout = null)
        {
            _signalName = signalName ?? throw new ArgumentNullException(nameof(signalName));
            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            if (eventKey != null && string.IsNullOrWhiteSpace(eventKey))
            {
                throw new ArgumentException("Event key must not be empty or whitespace; pass null for a keyless wait.", nameof(eventKey));
            }

            if (waitTimeout.HasValue && waitTimeout.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(waitTimeout), "Wait timeout must be positive.");
            }

            EventKey = eventKey;
            _waitTimeout = waitTimeout;
        }

        /// <inheritdoc />
        public override string Name => EventKey == null
            ? $"WaitFor:{_signalName}"
            : $"WaitFor:{_signalName}:{EventKey}";

        /// <summary>Gets the optional correlation key this wait matches on publish.</summary>
        public string? EventKey { get; }

        /// <summary>Gets the optional deadline after which the wait may be expired.</summary>
        public TimeSpan? WaitTimeout { get => _waitTimeout; }

        /// <inheritdoc />
        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = InstancePropertyKeys.SignalPayload(_signalName);
            if (foundry.Properties.TryGetValue(key, out var payload))
            {
                foundry.Properties.TryRemove(key, out _);
                foundry.Properties.TryRemove(InstancePropertyKeys.WaitTimeout, out _);
                return Task.FromResult<object?>(payload);
            }

            if (_waitTimeout.HasValue)
            {
                // Persisted with the pause snapshot so the runner can expire the wait later.
                foundry.Properties[InstancePropertyKeys.WaitTimeout] = _waitTimeout.Value.Ticks;
            }

            throw new WorkflowPausedException(_signalName, EventKey, null);
        }
    }
}
