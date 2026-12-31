using System;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Abstractions;

namespace WorkflowForge.Extensions.Resilience.Polly
{
    /// <summary>
    /// Enterprise-grade resilience strategy that uses Polly for advanced fault tolerance.
    /// Supports retry policies, circuit breakers and timeouts.
    /// </summary>
    public sealed class PollyResilienceStrategy : IWorkflowResilienceStrategy
    {
        private readonly ResiliencePipeline _pipeline;
        private readonly IWorkflowForgeLogger? _logger;
        private readonly string _name;

        /// <summary>
        /// Initializes a new instance of the <see cref="PollyResilienceStrategy"/> class.
        /// </summary>
        /// <param name="pipeline">The Polly resilience pipeline to use.</param>
        /// <param name="name">The name of the strategy.</param>
        /// <param name="logger">Optional logger for strategy events.</param>
        internal PollyResilienceStrategy(ResiliencePipeline pipeline, string name, IWorkflowForgeLogger? logger = null)
        {
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _name = name ?? throw new ArgumentNullException(nameof(name));
            _logger = logger;
        }

        /// <inheritdoc />
        public string Name => _name;

        /// <inheritdoc />
        public async Task ExecuteAsync(Func<Task> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            try
            {
                await _pipeline.ExecuteAsync(async (ct) =>
                {
                    await operation().ConfigureAwait(false);
                    return 0; // Dummy return value for non-generic pipeline
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex)
            {
                _logger?.LogWarning(ex, "Circuit breaker is open, operation blocked");
                throw new CircuitBreakerOpenException("Circuit breaker is open", ex);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger?.LogError(ex, "Operation timed out");
                throw;
            }
            catch (WorkflowPausedException)
            {
                // A pause is control flow, not a failure.
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Operation failed after resilience policies were applied");
                throw;
            }
        }

        /// <summary>Executes an operation with the cancellation token supplied by each Polly attempt.</summary>
        public Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            return ExecuteTokenAwareAsync(operation, cancellationToken);
        }

        private async Task ExecuteTokenAwareAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
        {
            try
            {
                await _pipeline.ExecuteAsync(async ct => { await operation(ct).ConfigureAwait(false); return 0; }, cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex) { throw new CircuitBreakerOpenException("Circuit breaker is open", ex); }
            catch (TimeoutRejectedException) { throw; }
            catch (WorkflowPausedException) { throw; }
        }

        /// <inheritdoc />
        public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            try
            {
                return await _pipeline.ExecuteAsync(async (ct) =>
                {
                    return await operation().ConfigureAwait(false);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex)
            {
                _logger?.LogWarning(ex, "Circuit breaker is open, operation blocked");
                throw new CircuitBreakerOpenException("Circuit breaker is open", ex);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger?.LogError(ex, "Operation timed out");
                throw;
            }
            catch (WorkflowPausedException)
            {
                // A pause is control flow, not a failure.
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Operation failed after resilience policies were applied");
                throw;
            }
        }

        /// <summary>Executes a result-producing operation with Polly's per-attempt cancellation token.</summary>
        public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            try
            {
                return await _pipeline.ExecuteAsync(ct => operation(ct), cancellationToken).ConfigureAwait(false);
            }
            catch (BrokenCircuitException ex)
            {
                _logger?.LogWarning(ex, "Circuit breaker is open, operation blocked");
                throw new CircuitBreakerOpenException("Circuit breaker is open", ex);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger?.LogError(ex, "Operation timed out");
                throw;
            }
            catch (WorkflowPausedException) { throw; }
        }

        /// <inheritdoc />
        public Task<bool> ShouldRetryAsync(int attemptNumber, Exception? exception, CancellationToken cancellationToken = default)
        {
            // Polly handles retry logic internally, this method is for compatibility
            // In practice, Polly policies determine retry behavior
            return Task.FromResult(false);
        }

        /// <inheritdoc />
        public TimeSpan GetRetryDelay(int attemptNumber, Exception? exception)
        {
            // Polly handles delay calculation internally, this method is for compatibility
            // In practice, Polly policies determine delay behavior
            return TimeSpan.Zero;
        }

        /// <summary>
        /// Creates a resilience strategy with retry policy using exponential backoff.
        /// </summary>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries.</param>
        /// <param name="logger">Optional logger for strategy events.</param>
        /// <returns>A new Polly resilience strategy.</returns>
        public static PollyResilienceStrategy CreateRetryPolicy(
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            TimeSpan? maxDelay = null,
            IWorkflowForgeLogger? logger = null)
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
                        logger?.LogWarning("Retry attempt {AttemptNumber} in {DelayMs}ms due to: {ErrorMessage}",
                            args.AttemptNumber, args.RetryDelay.TotalMilliseconds, args.Outcome.Exception?.Message ?? "Unknown");
                        return default;
                    }
                })
                .Build();

