using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Testing;

namespace WorkflowForge.Extensions.Resilience.Polly.Tests;

public class ServiceCollectionExtensionsShould
{
    [Fact]
    public void RegisterPollyMiddlewareOptions_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        var result = services.AddWorkflowForgePolly();

        Assert.Same(services, result);
        var provider = services.BuildServiceProvider();
        var options = provider.GetService<PollyMiddlewareOptions>();
        Assert.NotNull(options);
    }

    [Fact]
    public void ApplyConfiguration_GivenAddWorkflowForgePollyWithConfigureAction()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(opts =>
        {
            opts.Enabled = false;
            opts.Retry.MaxRetryAttempts = 7;
        });

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<PollyMiddlewareOptions>();
        Assert.False(options.Enabled);
        Assert.Equal(7, options.Retry.MaxRetryAttempts);
    }

    [Fact]
    public void RegisterPollyMiddleware_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();

        var provider = services.BuildServiceProvider();
        var middleware = provider.GetService<PollyMiddleware>();
        Assert.NotNull(middleware);
    }

    [Fact]
    public void RegisterIWorkflowResilienceStrategy_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();

        var provider = services.BuildServiceProvider();
        var strategy = provider.GetService<IWorkflowResilienceStrategy>();
        Assert.NotNull(strategy);
    }

    [Fact]
    public async Task ExecuteSuccessfully_GivenAddWorkflowForgePollyResolvedStrategy()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();

        var provider = services.BuildServiceProvider();
        var strategy = provider.GetRequiredService<IWorkflowResilienceStrategy>();

        var result = await strategy.ExecuteAsync(() => System.Threading.Tasks.Task.FromResult(42), default);

        Assert.Equal(42, result);
    }

    [Fact]
    public void HaveCorrectName_GivenAddWorkflowForgePollyResolvedMiddleware()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();

        var provider = services.BuildServiceProvider();
        var middleware = provider.GetRequiredService<PollyMiddleware>();

        Assert.NotNull(middleware.Name);
        Assert.Contains("Polly", middleware.Name);
    }

    [Fact]
    public void BindSettings_GivenAddWorkflowForgePollyWithConfiguration()
    {
        var configData = new Dictionary<string, string?>
        {
            ["WorkflowForge:Custom:Polly:Enabled"] = "false",
            ["WorkflowForge:Custom:Polly:Retry:MaxRetryAttempts"] = "10",
            ["WorkflowForge:Custom:Polly:EnableComprehensivePolicies"] = "true"
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(configuration, "WorkflowForge:Custom:Polly");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<PollyMiddlewareOptions>();
        Assert.False(options.Enabled);
        Assert.Equal(10, options.Retry.MaxRetryAttempts);
        Assert.True(options.EnableComprehensivePolicies);
    }

    [Fact]
    public void BindCorrectly_GivenAddWorkflowForgePollyWithCustomSectionName()
    {
        var configData = new Dictionary<string, string?>
        {
            ["Custom:Polly:Retry:MaxRetryAttempts"] = "15"
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(configuration, "Custom:Polly");

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<PollyMiddlewareOptions>();
        Assert.Equal(15, options.Retry.MaxRetryAttempts);
    }

    [Fact]
    public void NotThrow_GivenAddWorkflowForgePollyCalledMultipleTimes()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();
        services.AddWorkflowForgePolly();
        services.AddWorkflowForgePolly();

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<PollyMiddlewareOptions>();
        Assert.NotNull(options);
    }

    [Fact]
    public void ResolveComprehensiveMiddleware_GivenAddWorkflowForgePollyWithEnableComprehensivePolicies()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(opts =>
        {
            opts.EnableComprehensivePolicies = true;
            opts.Retry.IsEnabled = true;
            opts.CircuitBreaker.IsEnabled = true;
            opts.Timeout.IsEnabled = true;
        });

        var provider = services.BuildServiceProvider();
        var middleware = provider.GetRequiredService<PollyMiddleware>();

        Assert.Equal("PollyComprehensive", middleware.Name);
    }

    [Fact]
    public void NotThrow_GivenAddWorkflowForgePollyWithNullConfigureAction()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(null);

        var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<PollyMiddlewareOptions>();
        Assert.NotNull(options);
    }

    [Fact]
    public void ReturnNoOpStrategy_GivenAddWorkflowForgePollyWhenDisabled()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(opts =>
        {
            opts.Enabled = false;
        });

        var provider = services.BuildServiceProvider();
        var strategy = provider.GetRequiredService<IWorkflowResilienceStrategy>();

        Assert.Equal("NoOp", strategy.Name);
    }

    [Fact]
    public void ReturnMiddlewareWithNoStrategies_GivenAddWorkflowForgePollyWhenEverythingDisabled()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly(opts =>
        {
            opts.Enabled = true;
            opts.EnableComprehensivePolicies = false;
            opts.Retry.IsEnabled = false;
        });

        var provider = services.BuildServiceProvider();
        var middleware = provider.GetRequiredService<PollyMiddleware>();

        Assert.Equal("PollyNoStrategies", middleware.Name);
    }

    [Fact]
    public void ThrowInvalidOperationException_GivenAddWorkflowForgePollyWithInvalidOptions()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowForgePolly(opts => opts.Retry.MaxRetryAttempts = -1));

        Assert.Contains("MaxRetryAttempts", ex.Message);
    }

    [Fact]
    public void ThrowInvalidOperationException_GivenAddWorkflowForgePollyWithInvalidConfigurationValues()
    {
        var configData = new Dictionary<string, string?>
        {
            ["WorkflowForge:Invalid:Polly:Retry:BaseDelay"] = "00:15:00"
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowForgePolly(configuration, "WorkflowForge:Invalid:Polly"));

        Assert.Contains("BaseDelay", ex.Message);
    }

    [Fact]
    public void RegisterSingletonMiddlewareAndStrategy_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);

        services.AddWorkflowForgePolly();

        using var provider = services.BuildServiceProvider();

        // Circuit-breaker state only accumulates on a shared pipeline instance,
        // so both registrations must be singletons.
        Assert.Same(provider.GetRequiredService<PollyMiddleware>(), provider.GetRequiredService<PollyMiddleware>());
        Assert.Same(provider.GetRequiredService<IWorkflowResilienceStrategy>(), provider.GetRequiredService<IWorkflowResilienceStrategy>());
    }

    [Fact]
    public void UseTheRegisteredOptionsInstance_GivenAddWorkflowForgePolly()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkflowForgeLogger>(TestNullLogger.Instance);
        services.AddSingleton(new PollyMiddlewareOptions { Enabled = false });

        // The configure action mutates a fresh instance, but TryAdd semantics keep
        // the pre-registered one; the middleware must be built from the
        // DI-resolved options, not the closure.
        services.AddWorkflowForgePolly(opts => opts.Enabled = true);

        using var provider = services.BuildServiceProvider();
        var middleware = provider.GetRequiredService<PollyMiddleware>();

        Assert.Equal("PollyDisabled", middleware.Name);
    }
}
