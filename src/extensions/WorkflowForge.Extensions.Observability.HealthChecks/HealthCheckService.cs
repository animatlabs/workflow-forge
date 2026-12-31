using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Observability.HealthChecks.Abstractions;

namespace WorkflowForge.Extensions.Observability.HealthChecks
{
    /// <summary>
    /// Service that manages and executes health checks for the WorkflowForge system.
    /// </summary>
    public sealed class HealthCheckService : IDisposable
    {
        private readonly ConcurrentDictionary<string, IHealthCheck> _healthChecks = new();
        private readonly object _registrationLock = new();
        private readonly IWorkflowForgeLogger _logger;
        private readonly ISystemTimeProvider _timeProvider;
        private readonly Timer? _periodicCheckTimer;
        private readonly object _disposeSync = new();
        private Task? _periodicCheckTask;
        private int _periodicCheckRunning;
        private volatile bool _disposed;

        /// <summary>
        /// Gets the results of the last health check execution.
        /// </summary>
        public IReadOnlyDictionary<string, HealthCheckResult> LastResults
        {
            get => _lastResults;
            private set => _lastResults = value;
        }

        private volatile IReadOnlyDictionary<string, HealthCheckResult> _lastResults =
            new Dictionary<string, HealthCheckResult>();

        /// <summary>
        /// Gets the overall health status based on the last check results.
        /// </summary>
        public HealthStatus OverallStatus
        {
            get
            {
                var results = _lastResults;
                if (!results.Any())
                    return HealthStatus.Healthy;

                if (results.Values.Any(r => r.Status == HealthStatus.Unhealthy))
                    return HealthStatus.Unhealthy;

                if (results.Values.Any(r => r.Status == HealthStatus.Degraded))
                    return HealthStatus.Degraded;

                return HealthStatus.Healthy;
            }
        }

        /// <summary>
        /// Initializes a new instance of the HealthCheckService class.
        /// </summary>
        /// <param name="logger">The logger to use for health check operations.</param>
        /// <param name="timeProvider">The time provider to use for timestamps.</param>
        /// <param name="checkInterval">The interval for periodic health checks. Set to null to disable periodic checks.</param>
        /// <param name="registerBuiltInHealthChecks">Whether to automatically register built-in health checks.</param>
        public HealthCheckService(IWorkflowForgeLogger logger, ISystemTimeProvider? timeProvider = null, TimeSpan? checkInterval = null, bool registerBuiltInHealthChecks = true)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _timeProvider = timeProvider ?? SystemTimeProvider.Instance;

            if (checkInterval.HasValue && checkInterval.Value <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(checkInterval), checkInterval, "The check interval must be a positive TimeSpan.");

            if (registerBuiltInHealthChecks)
            {
                RegisterBuiltInHealthChecks();
            }

            if (checkInterval.HasValue)
            {
                var interval = checkInterval.Value;
                _periodicCheckTimer = new Timer(PeriodicHealthCheck, null, interval, interval);

                var startupProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.HealthStatus] = "ServiceStartup",
                    [HealthCheckPropertyNames.MonitoringIntervalMs] = interval.TotalMilliseconds.ToString("F0")
                };