            return new PollyResilienceStrategy(pipeline, $"PollyRetry(attempts:{maxRetryAttempts})", logger);
        }

        /// <summary>
        /// Creates a resilience strategy with circuit breaker policy.
        /// </summary>
        /// <param name="failureThreshold">Number of failures expected within the minimum-throughput sampling window.</param>
        /// <param name="durationOfBreak">Duration to keep the circuit open.</param>
        /// <param name="minimumThroughput">Minimum number of actions in the time window.</param>
        /// <param name="logger">Optional logger for strategy events.</param>
        /// <returns>A new Polly resilience strategy.</returns>
        public static PollyResilienceStrategy CreateCircuitBreakerPolicy(
            int failureThreshold = 5,
            TimeSpan? durationOfBreak = null,
            int minimumThroughput = 5,
            IWorkflowForgeLogger? logger = null)
        {
            var breakDuration = durationOfBreak ?? TimeSpan.FromSeconds(30);
            var throughput = Math.Max(2, minimumThroughput);

            var pipeline = new ResiliencePipelineBuilder()
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                    FailureRatio = Math.Min(1.0, failureThreshold / (double)throughput),
                    MinimumThroughput = throughput,
                    BreakDuration = breakDuration,
                    OnOpened = args =>
                    {
                        logger?.LogWarning("Circuit breaker opened for {BreakDurationSeconds}s", breakDuration.TotalSeconds);
                        return default;
                    },
                    OnClosed = args =>
                    {
                        logger?.LogInformation("Circuit breaker closed");
                        return default;
                    },
                    OnHalfOpened = args =>
                    {
                        logger?.LogInformation("Circuit breaker half-opened, testing...");
                        return default;
                    }
                })
                .Build();

            return new PollyResilienceStrategy(pipeline, $"PollyCircuitBreaker(threshold:{failureThreshold})", logger);
        }

        /// <summary>
        /// Creates a comprehensive resilience strategy combining retry, circuit breaker, and timeout.
        /// The strategies are composed retry (outermost), circuit breaker, timeout (innermost), so
        /// each attempt gets its own timeout and an open circuit fast-fails without burning retries.
        /// </summary>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="circuitBreakerThreshold">Number of consecutive failures before the circuit opens.</param>
        /// <param name="circuitBreakerDuration">Circuit breaker open duration.</param>
        /// <param name="timeoutDuration">Per-attempt timeout duration.</param>
        /// <param name="logger">Optional logger for strategy events.</param>
        /// <returns>A new comprehensive Polly resilience strategy.</returns>
        public static PollyResilienceStrategy CreateComprehensivePolicy(
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            int circuitBreakerThreshold = 5,
            TimeSpan? circuitBreakerDuration = null,
            TimeSpan? timeoutDuration = null,
            IWorkflowForgeLogger? logger = null)
        {
            var delay = baseDelay ?? TimeSpan.FromSeconds(1);
            var breakDuration = circuitBreakerDuration ?? TimeSpan.FromSeconds(30);
            var timeout = timeoutDuration ?? TimeSpan.FromSeconds(10);

            var pipeline = new ResiliencePipelineBuilder()
                .AddRetry(new RetryStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException || ex is BrokenCircuitException)),
                    MaxRetryAttempts = maxRetryAttempts,
                    Delay = delay,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    OnRetry = args =>
                    {
                        logger?.LogWarning("Retry attempt {AttemptNumber} in {DelayMs}ms due to: {ErrorMessage}",
                            args.AttemptNumber, args.RetryDelay.TotalMilliseconds, args.Outcome.Exception?.Message ?? "Unknown");
                        return default;
                    }
                })
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                    FailureRatio = 1.0,
                    MinimumThroughput = Math.Max(2, circuitBreakerThreshold),
                    BreakDuration = breakDuration,
                    OnOpened = args =>
                    {
                        logger?.LogWarning("Circuit breaker opened for {BreakDurationSeconds}s", breakDuration.TotalSeconds);
                        return default;
                    },
                    OnClosed = args =>
                    {
                        logger?.LogInformation("Circuit breaker closed");
                        return default;
                    }
                })
                .AddTimeout(timeout)
                .Build();

            return new PollyResilienceStrategy(pipeline, "PollyComprehensive", logger);
        }

        /// <summary>
        /// Creates a resilience strategy with timeout policy.
        /// </summary>
        /// <param name="timeout">The timeout duration.</param>
        /// <param name="logger">Optional logger for strategy events.</param>
        /// <returns>A new Polly resilience strategy.</returns>
        public static PollyResilienceStrategy CreateTimeoutPolicy(
            TimeSpan timeout,
            IWorkflowForgeLogger? logger = null)
        {
            var pipeline = new ResiliencePipelineBuilder()
                .AddTimeout(timeout)
                .Build();

            return new PollyResilienceStrategy(pipeline, $"PollyTimeout({timeout.TotalSeconds}s)", logger);
        }
    }
}
