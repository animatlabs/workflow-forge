using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Abstractions;
using WorkflowForge.Extensions.Instances.Models;

namespace WorkflowForge.Extensions.Instances.Delivery
{
    /// <summary>Default ingress: forwards envelopes directly to the runner.</summary>
    public sealed class DirectWorkflowSignalDelivery : IWorkflowSignalDelivery
    {
        private readonly WorkflowInstanceRunner _runner;

        /// <summary>Creates delivery bound to a runner.</summary>
        /// <param name="runner">Runner that receives signals; the returned task completes when the resumed run reaches a terminal state or pauses.</param>
        public DirectWorkflowSignalDelivery(WorkflowInstanceRunner runner)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        }

        /// <inheritdoc cref="IWorkflowSignalDelivery.DeliverAsync"/>
        public Task DeliverAsync(WorkflowSignalEnvelope envelope, CancellationToken cancellationToken = default)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            if (envelope.InstanceId == Guid.Empty)
            {
                return _runner.PublishSignalAsync(
                    envelope.SignalName,
                    envelope.EventKey,
                    envelope.Payload,
                    cancellationToken);
            }

            return _runner.SignalAsync(
                envelope.InstanceId,
                envelope.SignalName,
                envelope.Payload,
                cancellationToken);
        }
    }
}