using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Configurations;

namespace WorkflowForge.Extensions.Resilience.Tests;

public class CircuitBreakerPolicyShould
{
    private sealed class FakeTimeProvider : ISystemTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }
            = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Now => UtcNow.ToLocalTime();
        public DateTimeOffset Today => Now.Date;
    }

    private static CircuitBreakerSettings ActiveSettings()
        => new() { IsEnabled = true, FailureThreshold = 2, TimeWindow = TimeSpan.FromSeconds(10), OpenDuration = TimeSpan.FromSeconds(30), HalfOpenTestRequests = 1 };

    [Fact]
    public async Task ReturnResult_GivenSuccessfulOperation()
    {
        using var policy = new CircuitBreakerPolicy(ActiveSettings(), new FakeTimeProvider());

        var result = await policy.ExecuteAsync(() => Task.FromResult(42));

        Assert.Equal(42, result);
        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task StayClosed_GivenFailuresBelowThreshold()
    {
        using var policy = new CircuitBreakerPolicy(ActiveSettings(), new FakeTimeProvider());

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task OpenCircuit_GivenFailuresReachThresholdWithinWindow()
    {
        var time = new FakeTimeProvider();
        using var policy = new CircuitBreakerPolicy(ActiveSettings(), time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));

        Assert.Equal(CircuitBreakerState.Open, policy.State);
        await Assert.ThrowsAsync<CircuitBreakerOpenException>(() => policy.ExecuteAsync(() => Task.CompletedTask));
    }

    [Fact]
    public async Task NotOpen_GivenFailureOutsideTimeWindow()
    {
        var time = new FakeTimeProvider();
        using var policy = new CircuitBreakerPolicy(ActiveSettings(), time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += TimeSpan.FromSeconds(11);
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task ResetFailureCount_GivenSuccess()
    {
        var time = new FakeTimeProvider();
        using var policy = new CircuitBreakerPolicy(ActiveSettings(), time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        await policy.ExecuteAsync(() => Task.CompletedTask);
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task MoveToHalfOpen_GivenOpenDurationElapsed()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += settings.OpenDuration;

        Assert.Equal(CircuitBreakerState.HalfOpen, policy.State);
    }

    [Fact]
    public async Task CloseCircuit_GivenHalfOpenProbeSucceeds()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += settings.OpenDuration;
        await policy.ExecuteAsync(() => Task.CompletedTask);

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task ReopenCircuit_GivenHalfOpenProbeFails()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += settings.OpenDuration;
        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));

        Assert.Equal(CircuitBreakerState.Open, policy.State);
    }

    [Fact]
    public async Task RejectConcurrentProbe_GivenHalfOpenRequestInFlight()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);
        var probeStarted = new TaskCompletionSource<bool>();
        var releaseProbe = new TaskCompletionSource<bool>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += settings.OpenDuration;

        var probe = policy.ExecuteAsync(async () =>
        {
            probeStarted.SetResult(true);
            await releaseProbe.Task;
        });
        await probeStarted.Task;

        await Assert.ThrowsAsync<CircuitBreakerOpenException>(() => policy.ExecuteAsync(() => Task.CompletedTask));

        releaseProbe.SetResult(true);
        await probe;
        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task NotCountCallerCancellationAsFailure()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            policy.ExecuteAsync(() => throw new OperationCanceledException(cts.Token), cts.Token));

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
    }

    [Fact]
    public async Task NotCountWorkflowPauseAsFailure()
    {
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, new FakeTimeProvider());

        await Assert.ThrowsAsync<WorkflowPausedException>(() =>
            policy.ExecuteAsync(() => throw new WorkflowPausedException("continue")));

        Assert.Equal(CircuitBreakerState.Closed, policy.State);
        Assert.Equal("ok", await policy.ExecuteAsync(() => Task.FromResult("ok")));
    }

    [Fact]
    public void ThrowObjectDisposed_GivenDisposedPolicy()
    {
        var policy = new CircuitBreakerPolicy(ActiveSettings(), new FakeTimeProvider());
        policy.Dispose();

        Assert.Throws<ObjectDisposedException>(() => policy.ExecuteAsync(() => Task.CompletedTask).GetAwaiter().GetResult());
    }

    [Fact]
    public void ValidateClean_GivenDefaultSettings()
    {
        var settings = new CircuitBreakerSettings();

        Assert.Empty(settings.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(settings)));
    }

    [Fact]
    public async Task RaiseStateChanged_GivenTransitions()
    {
        var time = new FakeTimeProvider();
        var settings = ActiveSettings();
        settings.FailureThreshold = 1;
        using var policy = new CircuitBreakerPolicy(settings, time);
        var transitions = new System.Collections.Generic.List<(CircuitBreakerState Previous, CircuitBreakerState Current)>();
        policy.StateChanged += (_, e) => transitions.Add((e.PreviousState, e.CurrentState));

        await Assert.ThrowsAsync<InvalidOperationException>(() => policy.ExecuteAsync(() => throw new InvalidOperationException("boom")));
        time.UtcNow += settings.OpenDuration;
        await policy.ExecuteAsync(() => Task.CompletedTask);

        Assert.Equal(
            new[] { (CircuitBreakerState.Closed, CircuitBreakerState.Open), (CircuitBreakerState.Open, CircuitBreakerState.HalfOpen), (CircuitBreakerState.HalfOpen, CircuitBreakerState.Closed) },
            transitions);
    }
}
