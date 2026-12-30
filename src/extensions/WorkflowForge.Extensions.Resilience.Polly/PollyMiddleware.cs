using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Polly.Options;

namespace WorkflowForge.Extensions.Resilience.Polly
{
    /// <summary>
    /// Middleware that applies Polly resilience policies to workflow operations.
    /// Provides enterprise-grade fault tolerance with circuit breakers, retries, and timeouts.
    /// </summary>
    public sealed class PollyMiddleware : IWorkflowOperationMiddleware
    {
        private readonly ResiliencePipeline _pipeline;
        private readonly IWorkflowForgeLogger _logger;
        private readonly string _name;
        private readonly bool _detailedLogging;
        private readonly IDictionary<string, string>? _scopeTags;

        /// <summary>
        /// Initializes a new instance of the <see cref="PollyMiddleware"/> class.
        /// </summary>
        /// <param name="pipeline">The Polly resilience pipeline to apply.</param>
        /// <param name="logger">The logger for middleware events.</param>
        /// <param name="name">Optional name for the middleware.</param>
        internal PollyMiddleware(ResiliencePipeline pipeline, IWorkflowForgeLogger logger, string? name = null)
            : this(pipeline, logger, name, detailedLogging: true, scopeTags: null)
        {
        }

        private PollyMiddleware(
            ResiliencePipeline pipeline,
            IWorkflowForgeLogger logger,
            string? name,
            bool detailedLogging,
            IDictionary<string, string>? scopeTags)
        {
            _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _name = name ?? "PollyMiddleware";
            _detailedLogging = detailedLogging;
            _scopeTags = scopeTags != null && scopeTags.Count > 0 ? scopeTags : null;
        }

        /// <summary>
        /// Gets the name of the middleware.
        /// </summary>
        public string Name => _name;

        /// <inheritdoc />
        public async Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            using var policyScope = _logger.BeginScope(_name, _scopeTags);

            try
            {
                if (_detailedLogging)
                {
                    _logger.LogDebug(ResilienceLogMessages.PolicyPipelineExecutionStarted);
                }

                var result = await _pipeline.ExecuteAsync(async (ct) =>
                {
                    return await next(ct).ConfigureAwait(false);
                }, cancellationToken).ConfigureAwait(false);

                if (_detailedLogging)
                {
                    _logger.LogDebug(ResilienceLogMessages.PolicyPipelineExecutionCompleted);
                }

                return result;
            }
            catch (BrokenCircuitException ex)
            {
                _logger.LogWarning(ex, "{Message} (CircuitState: Open, Reason: BrokenCircuitException)", ResilienceLogMessages.CircuitBreakerRejected);
                throw new BrokenCircuitException(
                    $"Circuit breaker is open for operation '{operation.Name}'", ex);
            }
            catch (TimeoutRejectedException ex)
            {
                _logger.LogError(ex, "{Message} (TimedOut: true, Reason: TimeoutRejectedException)", ResilienceLogMessages.OperationTimedOut);
                throw;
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
                var errorProperties = _logger.CreateErrorProperties(ex, "ResiliencePolicy");
                _logger.LogError(errorProperties, ex, ResilienceLogMessages.PolicyPipelineExecutionFailed);
                throw;
            }
        }

        /// <summary>
        /// Creates middleware whose pipeline is composed from the supplied options.
        /// Only the strategies whose settings are enabled are added, in the order
        /// retry, circuit breaker, timeout (the timeout is innermost so each
        /// attempt gets its own timeout). Comprehensive mode composes the same
        /// pipeline; it only changes the middleware name.
        /// </summary>
        /// <param name="options">The options describing the pipeline.</param>
        /// <param name="logger">The logger to use.</param>
        /// <returns>A new Polly middleware instance.</returns>
        /// <exception cref="ArgumentNullException">Thrown when options or logger is null.</exception>
        public static PollyMiddleware FromOptions(PollyMiddlewareOptions options, IWorkflowForgeLogger logger)
        {
            if (options == null)
                throw new ArgumentNullException(nameof(options));
            if (logger == null)
                throw new ArgumentNullException(nameof(logger));

            if (!options.Enabled)
            {
                return new PollyMiddleware(
                    ResiliencePipeline.Empty,
                    logger,
                    "PollyDisabled",
                    options.EnableDetailedLogging,
                    options.DefaultTags);
            }

            var builder = new ResiliencePipelineBuilder();
            PollyPipelineBuilder.AddEnabledStrategies(builder, options, logger);

            var name = options.EnableComprehensivePolicies
                ? "PollyComprehensive"
                : DescribePipelineName(options);

            return new PollyMiddleware(
                builder.Build(),
                logger,
                name,
                options.EnableDetailedLogging,
                options.DefaultTags);
        }

