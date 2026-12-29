using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Resilience.Abstractions;
using WorkflowForge.Extensions.Resilience.Strategies;
using Xunit;

namespace WorkflowForge.Extensions.Resilience.Tests.ResilienceStrategyBaseTests;

public class ExecuteAsyncShould
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(1);

    public static IEnumerable<object[]> Strategies()
    {
        yield return new object[] { new FixedIntervalStrategy(Delay, 3) };
        yield return new object[] { new FixedIntervalStrategy(Delay, 3, _ => true) };
        yield return new object[] { new ExponentialBackoffStrategy(Delay, Delay, 3) };
        yield return new object[] { new RandomIntervalStrategy(3, Delay, Delay + Delay) };
    }

    [Theory]
    [MemberData(nameof(Strategies))]
    public async Task NotRetry_GivenOperationPauses(IWorkflowResilienceStrategy strategy)
    {
        var attempts = 0;

        await Assert.ThrowsAsync<WorkflowPausedException>(() => strategy.ExecuteAsync(() =>
        {
            attempts++;
            throw new WorkflowPausedException("approve");
        }));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task NotLogCancellationAsAnError_GivenOperationIsCancelled()
    {
        var logger = new Mock<IWorkflowForgeLogger>();
        var strategy = new FixedIntervalStrategy(TimeSpan.FromMilliseconds(1), 3, logger: logger.Object);

        await Assert.ThrowsAsync<OperationCanceledException>(() => strategy.ExecuteAsync(
            () => throw new OperationCanceledException()));

        logger.Verify(
            l => l.LogError(
                It.IsAny<Exception>(),
                It.IsAny<string>(),
                It.IsAny<object[]>()),
            Times.Never);
    }
}
