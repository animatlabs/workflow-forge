using System;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Operations;

namespace WorkflowForge.Extensions.Resilience.Polly
{
    /// <summary>
    /// A Polly-powered retry operation that can wrap any workflow operation with advanced resilience policies.
    /// Provides enterprise-grade fault tolerance and can override base resilience functionality.
    /// </summary>
    public sealed class PollyRetryOperation : WorkflowOperationBase
    {
        private readonly IWorkflowOperation _innerOperation;
        private readonly ResiliencePipeline _pipeline;
        private readonly IWorkflowForgeLogger? _logger;
        private readonly string _name;
        private volatile bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="PollyRetryOperation"/> class.
        /// </summary>
        /// <param name="innerOperation">The operation to wrap with Polly resilience.</param>
        /// <param name="pipeline">The Polly resilience pipeline to use.</param>
        /// <param name="logger">Optional logger for operation events.</param>
        /// <param name="name">Optional custom name for the operation.</param>
        internal PollyRetryOperation(
            IWorkflowOperation innerOperation,
            ResiliencePipeline pipeline,
            IWorkflowForgeLogger? logger = null,
            string? name = null)
        {
            _innerOperation = innerOperation ?? throw new ArgumentNullException(nameof(innerOperation));
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _logger = logger;
            _name = name ?? $"PollyRetry({innerOperation.Name})";
        }

        /// <inheritdoc />
        public override string Name => _name;

        /// <inheritdoc />
        protected override async Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            try
            {
                _logger?.LogDebug("Executing operation {OperationName} with Polly resilience policies", _innerOperation.Name);

                return await _pipeline.ExecuteAsync(async (ct) =>
                {
                    return await _innerOperation.ForgeAsync(inputData, foundry, ct).ConfigureAwait(false);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex)
            {
                _logger?.LogWarning(ex, "Circuit breaker is open for operation '{OperationName}'", _innerOperation.Name);
                throw new WorkflowOperationException(
                    $"Circuit breaker is open for operation '{_innerOperation.Name}'",
                    ex,
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    _innerOperation.Name,
                    _innerOperation.Id);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger?.LogError(ex, "Operation '{OperationName}' timed out", _innerOperation.Name);
                throw new WorkflowOperationException(
                    $"Operation '{_innerOperation.Name}' timed out",
                    ex,
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    _innerOperation.Name,
                    _innerOperation.Id);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (WorkflowPausedException)
            {
                // A pause is control flow, not a failure.
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Operation '{OperationName}' failed after applying Polly policies", _innerOperation.Name);
                throw;
            }
        }

        /// <inheritdoc />
        public override async Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            try
            {
                // Compensation must not be retried: restore can be non-idempotent (e.g. a refund).
                _logger?.LogDebug("Restoring operation {OperationName} without retry", _innerOperation.Name);
                await _innerOperation.RestoreAsync(outputData, foundry, cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex)
            {
                _logger?.LogWarning(ex, "Circuit breaker is open for operation '{OperationName}' during restore", _innerOperation.Name);
                throw new WorkflowOperationException(
                    $"Circuit breaker is open for operation '{_innerOperation.Name}'",
                    ex,
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    _innerOperation.Name,
                    _innerOperation.Id);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger?.LogError(ex, "Restore of operation '{OperationName}' timed out", _innerOperation.Name);
                throw new WorkflowOperationException(
                    $"Operation '{_innerOperation.Name}' timed out during restore",
                    ex,
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    _innerOperation.Name,
                    _innerOperation.Id);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (WorkflowPausedException)
            {
                // A pause is control flow, not a failure.
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to restore operation '{OperationName}' even with Polly policies", _innerOperation.Name);
                throw;
            }
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            if (disposing)
            {
                try
                {
                    _innerOperation?.Dispose();
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Error disposing inner operation {OperationName}", _innerOperation.Name ?? "Unknown");
                }
            }

            _disposed = true;
            base.Dispose(disposing);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(PollyRetryOperation));
            }
        }

        #region Factory Methods

        /// <summary>
        /// Creates a Polly retry operation with exponential backoff retry policy.
        /// </summary>
        /// <param name="innerOperation">The operation to wrap.</param>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries.</param>
        /// <param name="logger">Optional logger for operation events.</param>
        /// <param name="name">Optional custom name.</param>
        /// <returns>A new Polly retry operation.</returns>
        public static PollyRetryOperation WithRetryPolicy(
            IWorkflowOperation innerOperation,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            TimeSpan? maxDelay = null,
            IWorkflowForgeLogger? logger = null,
            string? name = null)
        {
            var delay = baseDelay ?? TimeSpan.FromSeconds(1);
            var maxDelayValue = maxDelay ?? TimeSpan.FromSeconds(30);

            var pipeline = new ResiliencePipelineBuilder()
                .AddRetry(new RetryStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                    MaxRetryAttempts = maxRetryAttempts,
                    Delay = delay,
                    MaxDelay = maxDelayValue,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    OnRetry = args =>
                    {
                        logger?.LogWarning("Retry attempt {AttemptNumber} for operation {OperationName} in {DelayMs}ms due to: {ErrorMessage}",
                            args.AttemptNumber, innerOperation.Name, args.RetryDelay.TotalMilliseconds, args.Outcome.Exception?.Message ?? "Unknown");
                        return default;
                    }
                })
                .Build();

            return new PollyRetryOperation(innerOperation, pipeline, logger, name);
        }

