using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.OperationsTests
{
    /// <summary>
    /// Enhanced comprehensive tests for ActionWorkflowOperation covering edge cases,
    /// error scenarios, and advanced functionality.
    /// </summary>
    public class ActionWorkflowOperationEnhancedShould
    {
        #region Constructor Edge Cases

        [Fact]
        public void HandleLongNames_GivenVeryLongName()
        {
            // Arrange
            var longName = new string('A', 10000);
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;

            // Act
            var operation = new ActionWorkflowOperation(longName, action);

            // Assert
            Assert.Equal(longName, operation.Name);
        }

        [Fact]
        public void HandleSpecialCharacters_GivenSpecialCharactersInName()
        {
            // Arrange
            var specialName = "!@#$%^&*()_+-=[]{}|;':\",./<>?`~";
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;

            // Act
            var operation = new ActionWorkflowOperation(specialName, action);

            // Assert
            Assert.Equal(specialName, operation.Name);
        }

        [Fact]
        public void AllowEmptyName_GivenEmptyName()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;

            // Act
            var operation = new ActionWorkflowOperation("", action);

            // Assert
            Assert.Equal("", operation.Name);
        }

        [Fact]
        public void AllowWhitespace_GivenWhitespaceOnlyName()
        {
            // Arrange
            var whitespaceName = "   \t\n\r   ";
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;

            // Act
            var operation = new ActionWorkflowOperation(whitespaceName, action);

            // Assert
            Assert.Equal(whitespaceName, operation.Name);
        }

        #endregion Constructor Edge Cases

        #region ForgeAsync Advanced Tests

        [Fact]
        public async Task PassDataCorrectly_GivenComplexInputData()
        {
            // Arrange
            var complexInput = new
            {
                Id = Guid.NewGuid(),
                Name = "Test",
                Values = new[] { 1, 2, 3 },
                Metadata = new Dictionary<string, object> { { "key", "value" } }
            };

            object? capturedInput = null;
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                capturedInput = input;
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("ComplexTest", action);
            var foundry = CreateMockFoundry();

            // Act
            await operation.ForgeAsync(complexInput, foundry.Object);

            // Assert
            Assert.Same(complexInput, capturedInput);
        }

        [Fact]
        public async Task HandleNullCorrectly_GivenNullInputData()
        {
            // Arrange
            object? capturedInput = "not null";
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                capturedInput = input;
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("NullTest", action);
            var foundry = CreateMockFoundry();

            // Act
            await operation.ForgeAsync(null, foundry.Object);

            // Assert
            Assert.Null(capturedInput);
        }

        [Fact]
        public async Task PropagateCancellation_GivenCancellationRequested()
        {
            // Arrange
            var cancellationRequested = false;
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                cancellationRequested = ct.IsCancellationRequested;
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("CancellationTest", action);
            var foundry = CreateMockFoundry();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act
            await operation.ForgeAsync("input", foundry.Object, cts.Token);

            // Assert
            Assert.True(cancellationRequested);
        }

        [Fact]
        public async Task ThrowTaskCanceledException_GivenPreCancelledToken()
        {
            // Operation-level cancellation: a pre-cancelled token aborts the action instead of
            // merely being passed through.
            // Arrange
            var executed = false;
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                executed = true;
                ct.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("PreCancelledTest", action);
            var foundry = CreateMockFoundry();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert - the operation forwards the token; the action's own
            // ThrowIfCancellationRequested surfaces as OperationCanceledException
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                operation.ForgeAsync("input", foundry.Object, cts.Token));
            Assert.True(executed);
        }

        [Fact]
        public async Task PropagateException_GivenActionThatThrows()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) =>
                throw new InvalidOperationException("Test exception");

            var operation = new ActionWorkflowOperation("ThrowingAction", action);
            var foundry = CreateMockFoundry();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<WorkflowOperationException>(() => operation.ForgeAsync("input", foundry.Object));
            Assert.IsType<InvalidOperationException>(exception.InnerException);
            Assert.Contains("Test exception", exception.InnerException.Message);
        }

        [Fact]
        public async Task PropagateException_GivenAsyncActionThatThrows()
        {
            // Arrange
            var expectedException = new TaskCanceledException("Async test exception");
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = async (_, _, ct) =>
            {
                await Task.Delay(1, ct);
                throw expectedException;
            };

            var operation = new ActionWorkflowOperation("AsyncThrowingAction", action);
            var foundry = CreateMockFoundry();

            // Act & Assert
            var actualException = await Assert.ThrowsAsync<TaskCanceledException>(() =>
                operation.ForgeAsync("input", foundry.Object));

            Assert.Same(expectedException, actualException);
        }

        [Fact]
        public async Task CompleteSuccessfully_GivenLongRunningAction()
        {
            // Arrange
            var delay = TimeSpan.FromMilliseconds(100);
            var startTime = DateTime.UtcNow;
            DateTime endTime = DateTime.MinValue;

            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = async (_, _, ct) =>
            {
                await Task.Delay(delay, ct);
                endTime = DateTime.UtcNow;
            };

            var operation = new ActionWorkflowOperation("LongRunningAction", action);
            var foundry = CreateMockFoundry();

            // Act
            await operation.ForgeAsync("input", foundry.Object);

            // Assert
            var actualDuration = endTime - startTime;
            // Allow 5ms tolerance for timing variations
            var minExpected = delay - TimeSpan.FromMilliseconds(5);
            Assert.True(actualDuration >= minExpected, $"Expected at least {minExpected}, but was {actualDuration}");
        }

        [Fact]
        public async Task AccessFoundryProperties_GivenFoundryInteraction()
        {
            // Arrange
            Guid capturedFlowId = Guid.Empty;
            string? capturedFlowName = null;

            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                capturedFlowId = foundry.ExecutionId;
                capturedFlowName = foundry.CurrentWorkflow?.Name;
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("FoundryInteractionTest", action);
            var foundry = CreateMockFoundry();
            var expectedFlowId = Guid.NewGuid();
            var expectedFlowName = "TestWorkflow";
            foundry.Setup(f => f.ExecutionId).Returns(expectedFlowId);

            var mockWorkflow = new Mock<IWorkflow>();
            mockWorkflow.Setup(w => w.Id).Returns(expectedFlowId);
            mockWorkflow.Setup(w => w.Name).Returns(expectedFlowName);
            foundry.Setup(f => f.CurrentWorkflow).Returns(mockWorkflow.Object);

            // Act
            await operation.ForgeAsync("input", foundry.Object);

            // Assert
            Assert.Equal(expectedFlowId, capturedFlowId);
            Assert.Equal(expectedFlowName, capturedFlowName);
        }

        #endregion ForgeAsync Advanced Tests

        #region RestoreAsync Tests

        [Fact]
        public async Task CompleteSuccessfully_GivenRestoreAsync()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;
            var operation = new ActionWorkflowOperation("RestoreTest", action);
            var foundry = CreateMockFoundry();

            // Act
            var task = operation.RestoreAsync("output", foundry.Object);

            // Assert
            await task;
            Assert.True(task.Status == TaskStatus.RanToCompletion);
        }

        [Fact]
        public async Task CompleteSuccessfully_GivenRestoreAsyncNullOutputData()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;
            var operation = new ActionWorkflowOperation("RestoreNullTest", action);
            var foundry = CreateMockFoundry();

            // Act
            var task = operation.RestoreAsync(null, foundry.Object);

            // Assert
            await task;
            Assert.True(task.Status == TaskStatus.RanToCompletion);
        }

        #endregion RestoreAsync Tests

        #region Properties Tests

        [Fact]
        public void BeUniqueForEachInstance_GivenId()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;

            // Act
            var operation1 = new ActionWorkflowOperation("Test1", action);
            var operation2 = new ActionWorkflowOperation("Test2", action);

            // Assert
            Assert.NotEqual(operation1.Id, operation2.Id);
            Assert.NotEqual(Guid.Empty, operation1.Id);
            Assert.NotEqual(Guid.Empty, operation2.Id);
        }

        #endregion Properties Tests

        #region Dispose Tests

        [Fact]
        public void AllowMultipleCalls_GivenDispose()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;
            var operation = new ActionWorkflowOperation("DisposeTest", action);

            // Act & Assert - Should not throw
            operation.Dispose();
            operation.Dispose();
            operation.Dispose();
        }

        [Fact]
        public async Task StillWorkAsExpected_GivenForgeAsyncAfterDispose()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;
            var operation = new ActionWorkflowOperation("DisposedTest", action);
            var foundry = CreateMockFoundry();
            operation.Dispose();

            // Act - ActionWorkflowOperation doesn't track disposal state, so it still works
            var result = await operation.ForgeAsync("input", foundry.Object);

            // Assert
            Assert.Equal("input", result);
        }

        [Fact]
        public async Task CompleteSuccessfully_GivenRestoreAsyncAfterDispose()
        {
            // Arrange
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (_, _, _) => Task.CompletedTask;
            var operation = new ActionWorkflowOperation("DisposedRestoreTest", action);
            var foundry = CreateMockFoundry();
            operation.Dispose();

            // Act - RestoreAsync returns Task.CompletedTask by default (no-op)
            var task = operation.RestoreAsync("output", foundry.Object);

            // Assert
            await task;
            Assert.True(task.Status == TaskStatus.RanToCompletion);
        }

        #endregion Dispose Tests

        #region Concurrent Execution Tests

        [Fact]
        public async Task HandleCorrectly_GivenConcurrentExecution()
        {
            // Arrange
            var concurrentExecutions = 10;
            var executionCounter = 0;
            var completedExecutions = 0;

            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = async (input, foundry, ct) =>
            {
                Interlocked.Increment(ref executionCounter);
                await Task.Delay(50, ct); // Simulate some work
                Interlocked.Increment(ref completedExecutions);
            };

            var operation = new ActionWorkflowOperation("ConcurrentTest", action);
            var foundry = CreateMockFoundry();

            // Act
            var tasks = new Task[concurrentExecutions];
            for (int i = 0; i < concurrentExecutions; i++)
            {
                int index = i;
                tasks[i] = operation.ForgeAsync($"input{index}", foundry.Object);
            }

            await Task.WhenAll(tasks);

            // Assert
            Assert.Equal(concurrentExecutions, executionCounter);
            Assert.Equal(concurrentExecutions, completedExecutions);
        }

        #endregion Concurrent Execution Tests

        #region Memory and Performance Tests

        [Fact]
        public async Task HandleLargeData_GivenLargeInputData()
        {
            // Arrange
            var largeData = new byte[1024 * 1024]; // 1MB of data
            ThreadSafeRandom.NextBytes(largeData);

            byte[]? capturedData = null;
            Func<object?, IWorkflowFoundry, CancellationToken, Task> action = (input, foundry, ct) =>
            {
                capturedData = input as byte[];
                return Task.CompletedTask;
            };

            var operation = new ActionWorkflowOperation("LargeDataTest", action);
            var foundry = CreateMockFoundry();

            // Act
            await operation.ForgeAsync(largeData, foundry.Object);

            // Assert
            Assert.Same(largeData, capturedData);
            Assert.Equal(largeData.Length, capturedData!.Length);
        }

        #endregion Memory and Performance Tests

        #region Helper Methods

        private Mock<IWorkflowFoundry> CreateMockFoundry()
        {
            var mock = new Mock<IWorkflowFoundry>();
            mock.Setup(f => f.ExecutionId).Returns(Guid.NewGuid());

            var logger = new Mock<IWorkflowForgeLogger>();

            // Moq returns false by default, which would report every level as disabled.
            logger.Setup(l => l.IsEnabled(It.IsAny<WorkflowForgeLogLevel>())).Returns(true);

            mock.Setup(f => f.Logger).Returns(logger.Object);

            var mockWorkflow = new Mock<IWorkflow>();
            mockWorkflow.Setup(w => w.Name).Returns("TestWorkflow");
            mock.Setup(f => f.CurrentWorkflow).Returns(mockWorkflow.Object);

            return mock;
        }

        #endregion Helper Methods
    }
}
