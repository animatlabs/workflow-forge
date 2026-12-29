using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.TestingTests.FakeWorkflowFoundryTests
{
    public class ForgeAsyncShould
    {
        [Fact]
        public async Task NotRaiseOperationFailed_GivenStepPauses()
        {
            using var foundry = new FakeWorkflowFoundry();
            var failures = 0;
            foundry.OperationFailed += (_, _) => failures++;
            foundry.AddOperation(new ActionWorkflowOperation(
                "Wait", (_, _, _) => throw new WorkflowPausedException("approve")));

            await Assert.ThrowsAsync<WorkflowPausedException>(() => foundry.ForgeAsync());

            Assert.Equal(0, failures);
        }

        [Fact]
        public async Task ThrowInvalidOperationException_GivenAddOperationWhileForgeAsyncIsRunning()
        {
            // Arrange - ForgeAsync freezes the pipeline, so mid-run mutation must be rejected
            using var foundry = new FakeWorkflowFoundry();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            foundry.AddOperation(new ActionWorkflowOperation("Block", (_, _, _) =>
            {
                started.TrySetResult(true);
                return release.Task;
            }));

            var run = foundry.ForgeAsync();
            await started.Task;

            // Act & Assert
            Assert.Throws<InvalidOperationException>(
                () => foundry.AddOperation(new ActionWorkflowOperation("Late", (_, _, _) => Task.CompletedTask)));

            release.TrySetResult(true);
            await run;
        }

        [Fact]
        public async Task ThrowInvalidOperationException_GivenConcurrentForgeAsync()
        {
            // Arrange - a re-entrancy guard must reject a second concurrent run instead of
            // corrupting the shared run state
            using var foundry = new FakeWorkflowFoundry();
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            foundry.AddOperation(new ActionWorkflowOperation("Block", (_, _, _) => release.Task));

            var first = foundry.ForgeAsync();

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => foundry.ForgeAsync());

            release.TrySetResult(true);
            await first;
        }

        [Fact]
        public async Task SwallowSubscriberExceptions_GivenThrowingEventHandlers()
        {
            // Arrange - production catches, logs and swallows event-subscriber exceptions
            using var foundry = new FakeWorkflowFoundry();
            foundry.AddOperation(new ActionWorkflowOperation("Ok", (_, _, _) => Task.CompletedTask));
            foundry.OperationStarted += (_, _) => throw new InvalidOperationException("started subscriber");
            foundry.OperationCompleted += (_, _) => throw new InvalidOperationException("completed subscriber");

            // Act
            var ex = await Record.ExceptionAsync(() => foundry.ForgeAsync());

            // Assert
            Assert.Null(ex);
            Assert.Single(foundry.ExecutedOperations);
        }

        [Fact]
        public async Task ContinueAndAggregateErrors_GivenContinueOnError()
        {
            // Arrange - ContinueOnError must run the remaining operations and aggregate the
            // failures into an AggregateException, like the production foundry
            using var foundry = new FakeWorkflowFoundry();
            foundry.Options.ContinueOnError = true;
            var failures = 0;
            foundry.OperationFailed += (_, _) => failures++;
            foundry.AddOperation(new ThrowingOperation());
            var secondRan = false;
            foundry.AddOperation(new ActionWorkflowOperation("After", (_, _, _) =>
            {
                secondRan = true;
                return Task.CompletedTask;
            }));

            // Act
            var ex = await Assert.ThrowsAsync<AggregateException>(() => foundry.ForgeAsync());

            // Assert
            Assert.Single(ex.InnerExceptions);
            Assert.IsType<InvalidOperationException>(ex.InnerExceptions[0]);
            Assert.Equal(1, failures);
            Assert.True(secondRan);
            // ExecutedOperations records completed operations; the failed one surfaced via
            // OperationFailed and the aggregate instead.
            Assert.Single(foundry.ExecutedOperations);
        }

        [Fact]
        public async Task PassPreviousInputNotOutput_GivenEnableOutputChainingDisabled()
        {
            // Arrange - with chaining disabled the next operation receives the same input the
            // previous one received, not its output
            using var foundry = new FakeWorkflowFoundry();
            foundry.Options.EnableOutputChaining = false;
            object? secondInput = "unset";
            foundry.AddOperation(new DelegateWorkflowOperation("Produce", (_, _, _) => Task.FromResult<object?>("output")));
            foundry.AddOperation(new ActionWorkflowOperation("Consume", (input, _, _) =>
            {
                secondInput = input;
                return Task.CompletedTask;
            }));

            // Act
            await foundry.ForgeAsync();

            // Assert
            Assert.Null(secondInput);
        }

        [Fact]
        public async Task PassPreviousOutput_GivenEnableOutputChainingEnabled()
        {
            // Arrange - chaining is enabled by default
            using var foundry = new FakeWorkflowFoundry();
            object? secondInput = "unset";
            foundry.AddOperation(new DelegateWorkflowOperation("Produce", (_, _, _) => Task.FromResult<object?>("output")));
            foundry.AddOperation(new ActionWorkflowOperation("Consume", (input, _, _) =>
            {
                secondInput = input;
                return Task.CompletedTask;
            }));

            // Act
            await foundry.ForgeAsync();

            // Assert
            Assert.Equal("output", secondInput);
        }

        private sealed class ThrowingOperation : WorkflowOperationBase
        {
            public override string Name => "Throw";

            protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("boom");
        }
    }
}
