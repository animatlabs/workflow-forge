using System;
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
    /// Single source of truth for building Polly pipelines from <see cref="PollyMiddlewareOptions"/>.
    /// All options-driven entry points (middleware, DI strategy, operation) share this builder so
    /// the same options object always produces the same pipeline.
    /// </summary>
    internal static class PollyPipelineBuilder
    {
        /// <summary>
        /// Adds the enabled strategies to the builder in composition order:
        /// retry (outermost), circuit breaker, timeout (innermost, so each
        /// attempt gets its own timeout and retry delays are not counted
        /// against it).
        /// </summary>
        /// <param name="builder">The pipeline builder to add strategies to.</param>
        /// <param name="options">The options describing the pipeline.</param>
        /// <param name="logger">The logger for strategy events.</param>
        public static void AddEnabledStrategies(ResiliencePipelineBuilder builder, PollyMiddlewareOptions options, IWorkflowForgeLogger logger)
        {
            if (options.Retry.IsEnabled)
                builder.AddRetry(CreateRetryOptions(options.Retry, logger));

            if (options.CircuitBreaker.IsEnabled)
                builder.AddCircuitBreaker(CreateCircuitBreakerOptions(options.CircuitBreaker, logger));

            if (options.Timeout.IsEnabled)
                builder.AddTimeout(options.Timeout.DefaultTimeout);
        }

        /// <summary>
        /// Describes the enabled strategies in composition order, e.g. "retry,circuitBreaker,timeout".
        /// Returns an empty string when no strategy is enabled.
        /// </summary>
        public static string DescribeEnabledStrategies(PollyMiddlewareOptions options)
        {
            var names = new System.Collections.Generic.List<string>();
            if (options.Retry.IsEnabled)
                names.Add("retry");
            if (options.CircuitBreaker.IsEnabled)
                names.Add("circuitBreaker");
            if (options.Timeout.IsEnabled)
                names.Add("timeout");
            return string.Join(",", names.ToArray());
        }

        /// <summary>
        /// Creates retry strategy options. Broken circuit and timeout rejections are never retried:
        /// an open circuit must fast-fail and a timed-out attempt is not retried.
        /// </summary>
        public static RetryStrategyOptions CreateRetryOptions(PollyRetrySettings settings, IWorkflowForgeLogger logger)
        {
            var options = new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex =>
                    !(ex is OperationCanceledException or WorkflowPausedException or BrokenCircuitException)),
                MaxRetryAttempts = settings.MaxRetryAttempts,
                Delay = settings.BaseDelay,
                BackoffType = ParseBackoffType(settings.BackoffType),
                UseJitter = settings.UseJitter,
                OnRetry = args =>
                {
                    var delayMs = args.RetryDelay.TotalMilliseconds.ToString("F0");
                    logger.LogWarning("{Message} (Attempt {RetryAttempt} of {MaxRetryAttempts} in {RetryDelayMs}ms)",
                        ResilienceLogMessages.RetryAttemptStarted, args.AttemptNumber + 1, settings.MaxRetryAttempts, delayMs);
                    return default;
                }
            };

            if (settings.MaxDelay.HasValue)
                options.MaxDelay = settings.MaxDelay.Value;

            return options;
        }

        /// <summary>
        /// Creates circuit breaker strategy options from settings.
        /// <see cref="PollyCircuitBreakerSettings.FailureThreshold"/> is the number of failures expected
        /// within the <see cref="PollyCircuitBreakerSettings.MinimumThroughput"/> sampling window; the
        /// equivalent failure ratio is threshold divided by throughput, capped at 1.0 (the circuit then
        /// opens once every call in the window has failed).
        /// </summary>
        public static CircuitBreakerStrategyOptions CreateCircuitBreakerOptions(PollyCircuitBreakerSettings settings, IWorkflowForgeLogger logger)
        {
            var minimumThroughput = Math.Max(2, settings.MinimumThroughput);
            return new CircuitBreakerStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => !(ex is OperationCanceledException or WorkflowPausedException)),
                FailureRatio = Math.Min(1.0, settings.FailureThreshold / (double)minimumThroughput),
                MinimumThroughput = minimumThroughput,
                SamplingDuration = settings.SamplingDuration,
                BreakDuration = settings.BreakDuration,
                OnOpened = args =>
                {
                    logger.LogWarning("{Message} (State: Open, Threshold: {FailureThreshold})",
                        ResilienceLogMessages.CircuitBreakerOpened, settings.FailureThreshold);
                    return default;
                },
                OnClosed = args =>
                {
                    logger.LogInformation("{Message} (State: Closed)", ResilienceLogMessages.CircuitBreakerReset);
                    return default;
                }
            };
        }

        /// <summary>
        /// Parses a backoff type name into Polly's <see cref="DelayBackoffType"/>.
        /// Unknown values fall back to exponential backoff.
        /// </summary>
        public static DelayBackoffType ParseBackoffType(string? backoffType)
        {
            if (string.Equals(backoffType, "Linear", StringComparison.OrdinalIgnoreCase))
                return DelayBackoffType.Linear;
            if (string.Equals(backoffType, "Constant", StringComparison.OrdinalIgnoreCase))
                return DelayBackoffType.Constant;

            return DelayBackoffType.Exponential;
        }
    }
}
