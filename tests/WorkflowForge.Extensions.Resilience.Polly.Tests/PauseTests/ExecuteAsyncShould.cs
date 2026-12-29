using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Loggers;
using WorkflowForge.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Resilience.Polly.Tests.PauseTests;

public class ExecuteAsyncShould
{
    // More pauses than any circuit breaker below allows as failures.
    private const int Runs = 12;

    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(1);

    public static IEnumerable<object[]> Middlewares()
    {
        var options = new PollyMiddlewareOptions();
        options.Retry.IsEnabled = true;
        options.Retry.BaseDelay = Delay;
        options.CircuitBreaker.IsEnabled = true;

        yield return new object[] { PollyMiddleware.WithRetryPolicy(NullLogger.Instance, 3, Delay) };
        yield return new object[] { PollyMiddleware.WithCircuitBreakerPolicy(NullLogger.Instance, 1) };
        yield return new object[] { PollyMiddleware.WithComprehensivePolicy(NullLogger.Instance, 3, Delay, 1) };
        yield return new object[] { PollyMiddleware.FromOptions(options, NullLogger.Instance) };
    }

    public static IEnumerable<object[]> Strategies()
    {
        yield return new object[] { PollyResilienceStrategy.CreateRetryPolicy(3, Delay) };
        yield return new object[] { PollyResilienceStrategy.CreateCircuitBreakerPolicy(1) };
        yield return new object[] { PollyResilienceStrategy.CreateComprehensivePolicy(3, Delay, 1) };
    }

    [Theory]
    [MemberData(nameof(Middlewares))]
    public async Task NotRetryOrOpenCircuit_GivenMiddlewareStepPauses(PollyMiddleware middleware)
    {
        var attempts = 0;
        using var foundry = WorkflowForge.CreateFoundry("Pause");
        var step = new PausingStep(() => attempts++);

        await AssertPausesEveryRunAsync(() => middleware.ExecuteAsync(
            step, foundry, null, token => step.ForgeAsync(null, foundry, token)));

        Assert.Equal(Runs, attempts);
    }

    [Theory]
    [MemberData(nameof(Strategies))]
    public async Task NotRetryOrOpenCircuit_GivenStrategyOperationPauses(IWorkflowResilienceStrategy strategy)
    {
        var attempts = 0;

        await AssertPausesEveryRunAsync(() => strategy.ExecuteAsync(() =>
        {
            attempts++;
            throw new WorkflowPausedException("approve");
        }));

        Assert.Equal(Runs, attempts);
    }

    [Theory]
    [InlineData("retry")]
    [InlineData("circuit")]
    [InlineData("comprehensive")]
    public async Task NotRetryOrOpenCircuit_GivenWrappedStepPauses(string policy)
    {
        var attempts = 0;
        var settings = new PollyMiddlewareOptions();
        settings.Retry.IsEnabled = true;
        settings.Retry.BaseDelay = Delay;
        settings.CircuitBreaker.IsEnabled = true;
        var step = new PausingStep(() => attempts++);
        using var foundry = WorkflowForge.CreateFoundry("Pause");
        using var wrapped = policy switch
        {
            "retry" => PollyRetryOperation.WithRetryPolicy(step, 3, Delay),
            "circuit" => PollyRetryOperation.WithCircuitBreakerPolicy(step, 1),
            _ => PollyRetryOperation.WithComprehensivePolicy(step, settings)
        };

        await AssertPausesEveryRunAsync(() => wrapped.ForgeAsync(null, foundry));

        Assert.Equal(Runs, attempts);
    }

    private static async Task AssertPausesEveryRunAsync(Func<Task> run)
    {
        for (var i = 0; i < Runs; i++)
        {
            await Assert.ThrowsAsync<WorkflowPausedException>(run);
        }
    }

    private sealed class PausingStep : WorkflowOperationBase
    {
        private readonly Action _onExecute;

        public PausingStep(Action onExecute) => _onExecute = onExecute;

        public override string Name => "Wait";

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _onExecute();
            throw new WorkflowPausedException("approve");
        }
    }
}
