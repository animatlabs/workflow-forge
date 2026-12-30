using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Polly;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;

namespace WorkflowForge.Extensions.Resilience.Polly
{
    /// <summary>
    /// Extension methods for configuring Polly resilience services in dependency injection.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Adds Polly resilience services to the service collection. Invalid options are rejected
        /// with an <see cref="InvalidOperationException"/> at registration time.
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <param name="configureOptions">Optional configuration action.</param>
        /// <returns>The service collection for method chaining.</returns>
        public static IServiceCollection AddWorkflowForgePolly(
            this IServiceCollection services,
            Action<PollyMiddlewareOptions>? configureOptions = null)
        {
            if (services == null)
                throw new ArgumentNullException(nameof(services));

            // Register settings
            var settings = new PollyMiddlewareOptions();
            configureOptions?.Invoke(settings);
            ValidateOptions(settings);
            services.TryAddSingleton(settings);

            RegisterCoreServices(services);
            return services;
        }

        /// <summary>
        /// Adds Polly resilience services using configuration. Invalid options are rejected
        /// with an <see cref="InvalidOperationException"/> at registration time.
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <param name="configuration">The configuration section.</param>
        /// <param name="sectionName">The configuration section name.</param>
        /// <returns>The service collection for method chaining.</returns>
        public static IServiceCollection AddWorkflowForgePolly(
            this IServiceCollection services,
            IConfiguration configuration,
            string? sectionName = null)
        {
            if (services == null)
                throw new ArgumentNullException(nameof(services));
            if (configuration == null)
                throw new ArgumentNullException(nameof(configuration));

            var effectiveSectionName = sectionName ?? PollyMiddlewareOptions.DefaultSectionName;

            // Bind configuration
            var settings = new PollyMiddlewareOptions(effectiveSectionName);
            configuration.GetSection(effectiveSectionName).Bind(settings);
            ValidateOptions(settings);
            services.TryAddSingleton(settings);

            RegisterCoreServices(services);
            return services;
        }

        private static void RegisterCoreServices(IServiceCollection services)
        {
            // Register core Polly services. Both are singletons: Polly circuit breakers only
            // accumulate state on a shared pipeline instance, so per-resolution transients would
            // silently disable circuit breaking.
            services.TryAddSingleton<IPollyResilienceFactory, PollyResilienceFactory>();
            services.TryAddSingleton<IWorkflowResilienceStrategy>(provider =>
                provider.GetRequiredService<IPollyResilienceFactory>().CreateDefaultStrategy());

            // Register middleware, built from the DI-resolved options instance.
            services.TryAddSingleton<PollyMiddleware>(provider =>
                CreateMiddlewareFromSettings(provider));
        }