        /// <summary>
        /// Creates a Polly retry operation with circuit breaker policy.
        /// </summary>
        /// <param name="innerOperation">The operation to wrap.</param>
        /// <param name="failureThreshold">Number of consecutive failures before the circuit opens.</param>
        /// <param name="durationOfBreak">Duration to keep the circuit open.</param>
        /// <param name="logger">Optional logger for operation events.</param>
        /// <param name="name">Optional custom name.</param>
        /// <returns>A new Polly retry operation with circuit breaker.</returns>
        public static PollyRetryOperation WithCircuitBreakerPolicy(
            IWorkflowOperation innerOperation,
            int failureThreshold = 5,
            TimeSpan? durationOfBreak = null,
            IWorkflowForgeLogger? logger = null,
            string? name = null)
        {
            var breakDuration = durationOfBreak ?? TimeSpan.FromSeconds(30);

            var pipeline = new ResiliencePipelineBuilder()
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                    FailureRatio = 1.0,
                    MinimumThroughput = Math.Max(2, failureThreshold),
                    BreakDuration = breakDuration,
                    OnOpened = args =>
                    {
                        logger?.LogWarning("Circuit breaker opened for operation {OperationName} for {BreakDurationSeconds}s",
                            innerOperation.Name, breakDuration.TotalSeconds);
                        return default;
                    },
                    OnClosed = args =>
                    {
                        logger?.LogInformation("Circuit breaker closed for operation {OperationName}", innerOperation.Name);
                        return default;
                    }
                })
                .Build();

