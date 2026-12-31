using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Configurations;

namespace WorkflowForge.Extensions.Resilience.Abstractions
{
    /// <summary>
    /// Default in-process circuit-breaker policy. Counts failures within a rolling time window,
    /// opens the circuit at the configured threshold, and allows a bounded number of probe
    /// requests after the open duration before closing again.
    /// </summary>
    public sealed class CircuitBreakerPolicy : ICircuitBreakerPolicy
    {
        private readonly CircuitBreakerSettings _settings;
        private readonly ISystemTimeProvider _timeProvider;
        private readonly object _sync = new();
        private readonly Queue<DateTimeOffset> _failureTimestamps = new();

        private CircuitBreakerState _state = CircuitBreakerState.Closed;
        private DateTimeOffset _openedAt;
        private int _halfOpenInFlight;
        private bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="CircuitBreakerPolicy"/> class.
        /// </summary>
        /// <param name="settings">The circuit-breaker settings.</param>
        /// <param name="timeProvider">Optional time provider; defaults to the system clock.</param>
        /// <exception cref="ArgumentNullException">Thrown when settings is null.</exception>
        public CircuitBreakerPolicy(CircuitBreakerSettings settings, ISystemTimeProvider? timeProvider = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
        }

        /// <inheritdoc />
        public CircuitBreakerState State
        {
            get
            {
                Action? notify;
                CircuitBreakerState state;
                lock (_sync)
                {
                    notify = EnsureStateLocked();
                    state = _state;
                }

                RaiseSafely(notify);
                return state;
            }
        }

        /// <inheritdoc />
        public event EventHandler<CircuitBreakerStateChangedEventArgs>? StateChanged;

        /// <inheritdoc />
        public async Task ExecuteAsync(Func<Task> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            await ExecuteCoreAsync(
                async () =>
                {
                    await operation().ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Executes an operation that returns a result through the circuit breaker.
        /// </summary>
        /// <typeparam name="T">The result type.</typeparam>
        /// <param name="operation">The operation to execute.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The operation result.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operation is null.</exception>
        /// <exception cref="CircuitBreakerOpenException">Thrown when the circuit is open.</exception>
        /// <exception cref="ObjectDisposedException">Thrown when the policy has been disposed.</exception>
        public Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            return ExecuteCoreAsync(operation, cancellationToken);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_sync)
            {
                _disposed = true;
            }
        }

        private async Task<T> ExecuteCoreAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        {
            if (!_settings.IsEnabled)
            {
                lock (_sync)
                {
                    ThrowIfDisposed();
                }

                return await operation().ConfigureAwait(false);
            }

            bool probe;
            Action? notify;

            lock (_sync)
            {
                ThrowIfDisposed();
                notify = EnsureStateLocked();
                probe = _state == CircuitBreakerState.HalfOpen;

                if (_state == CircuitBreakerState.Open)
                {
                    throw new CircuitBreakerOpenException(
                        $"Circuit is open. Retry after {_openedAt + _settings.OpenDuration:O}.");
                }

                if (probe)
                {
                    if (_halfOpenInFlight >= _settings.HalfOpenTestRequests)
                    {
                        throw new CircuitBreakerOpenException(
                            "Circuit is half-open and the probe-request limit is in use.");
                    }

                    _halfOpenInFlight++;
                }
            }

            RaiseSafely(notify);

            try
            {
                var result = await operation().ConfigureAwait(false);
                lock (_sync)
                {
                    notify = RecordSuccessLocked(probe);
                }

                RaiseSafely(notify);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                lock (_sync)
                {
                    if (probe)
                    {
                        _halfOpenInFlight = Math.Max(0, _halfOpenInFlight - 1);
                    }
                }

                throw;
            }
            catch (WorkflowPausedException)
            {
                lock (_sync)
                {
                    if (probe)
                        _halfOpenInFlight = Math.Max(0, _halfOpenInFlight - 1);
                }

                throw;
            }
            catch (Exception)
            {
                lock (_sync)
                {
                    notify = RecordFailureLocked(probe);
                }

                RaiseSafely(notify);
                throw;
            }
        }

        private Action? EnsureStateLocked()
        {
            if (_state != CircuitBreakerState.Open)
            {
                return null;
            }

            if (_timeProvider.UtcNow - _openedAt < _settings.OpenDuration)
            {
                return null;
            }

            _halfOpenInFlight = 0;
            return TransitionLocked(CircuitBreakerState.HalfOpen, "Open duration elapsed; probing recovery.");
        }

        private Action? RecordSuccessLocked(bool probe)
        {
            if (probe)
            {
                _halfOpenInFlight = Math.Max(0, _halfOpenInFlight - 1);
                if (_state != CircuitBreakerState.HalfOpen)
                {
                    return null;
                }

                _failureTimestamps.Clear();
                return TransitionLocked(CircuitBreakerState.Closed, "Probe request succeeded.");
            }

            if (_state == CircuitBreakerState.Closed)
            {
                _failureTimestamps.Clear();
            }

            return null;
        }

        private Action? RecordFailureLocked(bool probe)
        {
            if (probe)
            {
                _halfOpenInFlight = Math.Max(0, _halfOpenInFlight - 1);
                if (_state != CircuitBreakerState.HalfOpen)
                {
                    return null;
                }

                _openedAt = _timeProvider.UtcNow;
                return TransitionLocked(CircuitBreakerState.Open, "Probe request failed; circuit reopened.");
            }

            if (_state != CircuitBreakerState.Closed)
            {
                return null;
            }

            var now = _timeProvider.UtcNow;
            _failureTimestamps.Enqueue(now);
            while (_failureTimestamps.Count > 0 && now - _failureTimestamps.Peek() > _settings.TimeWindow)
            {
                _failureTimestamps.Dequeue();
            }

            if (_failureTimestamps.Count < _settings.FailureThreshold)
            {
                return null;
            }

            _openedAt = now;
            return TransitionLocked(
                CircuitBreakerState.Open,
                $"Failure threshold {_settings.FailureThreshold} reached within {_settings.TimeWindow}.");
        }

        private Action? TransitionLocked(CircuitBreakerState newState, string reason)
        {
            var previous = _state;
            _state = newState;
            var handler = StateChanged;
            if (handler == null)
            {
                return null;
            }

            var args = new CircuitBreakerStateChangedEventArgs(previous, newState, reason, _timeProvider);
            return () => handler(this, args);
        }

        private static void RaiseSafely(Action? notification)
        {
            if (notification == null)
            {
                return;
            }

            try
            {
                notification();
            }
            catch
            {
                // Event subscribers must never break the circuit-breaker path.
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CircuitBreakerPolicy));
            }
        }
    }
}