        private static string DescribePipelineName(PollyMiddlewareOptions options)
        {
            var strategies = PollyPipelineBuilder.DescribeEnabledStrategies(options);
            return strategies.Length == 0 ? "PollyNoStrategies" : "Polly(" + strategies + ")";
        }

        /// <summary>
        /// Creates a retry-only middleware from retry settings, honoring the configured backoff
        /// type, jitter and max delay. Used by the settings-driven entry points so the composed
        /// pipeline matches the options exactly.
        /// </summary>
        internal static PollyMiddleware FromRetrySettings(PollyRetrySettings settings, IWorkflowForgeLogger logger)
        {
            var builder = new ResiliencePipelineBuilder();
            builder.AddRetry(PollyPipelineBuilder.CreateRetryOptions(settings, logger));
            return new PollyMiddleware(builder.Build(), logger, $"PollyRetry(attempts:{settings.MaxRetryAttempts})");
        }

        /// <summary>
        /// Creates a circuit-breaker-only middleware from settings, honoring the failure ratio,
        /// minimum throughput, sampling duration and break duration. Used by the settings-driven
        /// entry points so the composed pipeline matches the options exactly.
        /// </summary>
        internal static PollyMiddleware FromCircuitBreakerSettings(PollyCircuitBreakerSettings settings, IWorkflowForgeLogger logger)
        {
            var builder = new ResiliencePipelineBuilder();
            builder.AddCircuitBreaker(PollyPipelineBuilder.CreateCircuitBreakerOptions(settings, logger));
            return new PollyMiddleware(builder.Build(), logger, $"PollyCircuitBreaker(threshold:{settings.FailureThreshold})");
        }

