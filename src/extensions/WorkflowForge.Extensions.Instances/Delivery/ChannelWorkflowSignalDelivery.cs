using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Abstractions;
using WorkflowForge.Extensions.Instances.Models;

namespace WorkflowForge.Extensions.Instances.Delivery
{
    /// <summary>
    /// Buffers signals in a <see cref="Channel{WorkflowSignalEnvelope}"/> and drains them to the runner.
    /// </summary>
    public sealed class ChannelWorkflowSignalDelivery : IWorkflowSignalDelivery, IDisposable
    {
        private readonly Channel<WorkflowSignalEnvelope> _channel;
        private readonly WorkflowInstanceRunner _runner;
        private readonly Task _drainTask;
        private readonly CancellationTokenSource _cts = new();
        private bool _disposed;

        /// <summary>Invoked when a single signal fails; draining continues. Exceptions thrown by the handler are swallowed.</summary>
        public Action<WorkflowSignalEnvelope, Exception>? SignalFailed { get; set; }

        /// <summary>Creates a bounded channel delivery pipeline.</summary>
        /// <param name="runner">Runner that receives drained signals.</param>
        /// <param name="capacity">Bounded channel capacity (must be at least 1).</param>
        public ChannelWorkflowSignalDelivery(WorkflowInstanceRunner runner, int capacity = 256)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            _channel = Channel.CreateBounded<WorkflowSignalEnvelope>(
                new BoundedChannelOptions(capacity)
                {
                    FullMode = BoundedChannelFullMode.Wait,
                    SingleReader = true,
                    SingleWriter = false,
                });
            _drainTask = DrainAsync(_cts.Token);
        }

        /// <summary>Writer used by producers (webhooks, workers).</summary>
        public ChannelWriter<WorkflowSignalEnvelope> Writer => _channel.Writer;

        /// <inheritdoc cref="IWorkflowSignalDelivery.DeliverAsync"/>
        public async Task DeliverAsync(WorkflowSignalEnvelope envelope, CancellationToken cancellationToken = default)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ChannelWorkflowSignalDelivery));
            }

            try
            {
                await _channel.Writer.WriteAsync(envelope, cancellationToken).ConfigureAwait(false);
            }
            catch (ChannelClosedException)
            {
                throw new ObjectDisposedException(nameof(ChannelWorkflowSignalDelivery));
            }
        }

        /// <summary>Stops the drain loop and waits up to 30 seconds for completion.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            // Complete the writer first so the drain loop observes the remaining buffered envelopes
            // and only then sees completion. Cancel only if the graceful drain exceeds the timeout.
            _channel.Writer.TryComplete();
            try
            {
                if (!_drainTask.Wait(TimeSpan.FromSeconds(30)))
                {
                    _cts.Cancel();
                }
            }
            catch (AggregateException)
            {
                // The drain loop may stop via cancellation, completion, or a fault; observe any outcome
                // without failing shutdown.
            }

            if (_drainTask.IsCompleted)
            {
                // Release the token source only once nothing can still be reading its token.
                _cts.Dispose();
            }
        }

        private async Task DrainAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (await _channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    while (_channel.Reader.TryRead(out var envelope))
                    {
                        try
                        {
                            if (envelope.InstanceId == Guid.Empty)
                            {
                                await _runner.PublishSignalAsync(
                                        envelope.SignalName,
                                        envelope.EventKey,
                                        envelope.Payload,
                                        cancellationToken)
                                    .ConfigureAwait(false);
                            }
                            else
                            {
                                await _runner.SignalAsync(
                                        envelope.InstanceId,
                                        envelope.SignalName,
                                        envelope.Payload,
                                        cancellationToken)
                                    .ConfigureAwait(false);
                            }
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            TryInvokeSignalFailed(envelope, ex);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Shutting down.
            }
        }

        private void TryInvokeSignalFailed(WorkflowSignalEnvelope envelope, Exception exception)
        {
            try
            {
                SignalFailed?.Invoke(envelope, exception);
            }
            catch
            {
                // A throwing observer must not fault the drain loop; draining continues.
            }
        }
    }
}