                _logger.LogInformation(startupProperties, HealthCheckLogMessages.HealthCheckServiceStarted);
            }
        }

        /// <summary>
        /// Registers a health check with the service.
        /// </summary>
        /// <param name="healthCheck">The health check to register.</param>
        /// <exception cref="ArgumentNullException">Thrown when healthCheck is null.</exception>
        /// <exception cref="ObjectDisposedException">Thrown when the service has been disposed.</exception>
        public void RegisterHealthCheck(IHealthCheck healthCheck)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(HealthCheckService));
            if (healthCheck == null)
                throw new ArgumentNullException(nameof(healthCheck));

            IHealthCheck? replaced = null;
            lock (_registrationLock)
            {
                if (_healthChecks.TryGetValue(healthCheck.Name, out var existing))
                    replaced = existing;
                _healthChecks[healthCheck.Name] = healthCheck;
            }
            if (replaced is IDisposable replacedDisposable && !ReferenceEquals(replaced, healthCheck))
                replacedDisposable.Dispose();

            var registrationProperties = new Dictionary<string, string>
            {
                [HealthCheckPropertyNames.HealthCheckName] = healthCheck.Name,
                [HealthCheckPropertyNames.TotalHealthChecks] = _healthChecks.Count.ToString()
            };

            _logger.LogInformation(registrationProperties, HealthCheckLogMessages.HealthCheckRegistered);
        }

        /// <summary>
        /// Unregisters a health check from the service.
        /// </summary>
        /// <param name="name">The name of the health check to remove.</param>
        /// <returns>True if the health check was removed; otherwise, false.</returns>
        public bool UnregisterHealthCheck(string name)
        {
            if (_disposed || string.IsNullOrWhiteSpace(name))
                return false;

            IHealthCheck? removedCheck;
            bool removed;
            lock (_registrationLock)
                removed = _healthChecks.TryRemove(name, out removedCheck);
            if (removed)
            {
                if (removedCheck is IDisposable disposable)
                    disposable.Dispose();
                var unregistrationProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.HealthCheckName] = name,
                    [HealthCheckPropertyNames.TotalHealthChecks] = _healthChecks.Count.ToString()
                };

                _logger.LogInformation(unregistrationProperties, HealthCheckLogMessages.HealthCheckUnregistered);
            }
            return removed;
        }

        /// <summary>
        /// Executes all registered health checks asynchronously.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A dictionary containing the results of all health checks.</returns>
        /// <exception cref="ObjectDisposedException">Thrown when the service has been disposed.</exception>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled during a check.</exception>
        public async Task<IReadOnlyDictionary<string, HealthCheckResult>> CheckHealthAsync(CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(HealthCheckService));
            cancellationToken.ThrowIfCancellationRequested();

            var results = new Dictionary<string, HealthCheckResult>();
            var tasks = new List<Task<(string Name, HealthCheckResult Result)>>();

            foreach (var healthCheck in _healthChecks.Values)
            {
                tasks.Add(ExecuteHealthCheckAsync(healthCheck, cancellationToken));
            }

            if (tasks.Count == 0)
            {
                var noChecksProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.TotalHealthChecks] = "0"
                };

                _logger.LogWarning(noChecksProperties, HealthCheckLogMessages.NoHealthChecksRegistered);
                return results;
            }

            try
            {
                var completedTasks = await Task.WhenAll(tasks).ConfigureAwait(false);

                foreach (var (name, result) in completedTasks)
                {
                    results[name] = result;
                }

                LastResults = results;

                var overallStatus = OverallStatus;
                var healthyCounts = results.Values.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());

                var completionProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.OverallHealthStatus] = overallStatus.ToString(),
                    [HealthCheckPropertyNames.TotalHealthChecks] = results.Count.ToString(),
                    [HealthCheckPropertyNames.HealthyCount] = (healthyCounts.TryGetValue(HealthStatus.Healthy, out var healthy) ? healthy : 0).ToString(),
                    [HealthCheckPropertyNames.DegradedCount] = (healthyCounts.TryGetValue(HealthStatus.Degraded, out var degraded) ? degraded : 0).ToString(),
                    [HealthCheckPropertyNames.UnhealthyCount] = (healthyCounts.TryGetValue(HealthStatus.Unhealthy, out var unhealthy) ? unhealthy : 0).ToString()
                };

                _logger.LogInformation(completionProperties, HealthCheckLogMessages.AllHealthChecksCompleted);

                return results;
            }
            catch (Exception ex)
            {
                var errorProperties = _logger.CreateErrorProperties(ex, "HealthCheckExecution");
                _logger.LogError(errorProperties, ex, HealthCheckLogMessages.HealthChecksCompletionFailed);
                throw;
            }
        }

        /// <summary>
        /// Executes a specific health check by name.
        /// </summary>
        /// <param name="name">The name of the health check to execute.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The health check result, or null if the health check is not found.</returns>
        /// <remarks>
        /// Unlike the all-checks overload, this overload does not update <see cref="LastResults"/>
        /// or <see cref="OverallStatus"/>; it executes the named check and returns its result only.
        /// </remarks>
        public async Task<HealthCheckResult?> CheckHealthAsync(string name, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(HealthCheckService));
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Name cannot be null or empty", nameof(name));

            if (!_healthChecks.TryGetValue(name, out var healthCheck))
            {
                var notFoundProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.HealthCheckName] = name
                };

                _logger.LogWarning(notFoundProperties, HealthCheckLogMessages.HealthCheckNotFound);
                return null;
            }

            var (_, result) = await ExecuteHealthCheckAsync(healthCheck, cancellationToken).ConfigureAwait(false);
            return result;
        }

        private async Task<(string Name, HealthCheckResult Result)> ExecuteHealthCheckAsync(IHealthCheck healthCheck, CancellationToken cancellationToken)
        {
            var startTime = _timeProvider.UtcNow;

            var executionProperties = new Dictionary<string, string>
            {
                [HealthCheckPropertyNames.HealthCheckName] = healthCheck.Name,
                [HealthCheckPropertyNames.HealthStatus] = "HealthCheckExecution"
            };

            using var healthCheckScope = _logger.BeginScope("HealthCheckExecution", executionProperties);

            try
            {
                _logger.LogDebug(HealthCheckLogMessages.HealthCheckExecutionStarted);

                var result = await healthCheck.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
                var duration = _timeProvider.UtcNow - startTime;

                // Create a new result with the measured duration
                var resultWithDuration = new HealthCheckResult(
                    result.Status,
                    result.Description,
                    result.Exception,
                    result.Data,
                    duration);

                var completionProperties = new Dictionary<string, string>
                {
                    [HealthCheckPropertyNames.HealthStatus] = result.Status.ToString(),
                    [HealthCheckPropertyNames.HealthCheckDurationMs] = duration.TotalMilliseconds.ToString("F0")
                };

                _logger.LogDebug(completionProperties, HealthCheckLogMessages.HealthCheckExecutionCompleted);

                return (healthCheck.Name, resultWithDuration);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var duration = _timeProvider.UtcNow - startTime;
                var errorProperties = _logger.CreateErrorProperties(ex, "HealthCheck");
                errorProperties[HealthCheckPropertyNames.HealthCheckDurationMs] = duration.TotalMilliseconds.ToString("F0");

                _logger.LogError(errorProperties, ex, HealthCheckLogMessages.HealthCheckExecutionFailed);

                var errorResult = new HealthCheckResult(
                    HealthStatus.Unhealthy,
                    $"Health check execution failed: {ex.Message}",
                    ex,
                    duration: duration);

                return (healthCheck.Name, errorResult);
            }
        }

        private void RegisterBuiltInHealthChecks()
        {
            RegisterHealthCheck(new MemoryHealthCheck());
            RegisterHealthCheck(new GarbageCollectorHealthCheck());
            RegisterHealthCheck(new ThreadPoolHealthCheck());
        }

        private void PeriodicHealthCheck(object? state)
        {
            if (_disposed)
                return;

            // A check slower than the interval must not stack up behind itself.
            if (Interlocked.CompareExchange(ref _periodicCheckRunning, 1, 0) != 0)
                return;

            lock (_disposeSync)
            {
                if (_disposed)
                {
                    Interlocked.Exchange(ref _periodicCheckRunning, 0);
                    return;
                }

                _periodicCheckTask = Task.Run(async () =>
                {
                    try
                    {
                        await CheckHealthAsync().ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException) when (_disposed)
                    {
                        // Disposal raced the tick; the service is going away.
                    }
                    catch (Exception ex)
                    {
                        var errorProperties = _logger.CreateErrorProperties(ex, "PeriodicHealthCheck");
                        _logger.LogError(errorProperties, ex, HealthCheckLogMessages.PeriodicHealthCheckFailed);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _periodicCheckRunning, 0);
                    }
                });
            }
        }

        /// <summary>
        /// Disposes the health check service and releases all resources.
        /// </summary>
        public void Dispose()
        {
            Task? pendingCheck;
            lock (_disposeSync)
            {
                if (_disposed)
                    return;

                _disposed = true;
                _periodicCheckTimer?.Dispose();
                pendingCheck = _periodicCheckTask;
            }

            // Let an in-flight periodic check finish before disposing the checks it is executing.
            if (pendingCheck != null)
            {
                try
                {
                    pendingCheck.Wait(TimeSpan.FromSeconds(5));
                }
                catch
                {
                    // The periodic task already logs its own failures.
                }
            }

            // Dispose health checks that implement IDisposable
            foreach (var healthCheck in _healthChecks.Values.OfType<IDisposable>())
            {
                try
                {
                    healthCheck.Dispose();
                }
                catch (Exception ex)
                {
                    var disposalProperties = new Dictionary<string, string>
                    {
                        [HealthCheckPropertyNames.HealthCheckName] = healthCheck.GetType().Name
                    };
                    var errorProperties = _logger.CreateErrorProperties(ex, "HealthCheckDisposal");
                    foreach (var kvp in disposalProperties)
                        errorProperties[kvp.Key] = kvp.Value;

                    _logger.LogError(errorProperties, ex, HealthCheckLogMessages.HealthCheckDisposalError);
                }
            }

            _healthChecks.Clear();
            GC.SuppressFinalize(this);

            var serviceDisposalProperties = new Dictionary<string, string>
            {
                [HealthCheckPropertyNames.HealthStatus] = "ServiceDisposed"
            };

            _logger.LogInformation(serviceDisposalProperties, HealthCheckLogMessages.HealthCheckServiceDisposed);
        }
    }
}