        /// <summary>
        /// Creates middleware with a retry policy using exponential backoff.
        /// </summary>
        /// <param name="logger">The logger to use.</param>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries.</param>
        /// <param name="name">Optional name for the middleware.</param>
        /// <returns>A new Polly middleware instance.</returns>
        public static PollyMiddleware WithRetryPolicy(
            IWorkflowForgeLogger logger,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            TimeSpan? maxDelay = null,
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
                        var delayMs = args.RetryDelay.TotalMilliseconds.ToString("F0");
                        var reason = args.Outcome.Exception?.GetType().Name ?? "Unknown";

                        if (args.Outcome.Exception is Exception ex)
                        {
                            logger.LogWarning(ex, "{Message} (Attempt {RetryAttempt} of {MaxRetryAttempts} in {RetryDelayMs}ms) due to: {RetryReason}",
                                ResilienceLogMessages.RetryAttemptStarted, args.AttemptNumber, maxRetryAttempts, delayMs, reason);
                        }
                        else
                        {
                            logger.LogWarning("{Message} (Attempt {RetryAttempt} of {MaxRetryAttempts} in {RetryDelayMs}ms)",
                                ResilienceLogMessages.RetryAttemptStarted, args.AttemptNumber, maxRetryAttempts, delayMs);
                        }
                        return default;
                    }
                })
                .Build();

            return new PollyMiddleware(pipeline, logger, name ?? $"PollyRetry(attempts:{maxRetryAttempts})");
        }

        /// <summary>
        /// Creates middleware with a circuit breaker policy.
        /// </summary>
        /// <param name="logger">The logger to use.</param>
        /// <param name="failureThreshold">Number of consecutive failures before the circuit opens.</param>
        /// <param name="durationOfBreak">Duration to keep the circuit open.</param>
        /// <param name="name">Optional name for the middleware.</param>
        /// <returns>A new Polly middleware instance.</returns>
        public static PollyMiddleware WithCircuitBreakerPolicy(
            IWorkflowForgeLogger logger,
            int failureThreshold = 5,
            TimeSpan? durationOfBreak = null,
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
                        var delayMs = breakDuration.TotalMilliseconds.ToString("F0");
                        logger.LogWarning("{Message} (State: Open, Threshold: {FailureThreshold}, DurationMs: {BreakDurationMs})",
                            ResilienceLogMessages.CircuitBreakerOpened, failureThreshold, delayMs);
                        return default;
                    },
                    OnClosed = args =>
                    {
                        logger.LogInformation("{Message} (State: Closed)", ResilienceLogMessages.CircuitBreakerReset);
                        return default;
                    },
                    OnHalfOpened = args =>
                    {
                        logger.LogInformation("{Message} (State: HalfOpen)", ResilienceLogMessages.CircuitBreakerHalfOpen);
                        return default;
                    }
                })
                .Build();

            return new PollyMiddleware(pipeline, logger, name ?? $"PollyCircuitBreaker(threshold:{failureThreshold})");
        }

        /// <summary>
        /// Creates middleware with a timeout policy.
        /// </summary>
        /// <param name="logger">The logger to use.</param>
        /// <param name="timeout">The timeout duration.</param>
        /// <param name="name">Optional name for the middleware.</param>
        /// <returns>A new Polly middleware instance.</returns>
        public static PollyMiddleware WithTimeoutPolicy(
            IWorkflowForgeLogger logger,
            TimeSpan timeout,
            string? name = null)
        {
            var delayMs = timeout.TotalMilliseconds.ToString("F0");
            logger.LogDebug("{Message} (PolicyType: Timeout, TimeoutMs: {TimeoutMs})", ResilienceLogMessages.TimeoutPolicyApplied, delayMs);

            var pipeline = new ResiliencePipelineBuilder()
                .AddTimeout(timeout)
                .Build();

            return new PollyMiddleware(pipeline, logger, name ?? $"PollyTimeout({timeout.TotalSeconds}s)");
        }

        /// <summary>
        /// Creates comprehensive middleware combining retry, circuit breaker, and timeout policies.
        /// The strategies are composed retry (outermost), circuit breaker, timeout (innermost), so
        /// each attempt gets its own timeout and an open circuit fast-fails without burning retries.
        /// </summary>
        /// <param name="logger">The logger to use.</param>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="circuitBreakerThreshold">Number of consecutive failures before the circuit opens.</param>
        /// <param name="circuitBreakerDuration">Circuit breaker open duration.</param>
        /// <param name="timeoutDuration">Per-attempt timeout duration.</param>
        /// <param name="name">Optional name for the middleware.</param>
        /// <returns>A new comprehensive Polly middleware instance.</returns>
        public static PollyMiddleware WithComprehensivePolicy(
            IWorkflowForgeLogger logger,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            int circuitBreakerThreshold = 5,
            TimeSpan? circuitBreakerDuration = null,
            TimeSpan? timeoutDuration = null,
            string? name = null)
        {
            var delay = baseDelay ?? TimeSpan.FromSeconds(1);
            var breakDuration = circuitBreakerDuration ?? TimeSpan.FromSeconds(30);
            var timeout = timeoutDuration ?? TimeSpan.FromSeconds(10);

            var delayStr = timeout.TotalMilliseconds.ToString("F0");
            logger.LogDebug("{Message} (PolicyType: Comprehensive, MaxRetries: {MaxRetryAttempts}, Threshold: {FailureThreshold}, TimeoutMs: {TimeoutMs})",
                ResilienceLogMessages.ResiliencePolicyApplied, maxRetryAttempts, circuitBreakerThreshold, delayStr);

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
                        var retryDelayMs = args.RetryDelay.TotalMilliseconds.ToString("F0");
                        var reason = args.Outcome.Exception?.GetType().Name ?? "Unknown";

                        if (args.Outcome.Exception is Exception ex)
                        {
                            logger.LogWarning(ex, "{Message} (Attempt {RetryAttempt} of {MaxRetryAttempts} in {RetryDelayMs}ms) due to: {RetryReason}",
                                ResilienceLogMessages.RetryAttemptStarted, args.AttemptNumber, maxRetryAttempts, retryDelayMs, reason);
                        }
                        else
                        {
                            logger.LogWarning("{Message} (Attempt {RetryAttempt} of {MaxRetryAttempts} in {RetryDelayMs}ms)",
                                ResilienceLogMessages.RetryAttemptStarted, args.AttemptNumber, maxRetryAttempts, retryDelayMs);
                        }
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
                        var bDuration = breakDuration.TotalMilliseconds.ToString("F0");
                        logger.LogWarning("{Message} (State: Open, DurationMs: {BreakDurationMs})",
                            ResilienceLogMessages.CircuitBreakerOpened, bDuration);
                        return default;
                    },
                    OnClosed = args =>
                    {
                        logger.LogInformation("{Message} (State: Closed)", ResilienceLogMessages.CircuitBreakerReset);
                        return default;
                    }
                })
                .AddTimeout(timeout)
                .Build();

            return new PollyMiddleware(pipeline, logger, name ?? "PollyComprehensive");
        }
    }
}
