using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.TestingTests;

/// <summary>
/// Regression tests for middleware execution in the fake foundry: middleware registered via
/// AddMiddleware must actually run, with the same order and short-circuit semantics as the
/// production foundry.
/// </summary>
public class FakeWorkflowFoundryMiddlewareExecutionShould
{
    [Fact]
    public async Task ExecuteRegisteredMiddleware_AroundEveryOperation()
    {
        var fake = new FakeWorkflowFoundry();
        var invocations = new List<string>();
        fake.AddMiddleware(new RecordingMiddleware("Outer", invocations));
        fake.AddMiddleware(new RecordingMiddleware("Inner", invocations));
        fake.AddOperation(new RecordingOperation("OpOne", invocations));
        fake.AddOperation(new RecordingOperation("OpTwo", invocations));

        await fake.ForgeAsync();

        // First-added middleware is the outermost layer, wrapping every operation.
        Assert.Equal(
            new[] { "Outer", "Inner", "OpOne", "Inner", "Outer", "Outer", "Inner", "OpTwo", "Inner", "Outer" },
            invocations);
    }

    [Fact]
    public async Task ShortCircuitTheOperation_GivenMiddlewareSkipsNext()
    {
        var fake = new FakeWorkflowFoundry();
        var forged = false;
        fake.AddMiddleware(new ShortCircuitingMiddleware("short-circuited"));
        fake.AddOperation(new DelegateWorkflowOperation("Op", (_, _, _) =>
        {
            forged = true;
            return Task.FromResult<object?>(null);
        }));

        await fake.ForgeAsync();

        Assert.False(forged);
        Assert.Equal("short-circuited", fake.Properties["LastResult"]);
    }

    [Fact]
    public async Task FlowInputAndOutputThroughThePipeline()
    {
        var fake = new FakeWorkflowFoundry();
        fake.AddMiddleware(new TransformingMiddleware());
        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "Produce", (_, _, _) => Task.FromResult("seed")));
        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "Echo", (input, _, _) => Task.FromResult("op:" + input)));

        await fake.ForgeAsync();

        // The middleware wraps every operation's result, and the second operation receives
        // the first one's wrapped output through the pipeline.
        Assert.Equal("middleware:op:middleware:seed", fake.Properties["LastResult"]);
    }

    [Fact]
    public async Task PassTheCancellationToken_ToRegisteredMiddleware()
    {
        var fake = new FakeWorkflowFoundry();
        CancellationToken? seenToken = null;
        fake.AddMiddleware(new ObservingMiddleware(token => seenToken = token));
        fake.AddOperation(new DelegateWorkflowOperation("Op", (_, _, _) => Task.FromResult<object?>(null)));

        using var cts = new CancellationTokenSource();
        await fake.ForgeAsync(cts.Token);

        Assert.Equal(cts.Token, seenToken);
    }

    private sealed class RecordingMiddleware : IWorkflowOperationMiddleware
    {
        private readonly string _name;
        private readonly List<string> _invocations;

        public RecordingMiddleware(string name, List<string> invocations)
        {
            _name = name;
            _invocations = invocations;
        }

        public async Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            _invocations.Add(_name);
            var result = await next(cancellationToken).ConfigureAwait(false);
            _invocations.Add(_name);
            return result;
        }
    }

    private sealed class ShortCircuitingMiddleware : IWorkflowOperationMiddleware
    {
        private readonly object? _result;

        public ShortCircuitingMiddleware(object? result)
        {
            _result = result;
        }

        public Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            foundry.Properties["LastResult"] = _result;
            return Task.FromResult(_result);
        }
    }

    private sealed class TransformingMiddleware : IWorkflowOperationMiddleware
    {
        public async Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            var result = await next(cancellationToken).ConfigureAwait(false);
            var transformed = "middleware:" + result;
            foundry.Properties["LastResult"] = transformed;
            return transformed;
        }
    }

    private sealed class ObservingMiddleware : IWorkflowOperationMiddleware
    {
        private readonly Action<CancellationToken> _observe;

        public ObservingMiddleware(Action<CancellationToken> observe)
        {
            _observe = observe;
        }

        public async Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            _observe(cancellationToken);
            return await next(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class RecordingOperation : WorkflowOperationBase
    {
        private readonly List<string> _invocations;

        public RecordingOperation(string name, List<string> invocations)
        {
            Name = name;
            _invocations = invocations;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _invocations.Add(Name);
            return Task.FromResult<object?>(null);
        }
    }
}
