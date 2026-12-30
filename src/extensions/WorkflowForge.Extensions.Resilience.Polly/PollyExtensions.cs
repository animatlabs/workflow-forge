using System;
using System.Linq;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;

namespace WorkflowForge.Extensions.Resilience.Polly
{
    /// <summary>
    /// Extension methods for integrating Polly middleware with WorkflowForge foundries
    /// Provides fluent API for adding enterprise-grade fault tolerance to workflow foundries.
    /// </summary>
    public static class PollyExtensions
    {
        /// <summary>
        /// Adds Polly retry middleware to the foundry with exponential backoff.
        /// </summary>
        /// <param name="foundry">The foundry to configure.</param>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries, or null for no cap.</param>
        /// <returns>The foundry for method chaining.</returns>
        public static IWorkflowFoundry UsePollyRetry(
            this IWorkflowFoundry foundry,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            TimeSpan? maxDelay = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            var middleware = PollyMiddleware.WithRetryPolicy(
                foundry.Logger,
                maxRetryAttempts,
                baseDelay,
                maxDelay);

            foundry.AddMiddleware(middleware);
            return foundry;
        }

        /// <summary>
        /// Adds Polly circuit breaker middleware to the foundry.
        /// </summary>
        /// <param name="foundry">The foundry to configure.</param>
        /// <param name="failureThreshold">Number of consecutive failures before opening the circuit.</param>
        /// <param name="durationOfBreak">Duration to keep the circuit open.</param>
        /// <returns>The foundry for method chaining.</returns>
        public static IWorkflowFoundry UsePollyCircuitBreaker(
            this IWorkflowFoundry foundry,
            int failureThreshold = 5,
            TimeSpan? durationOfBreak = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            var middleware = PollyMiddleware.WithCircuitBreakerPolicy(
                foundry.Logger,
                failureThreshold,
                durationOfBreak);

            foundry.AddMiddleware(middleware);
            return foundry;
        }

        /// <summary>
        /// Adds Polly timeout middleware to the foundry.
        /// </summary>
        /// <param name="foundry">The foundry to configure.</param>
        /// <param name="timeout">The timeout duration.</param>
        /// <returns>The foundry for method chaining.</returns>
        public static IWorkflowFoundry UsePollyTimeout(
            this IWorkflowFoundry foundry,
            TimeSpan timeout)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            var middleware = PollyMiddleware.WithTimeoutPolicy(
                foundry.Logger,
                timeout);

            foundry.AddMiddleware(middleware);
            return foundry;
        }

        /// <summary>
        /// Adds comprehensive Polly middleware combining retry, circuit breaker, and timeout.
        /// </summary>
        /// <param name="foundry">The foundry to configure.</param>
        /// <param name="maxRetryAttempts">Maximum number of retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="circuitBreakerThreshold">Number of consecutive failures before the circuit opens.</param>
        /// <param name="circuitBreakerDuration">Circuit breaker open duration.</param>
        /// <param name="timeoutDuration">Per-attempt timeout duration.</param>
        /// <returns>The foundry for method chaining.</returns>
        public static IWorkflowFoundry UsePollyComprehensive(
            this IWorkflowFoundry foundry,
            int maxRetryAttempts = 3,
            TimeSpan? baseDelay = null,
            int circuitBreakerThreshold = 5,
            TimeSpan? circuitBreakerDuration = null,
            TimeSpan? timeoutDuration = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            var middleware = PollyMiddleware.WithComprehensivePolicy(
                foundry.Logger,
                maxRetryAttempts,
                baseDelay,
                circuitBreakerThreshold,
                circuitBreakerDuration,
                timeoutDuration);

            foundry.AddMiddleware(middleware);
            return foundry;
        }

        /// <summary>
        /// Adds Polly middleware based on configuration settings. Invalid settings are rejected
        /// with an <see cref="InvalidOperationException"/> before any middleware is added.
        /// </summary>
        /// <param name="foundry">The foundry to configure.</param>
        /// <param name="settings">The Polly settings to apply.</param>
        /// <returns>The foundry for method chaining.</returns>
        public static IWorkflowFoundry UsePollyFromSettings(
            this IWorkflowFoundry foundry,
            PollyMiddlewareOptions settings)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            ValidateSettings(settings);

            if (!settings.Enabled)
            {
                foundry.Logger.LogInformation(ResilienceLogMessages.ResilienceDisabled);
                return foundry;
            }

            if (settings.EnableComprehensivePolicies)
            {
                // Compose through the shared options-driven builder so comprehensive mode
                // honors the same per-strategy IsEnabled flags as every other entry point.
                var middleware = PollyMiddleware.FromOptions(settings, foundry.Logger);
                foundry.AddMiddleware(middleware);

                foundry.Logger.LogInformation(ResilienceLogMessages.ComprehensiveResiliencePoliciesApplied);
            }
            else
            {
                // Apply individual policies based on settings
                if (settings.Retry.IsEnabled)
                {
                    // Compose through the shared builder so BackoffType, UseJitter and MaxDelay
                    // are all honored exactly.
                    foundry.AddMiddleware(PollyMiddleware.FromRetrySettings(settings.Retry, foundry.Logger));
                }

                if (settings.CircuitBreaker.IsEnabled)
                {
                    // Compose through the shared builder so FailureRatio, MinimumThroughput and
                    // SamplingDuration are all honored exactly, as in comprehensive mode.
                    foundry.AddMiddleware(PollyMiddleware.FromCircuitBreakerSettings(settings.CircuitBreaker, foundry.Logger));
                }

                if (settings.Timeout.IsEnabled)
                {
                    foundry.UsePollyTimeout(settings.Timeout.DefaultTimeout);
                }

                foundry.Logger.LogInformation(ResilienceLogMessages.IndividualResiliencePoliciesApplied);
            }

            return foundry;
        }

        private static void ValidateSettings(PollyMiddlewareOptions settings)
        {
            var errors = settings.Validate();
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    "Invalid Polly middleware options: " + string.Join(" ", errors.ToArray()));
            }
        }
    }
}
