using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Middleware;
using WorkflowForge.Operations;
using WorkflowForge.Options;
using WorkflowForge.Options.Middleware;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.MiddlewareTests;

/// <summary>
/// Regression tests for cancellation handling in the logging middleware: cancellation is
/// control flow and must not be logged as an error.
/// </summary>
public class LoggingMiddlewareCancellationShould
{
    [Fact]
    public async Task NotLogCancellationAsError_GivenCancelledOperation()
    {
        var logger = new RecordingLogger();
        var middleware = new global::WorkflowForge.Middleware.LoggingMiddleware(logger);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var foundry = new FakeWorkflowFoundry();
        var operation = new NoopOperation();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            middleware.ExecuteAsync(
                operation,
                foundry,
                null,
                _ => Task.FromException<object?>(new OperationCanceledException(cts.Token)),
                cts.Token));

        Assert.DoesNotContain(logger.Entries, e => e.Level == WorkflowForgeLogLevel.Error);
        Assert.Contains(logger.Entries, e => e.Level == WorkflowForgeLogLevel.Warning);
    }

    private sealed class NoopOperation : WorkflowOperationBase
    {
        public override string Name => "Noop";

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);
    }
}
