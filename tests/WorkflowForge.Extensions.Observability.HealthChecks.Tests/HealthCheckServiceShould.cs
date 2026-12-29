using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Observability.HealthChecks;
using WorkflowForge.Extensions.Observability.HealthChecks.Abstractions;
using WorkflowForge.Loggers;

namespace WorkflowForge.Extensions.Observability.HealthChecks.Tests;

public class HealthCheckServiceShould
{
    [Fact]
    public async Task ReturnUnhealthyStatus_GivenUnhealthyCheckResult()
    {
        // Arrange
        using var service = new HealthCheckService(new ConsoleLogger(), registerBuiltInHealthChecks: false);
        service.RegisterHealthCheck(new StaticStatusHealthCheck("UnhealthyCheck", HealthStatus.Unhealthy));

        // Act
        await service.CheckHealthAsync();

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, service.OverallStatus);
    }

    [Fact]
    public async Task ThrowOperationCanceledException_GivenCallerCancellationDuringCheck()
    {
        using var service = new HealthCheckService(new ConsoleLogger(), registerBuiltInHealthChecks: false);
        service.RegisterHealthCheck(new CancellingHealthCheck("CancelCheck"));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.CheckHealthAsync(cts.Token));
    }

    [Fact]
    public void ThrowArgumentOutOfRangeExceptionWithCheckIntervalParamName_GivenZeroCheckInterval()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new HealthCheckService(new ConsoleLogger(), checkInterval: TimeSpan.Zero));

        Assert.Equal("checkInterval", ex.ParamName);
    }

    [Fact]
    public void ThrowArgumentOutOfRangeExceptionWithCheckIntervalParamName_GivenNegativeCheckInterval()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new HealthCheckService(new ConsoleLogger(), checkInterval: TimeSpan.FromSeconds(-1)));

        Assert.Equal("checkInterval", ex.ParamName);
    }

    [Fact]
    public async Task ThrowOperationCanceledException_GivenCheckCancelsMidExecution()
    {
        using var service = new HealthCheckService(new ConsoleLogger(), registerBuiltInHealthChecks: false);
        service.RegisterHealthCheck(new MidFlightCancellingHealthCheck("MidFlightCancel"));

        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckHealthAsync(cts.Token));
    }

    [Fact]
    public async Task ReturnDegradedStatus_GivenDegradedCheckResult()
    {
        // Arrange
        using var service = new HealthCheckService(new ConsoleLogger(), registerBuiltInHealthChecks: false);
        service.RegisterHealthCheck(new StaticStatusHealthCheck("DegradedCheck", HealthStatus.Degraded));

        // Act
        await service.CheckHealthAsync();

        // Assert
        Assert.Equal(HealthStatus.Degraded, service.OverallStatus);
    }

    private sealed class CancellingHealthCheck : IHealthCheck
    {
        public CancellingHealthCheck(string name) => Name = name;

        public string Name { get; }

        public string Description => "Observes cancellation";

        public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default)
            => Task.FromCanceled<HealthCheckResult>(cancellationToken);
    }

    private sealed class MidFlightCancellingHealthCheck : IHealthCheck
    {
        public MidFlightCancellingHealthCheck(string name) => Name = name;

        public string Name { get; }

        public string Description => "Cancels while executing";

        public async Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return HealthCheckResult.Healthy("unreachable");
        }
    }

    private sealed class StaticStatusHealthCheck : IHealthCheck
    {
        private readonly HealthStatus _status;

        public StaticStatusHealthCheck(string name, HealthStatus status)
        {
            Name = name;
            _status = status;
        }

        public string Name { get; }
        public string Description => "Returns a fixed status for testing";

        public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new HealthCheckResult(_status, "static status"));
        }
    }
}
