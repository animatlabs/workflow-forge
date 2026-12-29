using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Testing;
using Xunit;

namespace WorkflowForge.Extensions.Resilience.Polly.Tests;

public class PollyFromOptionsCoverageShould
{
    [Fact]
    public void ThrowArgumentNullException_GivenNullOptions()
        => Assert.Throws<ArgumentNullException>(() => PollyMiddleware.FromOptions(null!, TestNullLogger.Instance));

    [Fact]
    public void ThrowArgumentNullException_GivenNullLogger()
        => Assert.Throws<ArgumentNullException>(() => PollyMiddleware.FromOptions(new PollyMiddlewareOptions(), null!));

    [Fact]
    public void NameThePipelineDisabled_GivenTheExtensionIsOff()
    {
        var middleware = PollyMiddleware.FromOptions(
            new PollyMiddlewareOptions { Enabled = false },
            TestNullLogger.Instance);

        Assert.Equal("PollyDisabled", middleware.Name);
    }

    [Fact]
    public void UseTheComprehensivePipeline_GivenEnableComprehensivePolicies()
    {
        var middleware = PollyMiddleware.FromOptions(
            new PollyMiddlewareOptions { EnableComprehensivePolicies = true },
            TestNullLogger.Instance);

        Assert.Equal("PollyComprehensive", middleware.Name);
    }

    [Theory]
    [InlineData("Exponential")]
    [InlineData("Linear")]
    [InlineData("Constant")]
    [InlineData("something-else")]
    [InlineData(null)]
    public void BuildARetryPipeline_GivenAnyBackoffType(string? backoffType)
    {
        var options = new PollyMiddlewareOptions
        {
            Retry = { IsEnabled = true, BackoffType = backoffType! }
        };

        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        Assert.Equal("Polly(retry)", middleware.Name);
    }

    [Fact]
    public void BuildACircuitBreakerOnlyPipeline_GivenOnlyTheBreakerIsEnabled()
    {
        var options = new PollyMiddlewareOptions
        {
            Retry = { IsEnabled = false },
            CircuitBreaker = { IsEnabled = true, FailureThreshold = 20, MinimumThroughput = 1 }
        };

        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        Assert.Equal("Polly(circuitBreaker)", middleware.Name);
    }

