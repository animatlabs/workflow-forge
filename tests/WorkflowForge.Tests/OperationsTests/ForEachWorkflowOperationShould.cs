using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.OperationsTests
{
    /// <summary>
    /// Comprehensive tests for ForEachWorkflowOperation covering different data strategies,
    /// concurrency controls, timeout scenarios, and error handling.
    /// </summary>
    public class ForEachWorkflowOperationShould
    {
        #region Constructor Tests

        [Fact]
        public void CreateOperation_GivenValidOperations()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };

            // Act
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.NotEqual(Guid.Empty, foreachOp.Id);
            Assert.Equal("ForEach[2]", foreachOp.Name);
        }

        [Fact]
        public void UseProvidedValues_GivenCustomNameAndId()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var customName = "CustomForEach";
            var customId = Guid.NewGuid();

            // Act
            var foreachOp = new ForEachWorkflowOperation(operations, name: customName, id: customId);

            // Assert
            Assert.Equal(customId, foreachOp.Id);
            Assert.Equal(customName, foreachOp.Name);
        }

        [Fact]
        public void ThrowArgumentNullException_GivenNullOperations()
        {
            // Act & Assert
            Assert.Throws<ArgumentNullException>(() => new ForEachWorkflowOperation(null!));
        }

        [Fact]
        public void ThrowArgumentException_GivenEmptyOperations()
        {
            // Arrange
            var operations = Array.Empty<IWorkflowOperation>();

            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ForEachWorkflowOperation(operations));
        }

        [Fact]
        public void ThrowArgumentException_GivenNullElementInOperations()
        {
            // Arrange
            var op = CreateMockOperation("Op1").Object;
            var operations = new IWorkflowOperation[] { op, null! };

            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ForEachWorkflowOperation(operations));
        }

        [Fact]
        public void ThrowArgumentOutOfRange_GivenNegativeTimeout()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };

            // Act & Assert
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ForEachWorkflowOperation(operations, timeout: TimeSpan.FromSeconds(-1)));
        }

        [Fact]
        public async Task TreatZeroTimeoutAsNoTimeout_GivenZeroTimeout()
        {
            // Arrange - TimeSpan.Zero means "no timeout", matching the sibling timeout middlewares
            var operations = new[] { CreateSlowMockOperation("Op1", TimeSpan.FromMilliseconds(200)).Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, timeout: TimeSpan.Zero);

            // Act
            var result = await foreachOp.ForgeAsync("input", foundry.Object);

            // Assert
            Assert.NotNull(result);
        }

        [Fact]
        public void ThrowArgumentException_GivenGeneratorYieldingNullElement()
        {
            // Arrange - a lazy generator that yields a null element; validation must run on the
            // materialized list so the null is still rejected
            var operations = EnumerateWithNullOnEveryPass();

            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ForEachWorkflowOperation(operations));
        }

        [Fact]
        public void EnumerateOperationsOnlyOnce_GivenLazyGenerator()
        {
            // Arrange - a generator whose second enumeration fails; validating and storing must
            // not enumerate it twice
            var operations = new EnumerateOnceSequence();

            // Act
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Assert
            Assert.Equal("ForEach[2]", foreachOp.Name);
        }

        private static IEnumerable<IWorkflowOperation> EnumerateWithNullOnEveryPass()
        {
            yield return CreateMockOperation("Op1").Object;
            yield return null!;
        }

        private sealed class EnumerateOnceSequence : IEnumerable<IWorkflowOperation>
        {
            private bool _enumerated;

            public IEnumerator<IWorkflowOperation> GetEnumerator()
            {
                if (_enumerated)
                    throw new InvalidOperationException("Sequence was enumerated twice.");

                _enumerated = true;
                yield return CreateMockOperation("Op1").Object;
                yield return CreateMockOperation("Op2").Object;
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        [Fact]
        public void ThrowArgumentException_GivenInvalidMaxConcurrency()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };

            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ForEachWorkflowOperation(operations, maxConcurrency: 0));
            Assert.Throws<ArgumentException>(() => new ForEachWorkflowOperation(operations, maxConcurrency: -1));
        }

        #endregion Constructor Tests

        #region ForgeAsync Tests

        [Fact]
        public async Task PassSameInputToAllOperations_GivenSharedInputStrategy()
        {
            // Arrange
            var inputData = "shared input";
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, dataStrategy: ForEachDataStrategy.SharedInput);

            // Act
            _ = await foreachOp.ForgeAsync(inputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.ForgeAsync(inputData, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.ForgeAsync(inputData, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DistributeInputData_GivenSplitInputStrategy()
        {
            // Arrange
            var inputData = new[] { "item1", "item2", "item3" };
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, dataStrategy: ForEachDataStrategy.SplitInput);

            // Act
            var result = await foreachOp.ForgeAsync(inputData, foundry.Object);

            // Assert - one item per operation; the surplus item has no operation and is dropped
            Mock.Get(operations[0]).Verify(op => op.ForgeAsync("item1", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.ForgeAsync("item2", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[0]).Verify(op => op.ForgeAsync("item3", It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Never);
            Mock.Get(operations[1]).Verify(op => op.ForgeAsync("item3", It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Never);

            var forEachResults = Assert.IsType<ForEachResults>(result);
            Assert.Equal(2, forEachResults.Results.Length);
            Assert.Equal(2, forEachResults.TotalResults);
        }

        [Fact]
        public async Task PassNullToAllOperations_GivenNoInputStrategy()
        {
            // Arrange
            var inputData = "some input";
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, dataStrategy: ForEachDataStrategy.NoInput);

            // Act
            var result = await foreachOp.ForgeAsync(inputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.ForgeAsync(null, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.ForgeAsync(null, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task LimitParallelExecution_GivenMaxConcurrency()
        {
            // Arrange
            var maxConcurrency = 3;
            var tracker = new PeakConcurrencyTracker();
            var barrier = new AsyncBarrier(maxConcurrency);
            var operations = Enumerable.Range(0, maxConcurrency)
                .Select(i => CreateBarrierMockOperation(barrier, tracker).Object)
                .ToArray();

            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, maxConcurrency: maxConcurrency);

            // Act
            await foreachOp.ForgeAsync("input", foundry.Object);

            // Assert - peak observed concurrency must never exceed the constructor limit,
            // and every operation must have run. Wall-clock duration is deliberately not
            // asserted because it is flaky on loaded CI runners.
            Assert.True(tracker.Peak <= maxConcurrency,
                $"Peak concurrency {tracker.Peak} should not exceed maxConcurrency {maxConcurrency}");
            Assert.True(tracker.Peak > 1,
                $"Peak concurrency {tracker.Peak} should show operations actually ran in parallel");
            foreach (var op in operations)
            {
                Mock.Get(op).Verify(o => o.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Fact]
        public async Task CompleteWithoutTimeout_GivenTimeout()
        {
            // Arrange
            var operations = new[] { CreateSlowMockOperation("Op1", TimeSpan.FromMilliseconds(50)).Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, timeout: TimeSpan.FromSeconds(2));

            // Act - Should complete successfully since timeout is longer than operation duration
            var result = await foreachOp.ForgeAsync("input", foundry.Object);

            // Assert
            Assert.NotNull(result);
        }

        [Fact]
        public async Task ThrowTimeoutException_GivenTimeout()
        {
            // Arrange - the operation's own timeout surfaces as TimeoutException (not
            // OperationCanceledException), so the smith treats it as a failure, not caller cancellation
            var operations = new[] { CreateSlowMockOperation("Op1", TimeSpan.FromSeconds(10)).Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, timeout: TimeSpan.FromMilliseconds(500));

            // Act & Assert
            await Assert.ThrowsAsync<TimeoutException>(() =>
                foreachOp.ForgeAsync("input", foundry.Object));
        }

        [Fact]
        public async Task ReturnForEachResults_GivenCombinedResults()
        {
            // Arrange
            var operations = new[]
            {
                CreateMockOperationWithResult("Op1", "result1").Object,
                CreateMockOperationWithResult("Op2", "result2").Object
            };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act
            var result = await foreachOp.ForgeAsync("input", foundry.Object);

            // Assert
            Assert.IsType<ForEachResults>(result);
            var forEachResults = (ForEachResults)result!;
            Assert.Equal(2, forEachResults.Results.Length);
            Assert.Contains("result1", forEachResults.Results);
            Assert.Contains("result2", forEachResults.Results);
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullFoundry()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                foreachOp.ForgeAsync("input", null!));
        }

        [Fact]
        public async Task CompleteIfNotCancelled_GivenCancellationToken()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            using var cts = new CancellationTokenSource();
            // Don't cancel the token

            // Act
            var result = await foreachOp.ForgeAsync("input", foundry.Object, cts.Token);

            // Assert
            Assert.NotNull(result);
        }

        [Fact]
        public async Task EnforceConstructorMaxConcurrency_GivenThrottledExecution()
        {
            // Arrange - concurrency is controlled solely by the constructor's maxConcurrency;
            // the foundry exposes no framework-level MaxConcurrentOperations limit.
            var maxConcurrency = 2;
            var tracker = new PeakConcurrencyTracker();
            var barrier = new AsyncBarrier(maxConcurrency);
            var operations = Enumerable.Range(0, maxConcurrency)
                .Select(i => CreateBarrierMockOperation(barrier, tracker).Object)
                .ToArray();
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, maxConcurrency: maxConcurrency);

            // Act
            await foreachOp.ForgeAsync("input", foundry.Object);

            // Assert - peak observed concurrency equals the constructor limit and every operation ran once
            Assert.True(tracker.Peak <= maxConcurrency,
                $"Peak concurrency {tracker.Peak} should not exceed maxConcurrency {maxConcurrency}");
            Assert.True(tracker.Peak > 1,
                $"Peak concurrency {tracker.Peak} should show operations actually ran in parallel");
            foreach (var op in operations)
            {
                Mock.Get(op).Verify(o => o.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        #endregion ForgeAsync Tests

        #region RestoreAsync Tests

        [Fact]
        public async Task AggregateEveryChildRestoreFailure_GivenMultipleFailingRestores()
        {
            var first = CreateMockOperation("FailingRestore1");
            first.Setup(op => op.RestoreAsync(It.IsAny<object?>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("restore-1"));
            var second = CreateMockOperation("FailingRestore2");
            second.Setup(op => op.RestoreAsync(It.IsAny<object?>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("restore-2"));
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(new[] { first.Object, second.Object });

            var ex = await Assert.ThrowsAsync<AggregateException>(() =>
                foreachOp.RestoreAsync(new ForEachResults { Results = new object?[] { "r1", "r2" } }, foundry.Object));

            var messages = ex.Flatten().InnerExceptions.Select(e => e.Message).ToArray();
            Assert.Equal(2, messages.Length);
            Assert.Contains("restore-1", messages);
            Assert.Contains("restore-2", messages);
        }


        [Fact]
        public async Task CallRestoreOnAllOperations_GivenValidOperations()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            var outputData = new ForEachResults { Results = new object?[] { "result1", "result2" } };

            // Act
            await foreachOp.RestoreAsync(outputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync("result1", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync("result2", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task LimitParallelRestoration_GivenMaxConcurrency()
        {
            // Arrange
            var operationCount = 6;
            var maxConcurrency = 2;
            var tracker = new PeakConcurrencyTracker();
            var operations = Enumerable.Range(0, operationCount)
                .Select(i => CreateCountingSlowMockOperation(TimeSpan.FromMilliseconds(100), tracker).Object)
                .ToArray();
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations, maxConcurrency: maxConcurrency);
            var outputData = new ForEachResults { Results = Enumerable.Range(0, operationCount).Cast<object?>().ToArray() };

            // Act
            await foreachOp.RestoreAsync(outputData, foundry.Object);

            // Assert - peak observed restore concurrency must respect the constructor limit
            Assert.True(tracker.Peak <= maxConcurrency,
                $"Peak concurrency {tracker.Peak} should not exceed maxConcurrency {maxConcurrency}");
            Assert.True(tracker.Peak > 1,
                $"Peak concurrency {tracker.Peak} should show restorations actually ran in parallel");
        }

        [Fact]
        public async Task RestoreNullForOperationsWithoutResults_GivenShortResults()
        {
            // Arrange - fewer results than operations: trailing operations restore with null
            var operations = new[]
            {
                CreateMockOperation("Op1").Object,
                CreateMockOperation("Op2").Object,
                CreateMockOperation("Op3").Object
            };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            var outputData = new ForEachResults { Results = new object?[] { "result1", "result2" } };

            // Act
            await foreachOp.RestoreAsync(outputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync("result1", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync("result2", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[2]).Verify(op => op.RestoreAsync(null, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task IgnoreSurplusResults_GivenLongResults()
        {
            // Arrange - more results than operations: surplus results are not restored to anyone
            var operations = new[]
            {
                CreateMockOperation("Op1").Object,
                CreateMockOperation("Op2").Object
            };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            var outputData = new ForEachResults { Results = new object?[] { "result1", "result2", "result3", "result4" } };

            // Act
            await foreachOp.RestoreAsync(outputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync("result1", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync("result2", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync(It.Is<object?>(r => r != null && r.ToString()!.StartsWith("result3")), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Never);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync(It.Is<object?>(r => r != null && r.ToString()!.StartsWith("result3")), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RestoreByIndex_GivenPlainObjectArrayOutput()
        {
            // Arrange - a raw object[] output is restored by index just like ForEachResults
            var operations = new[]
            {
                CreateMockOperation("Op1").Object,
                CreateMockOperation("Op2").Object
            };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            var outputData = new object?[] { "result1", "result2" };

            // Act
            await foreachOp.RestoreAsync(outputData, foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync("result1", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync("result2", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RestoreSingleValueToFirstOperation_GivenNonCollectionOutput()
        {
            // Arrange - a non-collection output is treated as a single-element result set
            var operations = new[]
            {
                CreateMockOperation("Op1").Object,
                CreateMockOperation("Op2").Object
            };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act
            await foreachOp.RestoreAsync("solo", foundry.Object);

            // Assert
            Mock.Get(operations[0]).Verify(op => op.RestoreAsync("solo", foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.RestoreAsync(null, foundry.Object, It.IsAny<CancellationToken>()), Times.Once);
        }

        #endregion RestoreAsync Tests

        #region Static Factory Method Tests

        [Fact]
        public void CreateOperationWithSharedInputStrategy_GivenSharedInput()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };

            // Act
            var foreachOp = ForEachWorkflowOperation.CreateSharedInput(operations);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.Equal("ForEach[1]", foreachOp.Name);
        }

        [Fact]
        public void CreateOperationWithSplitInputStrategy_GivenSplitInput()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };

            // Act
            var foreachOp = ForEachWorkflowOperation.CreateSplitInput(operations);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.Equal("ForEach[1]", foreachOp.Name);
        }

        [Fact]
        public void CreateOperationWithNoInputStrategy_GivenNoInput()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };

            // Act
            var foreachOp = ForEachWorkflowOperation.CreateNoInput(operations);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.Equal("ForEach[1]", foreachOp.Name);
        }

        [Fact]
        public void CreateOperationFromArray_GivenParams()
        {
            // Arrange
            var op1 = CreateMockOperation("Op1").Object;
            var op2 = CreateMockOperation("Op2").Object;

            // Act
            var foreachOp = ForEachWorkflowOperation.Create(op1, op2);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.Equal("ForEach[2]", foreachOp.Name);
        }

        [Fact]
        public void CreateOperationWithMaxConcurrency_GivenThrottling()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var maxConcurrency = 1;

            // Act
            var foreachOp = ForEachWorkflowOperation.CreateWithThrottling(operations, maxConcurrency);

            // Assert
            Assert.NotNull(foreachOp);
            Assert.Equal("ForEach[2]", foreachOp.Name);
        }

        #endregion Static Factory Method Tests

        #region Dispose Tests

        [Fact]
        public void DisposeAllChildOperations_GivenDispose()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object, CreateMockOperation("Op2").Object };
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act
            foreachOp.Dispose();

            // Assert
            Mock.Get(operations[0]).Verify(op => op.Dispose(), Times.Once);
            Mock.Get(operations[1]).Verify(op => op.Dispose(), Times.Once);
        }

        [Fact]
        public async Task ThrowObjectDisposedException_GivenForgeAsyncAfterDispose()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            foreachOp.Dispose();

            // Act & Assert
            await Assert.ThrowsAsync<ObjectDisposedException>(() =>
                foreachOp.ForgeAsync("input", foundry.Object));
        }

        [Fact]
        public async Task ThrowObjectDisposedException_GivenRestoreAsyncAfterDispose()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);
            foreachOp.Dispose();

            // Act & Assert
            await Assert.ThrowsAsync<ObjectDisposedException>(() =>
                foreachOp.RestoreAsync(null, foundry.Object));
        }

        [Fact]
        public void HandleGracefully_GivenDisposeCalledMultipleTimes()
        {
            // Arrange
            var operations = new[] { CreateMockOperation("Op1").Object };
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act & Assert - Should not throw
            var ex = Record.Exception(() =>
            {
                foreachOp.Dispose();
                foreachOp.Dispose();
            });
            Assert.Null(ex);
        }

        [Fact]
        public void SwallowException_GivenChildOperationThrowsOnDispose()
        {
            // Arrange - one operation throws during Dispose
            var op1 = CreateMockOperation("Op1");
            op1.Setup(o => o.Dispose()).Throws(new InvalidOperationException("Dispose failed"));
            var op2 = CreateMockOperation("Op2").Object;
            var foreachOp = new ForEachWorkflowOperation(new[] { op1.Object, op2 });

            // Act - should not throw; exceptions during child Dispose are swallowed
            var ex = Record.Exception(() => foreachOp.Dispose());

            // Assert
            Assert.Null(ex);
            Mock.Get(op2).Verify(o => o.Dispose(), Times.Once);
        }

        #endregion Dispose Tests

        #region Edge Cases and Error Handling

        [Fact]
        public async Task WrapSingleChildFailure_GivenOperationThatThrows()
        {
            // Arrange - child failures are wrapped in a WorkflowOperationException carrying
            // the ForEach operation's context; the original exception becomes the inner exception
            var failingOp = CreateMockOperation("FailingOp");
            failingOp.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Operation failed"));

            var operations = new[] { failingOp.Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act & Assert
            var ex = await Assert.ThrowsAsync<WorkflowOperationException>(() =>
                foreachOp.ForgeAsync("input", foundry.Object));

            Assert.Equal(foreachOp.Name, ex.OperationName);
            var inner = Assert.IsType<InvalidOperationException>(ex.InnerException);
            Assert.Equal("Operation failed", inner.Message);
        }

        [Fact]
        public async Task AggregateMultipleChildFailures_GivenSeveralOperationsThrow()
        {
            // Arrange - every child failure is observed and surfaced together as an
            // AggregateException inner exception, not just the first one Task.WhenAll rethrows
            var failingOp1 = CreateMockOperation("FailingOp1");
            failingOp1.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Failure 1"));
            var failingOp2 = CreateMockOperation("FailingOp2");
            failingOp2.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ArgumentException("Failure 2"));

            var operations = new[] { failingOp1.Object, failingOp2.Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act & Assert
            var ex = await Assert.ThrowsAsync<WorkflowOperationException>(() =>
                foreachOp.ForgeAsync("input", foundry.Object));

            var aggregate = Assert.IsType<AggregateException>(ex.InnerException);
            Assert.Equal(2, aggregate.InnerExceptions.Count);
            Assert.Contains(aggregate.InnerExceptions, e => e.Message == "Failure 1");
            Assert.Contains(aggregate.InnerExceptions, e => e.Message == "Failure 2");
        }

        [Fact]
        public async Task PropagateCancellationUnwrapped_GivenChildOperationCanceled()
        {
            // Arrange - cancellation is control flow and must not be wrapped
            var cancelingOp = CreateMockOperation("CancelingOp");
            cancelingOp.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException("Canceled"));

            var operations = new[] { cancelingOp.Object };
            var foundry = CreateMockFoundry();
            var foreachOp = new ForEachWorkflowOperation(operations);

            // Act & Assert
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                foreachOp.ForgeAsync("input", foundry.Object));
        }

        #endregion Edge Cases and Error Handling

        #region Timeout Compensation Tests

        [Fact]
        public async Task CompensatePriorOperation_GivenForEachTimeoutFires()
        {
            // Arrange - a ForEach-internal timeout must reach the smith as a failure
            // (TimeoutException), not as caller cancellation, so saga compensation runs
            using var smith = WorkflowForge.CreateSmith();

            var compensationRan = false;
            var workflow = WorkflowForge.CreateWorkflow("ForEachTimeoutCompensation")
                .AddOperation(new TrackingOperation("Step1", onRestore: () => compensationRan = true))
                .AddOperation(ForEachWorkflowOperation.CreateSharedInput(
                    new IWorkflowOperation[]
                    {
                        new DelegateWorkflowOperation("Hang", async (_, _, ct) =>
                        {
                            await Task.Delay(Timeout.Infinite, ct);
                            return null;
                        })
                    },
                    timeout: TimeSpan.FromMilliseconds(200)))
                .Build();

            // Act & Assert
            await Assert.ThrowsAsync<TimeoutException>(() => smith.ForgeAsync(workflow));

            Assert.True(compensationRan);
        }

        private sealed class TrackingOperation : WorkflowOperationBase
        {
            private readonly Action _onRestore;

            public TrackingOperation(string name, Action onRestore)
            {
                Name = name;
                _onRestore = onRestore;
            }

            public override string Name { get; }

            protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                return Task.FromResult<object?>(null);
            }

            public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                _onRestore();
                return Task.CompletedTask;
            }
        }

        #endregion Timeout Compensation Tests

        #region Helper Methods

        private static Mock<IWorkflowOperation> CreateMockOperation(string name)
        {
            var mock = new Mock<IWorkflowOperation>();
            mock.Setup(op => op.Id).Returns(Guid.NewGuid());
            mock.Setup(op => op.Name).Returns(name);
            mock.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((object?)null);
            mock.Setup(op => op.RestoreAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            return mock;
        }

        private Mock<IWorkflowOperation> CreateMockOperationWithResult(string name, object result)
        {
            var mock = CreateMockOperation(name);
            mock.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(result);
            return mock;
        }

        private Mock<IWorkflowOperation> CreateSlowMockOperation(string name, TimeSpan delay)
        {
            var mock = CreateMockOperation(name);
            mock.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(async (object input, IWorkflowFoundry foundry, CancellationToken ct) =>
                {
                    await Task.Delay(delay, ct);
                    return (object?)null;
                });
            mock.Setup(op => op.RestoreAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(async (object output, IWorkflowFoundry foundry, CancellationToken ct) =>
                {
                    await Task.Delay(delay, ct);
                });
            return mock;
        }

        private Mock<IWorkflowOperation> CreateBarrierMockOperation(AsyncBarrier barrier, PeakConcurrencyTracker tracker)
        {
            var mock = CreateMockOperation($"BarrierOp{Guid.NewGuid():N}");
            mock.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(async (object input, IWorkflowFoundry foundry, CancellationToken ct) =>
                {
                    tracker.OnEnter();
                    try
                    {
                        // Every participant must arrive before any can leave. If the throttle
                        // serialized execution, the barrier times out and fails the test.
                        await barrier.SignalAndWaitAsync(ct);
                    }
                    finally
                    {
                        tracker.OnExit();
                    }

                    return (object?)null;
                });
            return mock;
        }

        private sealed class AsyncBarrier
        {
            private readonly int _participants;
            private readonly TaskCompletionSource<bool> _allArrived =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _arrived;

            public AsyncBarrier(int participants) => _participants = participants;

            public async Task SignalAndWaitAsync(CancellationToken cancellationToken)
            {
                if (Interlocked.Increment(ref _arrived) >= _participants)
                {
                    _allArrived.TrySetResult(true);
                }

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var delay = Task.Delay(Timeout.InfiniteTimeSpan, timeout.Token);
                var completed = await Task.WhenAny(_allArrived.Task, delay).ConfigureAwait(false);
                if (completed != _allArrived.Task)
                {
                    throw new TimeoutException("Concurrent children did not reach the barrier.");
                }
            }
        }

        private Mock<IWorkflowOperation> CreateCountingSlowMockOperation(TimeSpan delay, PeakConcurrencyTracker tracker)
        {
            var mock = CreateMockOperation($"CountingOp{Guid.NewGuid():N}");
            mock.Setup(op => op.ForgeAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(async (object input, IWorkflowFoundry foundry, CancellationToken ct) =>
                {
                    tracker.OnEnter();
                    try
                    {
                        await Task.Delay(delay, ct);
                    }
                    finally
                    {
                        tracker.OnExit();
                    }

                    return (object?)null;
                });
            mock.Setup(op => op.RestoreAsync(It.IsAny<object>(), It.IsAny<IWorkflowFoundry>(), It.IsAny<CancellationToken>()))
                .Returns(async (object output, IWorkflowFoundry foundry, CancellationToken ct) =>
                {
                    tracker.OnEnter();
                    try
                    {
                        await Task.Delay(delay, ct);
                    }
                    finally
                    {
                        tracker.OnExit();
                    }
                });
            return mock;
        }

        private Mock<IWorkflowFoundry> CreateMockFoundry()
        {
            var mock = new Mock<IWorkflowFoundry>();
            mock.Setup(f => f.ExecutionId).Returns(Guid.NewGuid());

            var mockWorkflow = new Mock<IWorkflow>();
            mockWorkflow.Setup(w => w.Name).Returns("TestWorkflow");
            mock.Setup(f => f.CurrentWorkflow).Returns(mockWorkflow.Object);

            mock.Setup(f => f.Logger).Returns(Mock.Of<IWorkflowForgeLogger>());

            var properties = new ConcurrentDictionary<string, object?>();
            mock.Setup(f => f.Properties).Returns(properties);

            return mock;
        }

        #endregion Helper Methods
    }

    /// <summary>
    /// Tracks the peak number of concurrently executing operation bodies so tests can
    /// assert throttling behavior without relying on wall-clock timing.
    /// </summary>
    internal sealed class PeakConcurrencyTracker
    {
        private int _current;
        private int _peak;

        public int Peak => Volatile.Read(ref _peak);

        public void OnEnter()
        {
            var now = Interlocked.Increment(ref _current);
            var seen = Volatile.Read(ref _peak);
            while (now > seen && Interlocked.CompareExchange(ref _peak, now, seen) != seen)
            {
                seen = Volatile.Read(ref _peak);
            }
        }

        public void OnExit() => Interlocked.Decrement(ref _current);
    }
}