        private static void ValidateOptions(PollyMiddlewareOptions settings)
        {
            var errors = settings.Validate();
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    "Invalid Polly middleware options: " + string.Join(" ", errors.ToArray()));
            }
        }

        private static PollyMiddleware CreateMiddlewareFromSettings(IServiceProvider provider)
        {
            var logger = provider.GetRequiredService<IWorkflowForgeLogger>();
            var settings = provider.GetRequiredService<PollyMiddlewareOptions>();
            return PollyMiddleware.FromOptions(settings, logger);
        }
    }

    /// <summary>
    /// Factory interface for creating Polly resilience strategies.
    /// </summary>
    internal interface IPollyResilienceFactory
    {
        /// <summary>
        /// Creates a default resilience strategy based on configuration.
        /// </summary>
        /// <returns>A configured resilience strategy.</returns>
        IWorkflowResilienceStrategy CreateDefaultStrategy();

        /// <summary>
        /// Creates a retry strategy with the specified parameters.
        /// </summary>
        /// <param name="maxAttempts">Maximum retry attempts.</param>
        /// <param name="baseDelay">Base delay for exponential backoff.</param>
        /// <param name="maxDelay">Maximum delay between retries.</param>
        /// <returns>A retry resilience strategy.</returns>
        IWorkflowResilienceStrategy CreateRetryStrategy(int maxAttempts, TimeSpan baseDelay, TimeSpan maxDelay);

        /// <summary>
        /// Creates a circuit breaker strategy with the specified parameters.
        /// </summary>
        /// <param name="failureThreshold">Failure threshold before opening.</param>
        /// <param name="durationOfBreak">Duration to keep circuit open.</param>
        /// <param name="minimumThroughput">Minimum throughput required.</param>
        /// <returns>A circuit breaker resilience strategy.</returns>
        IWorkflowResilienceStrategy CreateCircuitBreakerStrategy(int failureThreshold, TimeSpan durationOfBreak, int minimumThroughput);

        /// <summary>
        /// Creates a comprehensive strategy combining multiple policies.
        /// </summary>
        /// <param name="retrySettings">Retry configuration.</param>
        /// <param name="circuitBreakerSettings">Circuit breaker configuration.</param>
        /// <param name="timeoutSettings">Timeout configuration.</param>
        /// <returns>A comprehensive resilience strategy.</returns>
        IWorkflowResilienceStrategy CreateComprehensiveStrategy(
            PollyRetrySettings retrySettings,
            PollyCircuitBreakerSettings circuitBreakerSettings,
            PollyTimeoutSettings timeoutSettings);
    }

    /// <summary>
    /// Default implementation of the Polly resilience factory.
    /// </summary>
    internal sealed class PollyResilienceFactory : IPollyResilienceFactory
    {
        private readonly PollyMiddlewareOptions _settings;
        private readonly IWorkflowForgeLogger _logger;

        public PollyResilienceFactory(PollyMiddlewareOptions settings, IWorkflowForgeLogger logger)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public IWorkflowResilienceStrategy CreateDefaultStrategy()
        {
            if (!_settings.Enabled)
            {
                return new NoOpResilienceStrategy();
            }

            // Compose through the shared options-driven builder so the strategy honors the same
            // per-strategy IsEnabled flags as every other entry point.
            var builder = new ResiliencePipelineBuilder();
            PollyPipelineBuilder.AddEnabledStrategies(builder, _settings, _logger);
            var pipeline = builder.Build();

            if (!_settings.Retry.IsEnabled && !_settings.CircuitBreaker.IsEnabled && !_settings.Timeout.IsEnabled)
            {
                return new NoOpResilienceStrategy();
            }

            var name = _settings.EnableComprehensivePolicies
                ? "PollyComprehensive"
                : "Polly(" + PollyPipelineBuilder.DescribeEnabledStrategies(_settings) + ")";

            return new PollyResilienceStrategy(pipeline, name, _logger);
        }

        public IWorkflowResilienceStrategy CreateRetryStrategy(int maxAttempts, TimeSpan baseDelay, TimeSpan maxDelay)
        {
            return PollyResilienceStrategy.CreateRetryPolicy(maxAttempts, baseDelay, maxDelay, _logger);
        }

        public IWorkflowResilienceStrategy CreateCircuitBreakerStrategy(int failureThreshold, TimeSpan durationOfBreak, int minimumThroughput)
        {
            return PollyResilienceStrategy.CreateCircuitBreakerPolicy(failureThreshold, durationOfBreak, minimumThroughput, _logger);
        }

        public IWorkflowResilienceStrategy CreateComprehensiveStrategy(
            PollyRetrySettings retrySettings,
            PollyCircuitBreakerSettings circuitBreakerSettings,
            PollyTimeoutSettings timeoutSettings)
        {
            return PollyResilienceStrategy.CreateComprehensivePolicy(
                retrySettings.MaxRetryAttempts,
                retrySettings.BaseDelay,
                circuitBreakerSettings.FailureThreshold,
                circuitBreakerSettings.BreakDuration,
                timeoutSettings.DefaultTimeout,
                _logger);
        }
    }

    /// <summary>
    /// No-op resilience strategy for when Polly is disabled.
    /// </summary>
    internal sealed class NoOpResilienceStrategy : IWorkflowResilienceStrategy
    {
        public string Name => "NoOp";

        public Task ExecuteAsync(Func<Task> operation, CancellationToken cancellationToken = default)
        {
            return operation();
        }

        public Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
        {
            return operation();
        }

        public Task<bool> ShouldRetryAsync(int attemptNumber, Exception? exception, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public TimeSpan GetRetryDelay(int attemptNumber, Exception? exception)
        {
            return TimeSpan.Zero;
        }
    }
}
