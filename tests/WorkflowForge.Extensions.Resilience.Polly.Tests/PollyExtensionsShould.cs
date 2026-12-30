using System;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Testing;

namespace WorkflowForge.Extensions.Resilience.Polly.Tests;

public class PollyExtensionsShould
{
    [Fact]
    public void NotAddMiddleware_GivenUsePollyFromSettingsWhenDisabled()
    {
        var foundry = new FakeWorkflowFoundry();
        var options = new PollyMiddlewareOptions
        {
            Enabled = false
        };

        var result = foundry.UsePollyFromSettings(options);

        Assert.Same(foundry, result);
        Assert.Empty(foundry.Middlewares);
    }

    [Fact]
    public void ThrowArgumentNullException_GivenUsePollyFromSettingsWithNullFoundry()
    {
        var options = new PollyMiddlewareOptions();

        Assert.Throws<ArgumentNullException>(() => ((IWorkflowFoundry)null!).UsePollyFromSettings(options));
    }

    [Fact]
    public void ThrowArgumentNullException_GivenUsePollyFromSettingsWithNullSettings()
    {
        var foundry = new FakeWorkflowFoundry();

        Assert.Throws<ArgumentNullException>(() => foundry.UsePollyFromSettings(null!));
    }

    [Fact]
    public void AddComprehensiveMiddleware_GivenUsePollyFromSettingsWhenComprehensiveEnabled()
    {
        var foundry = new FakeWorkflowFoundry();
        var options = new PollyMiddlewareOptions
        {
            Enabled = true,
            EnableComprehensivePolicies = true,
            Retry = { MaxRetryAttempts = 2 },
            CircuitBreaker = { FailureThreshold = 3, BreakDuration = TimeSpan.FromSeconds(1) },
            Timeout = { DefaultTimeout = TimeSpan.FromMilliseconds(100) }
        };

        var result = foundry.UsePollyFromSettings(options);

        Assert.Same(foundry, result);
        Assert.Single(foundry.Middlewares);
        var middleware = Assert.IsType<PollyMiddleware>(foundry.Middlewares[0]);
        Assert.Contains("Comprehensive", middleware.Name);
    }

    [Fact]
    public void AddOnlyEnabledMiddlewares_GivenUsePollyFromSettingsWhenIndividualPoliciesConfigured()
    {
        var foundry = new FakeWorkflowFoundry();
        var options = new PollyMiddlewareOptions
        {
            Enabled = true,
            EnableComprehensivePolicies = false,
            Retry =
            {
                IsEnabled = true,
                MaxRetryAttempts = 3,
                BaseDelay = TimeSpan.FromMilliseconds(10)
            },
            CircuitBreaker = { IsEnabled = false },
            Timeout =
            {
                IsEnabled = true,
                DefaultTimeout = TimeSpan.FromMilliseconds(50)
            }
        };

        var result = foundry.UsePollyFromSettings(options);

        Assert.Same(foundry, result);
        Assert.Equal(2, foundry.Middlewares.Count);
        Assert.Contains(foundry.Middlewares, m => Assert.IsType<PollyMiddleware>(m).Name.StartsWith("PollyRetry", StringComparison.Ordinal));
        Assert.Contains(foundry.Middlewares, m => Assert.IsType<PollyMiddleware>(m).Name.StartsWith("PollyTimeout", StringComparison.Ordinal));
    }

    [Fact]
    public async Task KeepTheCircuitClosedThroughTheThroughputWindow_GivenUsePollyFromSettingsWithCircuitBreakerSettings()
    {
        var options = new PollyMiddlewareOptions
        {
            Enabled = true,
            Retry = { IsEnabled = false },
            CircuitBreaker =
            {
                IsEnabled = true,
                FailureThreshold = 2,
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(5)
            },
            Timeout = { IsEnabled = false }
        };

        using var foundry = WorkflowForge.CreateFoundry("PollyThroughput");
        foundry.UsePollyFromSettings(options);
        var workflow = WorkflowForge.CreateWorkflow("PollyThroughput")
            .AddOperation("always-fails", (_, _) => throw new InvalidOperationException("fail"))
            .Build();
        using var smith = WorkflowForge.CreateSmith();

        // MinimumThroughput = 10 with FailureThreshold = 2 maps to a 0.2 failure ratio and a
        // throughput of 10, so the circuit must stay closed for the first ten calls. The old
        // threshold-only mapping opened the circuit after two consecutive failures.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
            Assert.Equal("WorkflowOperationException", ex.GetType().Name);
        }
    }

    [Fact]
    public async Task ApplyGrowingExponentialDelays_GivenUsePollyFromSettingsWithExponentialBackoff()
    {
        var options = new PollyMiddlewareOptions
        {
            Enabled = true,
            Retry =
            {
                IsEnabled = true,
                MaxRetryAttempts = 2,
                BaseDelay = TimeSpan.FromMilliseconds(300),
                BackoffType = "Exponential",
                UseJitter = false
            },
            CircuitBreaker = { IsEnabled = false },
            Timeout = { IsEnabled = false }
        };

        using var foundry = WorkflowForge.CreateFoundry("PollyBackoff");
        foundry.UsePollyFromSettings(options);
        var workflow = WorkflowForge.CreateWorkflow("PollyBackoff")
            .AddOperation("always-fails", (_, _) => throw new InvalidOperationException("fail"))
            .Build();
        using var smith = WorkflowForge.CreateSmith();

        // Exponential backoff must grow: 300ms before the first retry and 600ms
        // before the second. Capping MaxDelay at BaseDelay (the old behavior)
        // would only spend 600ms in retry delays.
        var started = DateTime.UtcNow;
        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        var elapsed = DateTime.UtcNow - started;

        Assert.True(elapsed >= TimeSpan.FromMilliseconds(850), $"Expected at least 900ms of retry delays, took {elapsed.TotalMilliseconds}ms");
        Assert.True(elapsed < TimeSpan.FromSeconds(10), $"Retry loop ran away, took {elapsed.TotalSeconds}s");
    }
}