            return new PollyRetryOperation(innerOperation, pipeline, logger, name);
        }

        /// <summary>
        /// Creates a comprehensive Polly retry operation combining retry, circuit breaker, and timeout.
        /// Honors the per-strategy <c>IsEnabled</c> flags and the <c>Enabled</c> master switch of the
        /// supplied settings. The strategies are composed retry (outermost), circuit breaker, timeout
        /// (innermost), so each attempt gets its own timeout and an open circuit fast-fails without
        /// burning retries.
        /// </summary>
        /// <param name="innerOperation">The operation to wrap.</param>
        /// <param name="settings">Polly settings configuration.</param>
        /// <param name="logger">Optional logger for operation events.</param>
        /// <param name="name">Optional custom name.</param>
        /// <returns>A new comprehensive Polly retry operation.</returns>
        public static PollyRetryOperation WithComprehensivePolicy(
            IWorkflowOperation innerOperation,
            PollyMiddlewareOptions settings,
            IWorkflowForgeLogger? logger = null,
            string? name = null)
        {
            var pipelineBuilder = new ResiliencePipelineBuilder();

            if (settings.Enabled)
            {
                // Add retry first (outermost)
                if (settings.Retry.IsEnabled)
                {
                    pipelineBuilder.AddRetry(new RetryStrategyOptions
                    {
                        ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException || ex is BrokenCircuitException)),
                        MaxRetryAttempts = settings.Retry.MaxRetryAttempts,
                        Delay = settings.Retry.BaseDelay,
                        BackoffType = PollyPipelineBuilder.ParseBackoffType(settings.Retry.BackoffType),
                        UseJitter = settings.Retry.UseJitter,
                        OnRetry = args =>
                        {
                            if (settings.EnableDetailedLogging)
                            {
                                logger?.LogWarning("Retry attempt {AttemptNumber} for operation {OperationName} in {DelayMs}ms due to: {ErrorMessage}",
                                    args.AttemptNumber, innerOperation.Name, args.RetryDelay.TotalMilliseconds, args.Outcome.Exception?.Message ?? "Unknown");
                            }
                            return default;
                        }
                    });
                }

                // Add circuit breaker second
                if (settings.CircuitBreaker.IsEnabled)
                {
                    var throughput = Math.Max(2, settings.CircuitBreaker.MinimumThroughput);
                    pipelineBuilder.AddCircuitBreaker(new CircuitBreakerStrategyOptions
                    {
                        ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                        FailureRatio = Math.Min(1.0, settings.CircuitBreaker.FailureThreshold / (double)throughput),
                        MinimumThroughput = throughput,
                        SamplingDuration = settings.CircuitBreaker.SamplingDuration,
                        BreakDuration = settings.CircuitBreaker.BreakDuration,
                        OnOpened = args =>
                        {
                            if (settings.EnableDetailedLogging)
                            {
                                logger?.LogWarning("Circuit breaker opened for operation {OperationName} for {BreakDurationSeconds}s",
                                    innerOperation.Name, settings.CircuitBreaker.BreakDuration.TotalSeconds);
                            }
                            return default;
                        },
                        OnClosed = args =>
                        {
                            if (settings.EnableDetailedLogging)
                            {
                                logger?.LogInformation("Circuit breaker closed for operation {OperationName}", innerOperation.Name);
                            }
                            return default;
                        }
                    });
                }

                // Add timeout last (innermost, per-attempt)
                if (settings.Timeout.IsEnabled)
                {
                    pipelineBuilder.AddTimeout(settings.Timeout.DefaultTimeout);
                }
            }

            var pipeline = pipelineBuilder.Build();
            return new PollyRetryOperation(innerOperation, pipeline, logger, name);
        }

        #endregion Factory Methods
    }

    /// <summary>
    /// Extension methods for easily wrapping operations with Polly resilience.
    /// </summary>
    public static class WorkflowOperationPollyExtensions
    {
        /// <summary>
        /// Wraps an operation with Polly retry policy.
        /// </summary>
        /// <param name="operation">The operation to wrap.</param>
        /// <param name="maxRetryAttempts">Maximum retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries.</param>
        /// <param name="logger">Optional logger.</param>
        /// <returns>A Polly-wrapped operation.</returns>
        public static PollyRetryOperation WithPollyRetry(
            this IWorkflowOperation operation,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            TimeSpan? maxDelay = null,
            IWorkflowForgeLogger? logger = null)
        {
            return PollyRetryOperation.WithRetryPolicy(operation, maxRetryAttempts, baseDelay, maxDelay, logger);
        }

        /// <summary>
        /// Wraps an operation with Polly circuit breaker policy.
        /// </summary>
        /// <param name="operation">The operation to wrap.</param>
        /// <param name="failureThreshold">Failure threshold before opening.</param>
        /// <param name="durationOfBreak">Duration to keep circuit open.</param>
        /// <param name="logger">Optional logger.</param>
        /// <returns>A Polly-wrapped operation.</returns>
        public static PollyRetryOperation WithPollyCircuitBreaker(
            this IWorkflowOperation operation,
            int failureThreshold = 5,
            TimeSpan? durationOfBreak = null,
            IWorkflowForgeLogger? logger = null)
        {
            return PollyRetryOperation.WithCircuitBreakerPolicy(operation, failureThreshold, durationOfBreak, logger);
        }

        /// <summary>
        /// Wraps an operation with comprehensive Polly policies.
        /// </summary>
        /// <param name="operation">The operation to wrap.</param>
        /// <param name="settings">Polly settings configuration.</param>
        /// <param name="logger">Optional logger.</param>
        /// <returns>A comprehensively protected Polly-wrapped operation.</returns>
        public static PollyRetryOperation WithPollyComprehensive(
            this IWorkflowOperation operation,
            PollyMiddlewareOptions settings,
            IWorkflowForgeLogger? logger = null)
        {
            return PollyRetryOperation.WithComprehensivePolicy(operation, settings, logger);
        }
    }
}