    [Fact]
    public async Task OpenTheCircuit_GivenFromOptionsBreakerWithEnoughFailures()
    {
        var options = new PollyMiddlewareOptions
        {
            Retry = { IsEnabled = false },
            CircuitBreaker = { IsEnabled = true, FailureThreshold = 2, MinimumThroughput = 2, BreakDuration = TimeSpan.FromSeconds(5) }
        };
        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        using var foundry = WorkflowForge.CreateFoundry("PollyBreaker");
        var workflow = WorkflowForge.CreateWorkflow("PollyBreaker")
            .AddOperation("always-fails", (_, _) => throw new InvalidOperationException("fail"))
            .Build();
        foundry.AddMiddleware(middleware);
        using var smith = WorkflowForge.CreateSmith();

        for (var i = 0; i < 2; i++)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        }

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        Assert.Equal("BrokenCircuitException", ex.GetType().Name);
    }

    [Fact]
    public async Task OpenTheCircuitOnlyAfterTheWholeThroughputWindowFails_GivenFailureThresholdExceedsMinimumThroughput()
    {
        var options = new PollyMiddlewareOptions
        {
            Retry = { IsEnabled = false },
            CircuitBreaker = { IsEnabled = true, FailureThreshold = 20, MinimumThroughput = 10, BreakDuration = TimeSpan.FromSeconds(5) }
        };
        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        using var foundry = WorkflowForge.CreateFoundry("PollyBreakerClamp");
        var workflow = WorkflowForge.CreateWorkflow("PollyBreakerClamp")
            .AddOperation("always-fails", (_, _) => throw new InvalidOperationException("fail"))
            .Build();
        foundry.AddMiddleware(middleware);
        using var smith = WorkflowForge.CreateSmith();

        // Threshold 20 with a 10-call window maps to ratio 1.0: the circuit
        // stays closed until every call in the window has failed. (WorkflowForge
        // wraps operation failures in WorkflowOperationException.)
        for (var i = 0; i < 10; i++)
        {
            var before = await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
            Assert.Equal("WorkflowOperationException", before.GetType().Name);
        }

        var after = await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        Assert.Equal("BrokenCircuitException", after.GetType().Name);
    }

    [Fact]
    public async Task HonorThePerPolicyIsEnabledFlags_GivenComprehensiveMode()
    {
        var options = new PollyMiddlewareOptions
        {
            EnableComprehensivePolicies = true,
            Retry = { IsEnabled = true, MaxRetryAttempts = 2, BaseDelay = TimeSpan.FromMilliseconds(10), UseJitter = false },
            CircuitBreaker = { IsEnabled = false },
            Timeout = { IsEnabled = false, DefaultTimeout = TimeSpan.FromMilliseconds(50) }
        };
        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        using var foundry = WorkflowForge.CreateFoundry("PollyCompFlags");
        var attempts = 0;
        var workflow = WorkflowForge.CreateWorkflow("PollyCompFlags")
            .AddOperation("slow-fails", async (_, _) =>
            {
                attempts++;
                await Task.Delay(TimeSpan.FromMilliseconds(300));
                throw new InvalidOperationException("fail");
            })
            .Build();
        foundry.AddMiddleware(middleware);
        using var smith = WorkflowForge.CreateSmith();

        // Timeout is disabled, so each 300ms attempt must not be rejected by the
        // 50ms DefaultTimeout even though comprehensive mode is on (a timeout
        // would also stop the retry since retries do not handle timeouts); retry
        // is enabled, so the operation runs 3 times in total.
        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));

        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task HonorTheConfiguredMinimumThroughput_GivenComprehensiveModeWithBreaker()
    {
        var options = new PollyMiddlewareOptions
        {
            EnableComprehensivePolicies = true,
            Retry = { IsEnabled = false },
            CircuitBreaker = { IsEnabled = true, FailureThreshold = 3, MinimumThroughput = 3, BreakDuration = TimeSpan.FromSeconds(5) },
            Timeout = { IsEnabled = false }
        };
        var middleware = PollyMiddleware.FromOptions(options, TestNullLogger.Instance);

        using var foundry = WorkflowForge.CreateFoundry("PollyCompBreaker");
        var workflow = WorkflowForge.CreateWorkflow("PollyCompBreaker")
            .AddOperation("always-fails", (_, _) => throw new InvalidOperationException("fail"))
            .Build();
        foundry.AddMiddleware(middleware);
        using var smith = WorkflowForge.CreateSmith();

        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        }

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));
        Assert.Equal("BrokenCircuitException", ex.GetType().Name);
    }

    [Fact]
    public void ResolveEveryRegisteredService_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);
        services.AddWorkflowForgePolly(opts => opts.Retry.MaxRetryAttempts = 4);

        using var provider = services.BuildServiceProvider();

        Assert.Equal(4, provider.GetRequiredService<PollyMiddlewareOptions>().Retry.MaxRetryAttempts);
        Assert.NotNull(provider.GetRequiredService<PollyMiddleware>());
        Assert.NotNull(provider.GetRequiredService<IWorkflowResilienceStrategy>());
    }

    [Fact]
    public void ResolveANoOpStrategy_GivenTheExtensionIsDisabled()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);
        services.AddWorkflowForgePolly(opts => opts.Enabled = false);

        using var provider = services.BuildServiceProvider();

        Assert.Equal("NoOp", provider.GetRequiredService<IWorkflowResilienceStrategy>().Name);
    }

    [Fact]
    public void ResolveAComprehensiveStrategy_GivenComprehensivePoliciesAreEnabled()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);
        services.AddWorkflowForgePolly(opts => opts.EnableComprehensivePolicies = true);

        using var provider = services.BuildServiceProvider();

        Assert.NotEqual("NoOp", provider.GetRequiredService<IWorkflowResilienceStrategy>().Name);
    }
}
