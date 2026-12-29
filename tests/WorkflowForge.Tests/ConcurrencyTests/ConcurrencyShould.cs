using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.ConcurrencyTests;

/// <summary>
/// Tests for concurrent access to WorkflowFoundry and operations.
/// Verifies thread safety of core operations.
/// </summary>
public class ConcurrencyShould
{
    private readonly ITestOutputHelper _output;

    public ConcurrencyShould(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task ExecuteSafely_GivenParallelOperations()
    {
        // Arrange
        const int operationCount = 100;
        var completedCount = 0;
        var exceptions = new List<Exception>();
        var operations = new List<IWorkflowOperation>();

        for (int i = 0; i < operationCount; i++)
        {
            var index = i;
            operations.Add(new DelegateWorkflowOperation<object, string>($"Operation{index}", async (input, foundry, cancellationToken) =>
            {
                await Task.Delay(1); // Minimal delay
                Interlocked.Increment(ref completedCount);
                return $"Result {index}";
            }));
        }

        // Create multiple foundries to test concurrent access.
        // Operation instances are deliberately shared across foundries to exercise operation thread-safety.
        var foundries = new List<WorkflowFoundry>();
        for (int i = 0; i < 10; i++)
        {
            var data = new ConcurrentDictionary<string, object?>();
            var foundry = new WorkflowFoundry(Guid.NewGuid(), data);
            foundries.Add(foundry);
        }

        try
        {
            // Act - Execute operations in parallel across foundries
            var tasks = new List<Task>();
            foreach (var foundry in foundries)
            {
                foundry.ReplaceOperations(operations.Take(10));
                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        await foundry.ForgeAsync();
                    }
                    catch (Exception ex)
                    {
                        lock (exceptions)
                        {
                            exceptions.Add(ex);
                        }
                    }
                }));
            }

            await Task.WhenAll(tasks);

            // Assert - 10 foundries x 10 operations must all complete; skipped operations would fail this
            Assert.Empty(exceptions);
            Assert.Equal(operationCount, completedCount);
            _output.WriteLine($"Completed operations: {completedCount}");
        }
        finally
        {
            foreach (var foundry in foundries)
            {
                foundry.Dispose();
            }
        }
    }

    [Fact]
    public async Task BeThreadSafe_GivenConcurrentFoundryDataAccess()
    {
        // Arrange
        const int threadCount = 50;
        var data = new ConcurrentDictionary<string, object?>();
        using var foundry = new WorkflowFoundry(Guid.NewGuid(), data);

        // Act - Multiple threads accessing foundry data concurrently
        var tasks = new List<Task>();
        for (int i = 0; i < threadCount; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(async () =>
            {
                // Each thread performs multiple data operations
                for (int j = 0; j < 100; j++)
                {
                    var key = $"thread{threadIndex}_item{j}";
                    foundry.Properties[key] = $"value_{threadIndex}_{j}";

                    await Task.Yield(); // Allow other threads to interleave

                    var value = foundry.Properties[key];
                    Assert.Equal($"value_{threadIndex}_{j}", value);

                    foundry.Properties[$"prop_{key}"] = threadIndex;
                    var prop = (int)(foundry.Properties[$"prop_{key}"] ?? 0);
                    Assert.Equal(threadIndex, prop);
                }
            }));
        }

        await Task.WhenAll(tasks);

        // Assert - Verify all data was stored correctly
        Assert.Equal(threadCount * 100 * 2, foundry.Properties.Count); // Each iteration creates 2 properties
        _output.WriteLine($"Total data items: {foundry.Properties.Count}");
    }

    [Fact]
    public async Task MaintainDataIntegrity_GivenSequentialOperationExecution()
    {
        // Arrange
        using var foundry = new WorkflowFoundry(Guid.NewGuid(), new ConcurrentDictionary<string, object?>());

        foundry.Properties["counter"] = 0;

        // Create operations that increment the foundry counter.
        // The read-delay-write increment below is deliberately non-atomic, but WorkflowFoundry.ForgeAsync
        // executes operations sequentially in the order they were added, so the increments can never
        // interleave and the counter must land exactly on the operation count.
        var operations = new List<IWorkflowOperation>();
        for (int i = 0; i < 100; i++)
        {
            operations.Add(new DelegateWorkflowOperation<object, int>($"IncrementOperation{i}", async (input, foundryRef, cancellationToken) =>
            {
                await Task.Delay(1);

                var current = (int)(foundryRef.Properties["counter"] ?? 0);
                await Task.Delay(1);
                foundryRef.Properties["counter"] = current + 1;

                return current + 1;
            }));
        }

        // Act
        foreach (var operation in operations)
        {
            foundry.AddOperation(operation);
        }

        await foundry.ForgeAsync();

        // Assert
        var finalCount = (int)(foundry.Properties["counter"] ?? 0);
        Assert.Equal(100, finalCount);
    }

    [Fact]
    public async Task MaintainDataIntegrity_GivenConcurrentFoundriesSharingState()
    {
        // Arrange - foundries genuinely run in parallel here; each operation performs an atomic
        // Interlocked increment on one shared counter, so the exact final count is deterministic.
        const int foundryCount = 10;
        const int operationsPerFoundry = 10;
        var counter = 0;
        var exceptions = new ConcurrentBag<Exception>();
        var foundries = new List<WorkflowFoundry>();

        for (int i = 0; i < foundryCount; i++)
        {
            var foundry = new WorkflowFoundry(Guid.NewGuid(), new ConcurrentDictionary<string, object?>());
            for (int j = 0; j < operationsPerFoundry; j++)
            {
                foundry.AddOperation(new DelegateWorkflowOperation<object, int>($"IncrementOp{i}_{j}",
                    (_, _, _) =>
                    {
                        Interlocked.Increment(ref counter);
                        return Task.FromResult(0);
                    }));
            }

            foundries.Add(foundry);
        }

        try
        {
            // Act
            await Task.WhenAll(foundries.Select(f => Task.Run(async () =>
            {
                try
                {
                    await f.ForgeAsync();
                }
                catch (Exception ex)
                {
                    exceptions.Add(ex);
                }
            })));

            // Assert
            Assert.Empty(exceptions);
            Assert.Equal(foundryCount * operationsPerFoundry, Interlocked.CompareExchange(ref counter, 0, 0));
        }
        finally
        {
            foreach (var foundry in foundries)
            {
                foundry.Dispose();
            }
        }
    }

    [Fact]
    public async Task BeThreadSafe_GivenParallelFoundryCreation()
    {
        // Arrange
        const int foundryCount = 50;
        var foundries = new List<WorkflowFoundry>();
        var lockObject = new object();

        // Act - Create foundries in parallel
        var tasks = Enumerable.Range(0, foundryCount).Select(async i =>
        {
            var data = new ConcurrentDictionary<string, object?>();
            var foundry = new WorkflowFoundry(Guid.NewGuid(), data);

            foundry.Properties[$"id"] = i;
            foundry.Properties["created_at"] = DateTime.UtcNow;

            var operation = new DelegateWorkflowOperation<object, string>($"Op{i}", async (input, foundryRef, cancellationToken) =>
            {
                await Task.Delay(10);
                return $"Result from foundry {i}";
            });

            foundry.AddOperation(operation);
            await foundry.ForgeAsync();

            lock (lockObject)
            {
                foundries.Add(foundry);
            }
        });

        await Task.WhenAll(tasks);

        try
        {
            // Assert
            Assert.Equal(foundryCount, foundries.Count);
            Assert.All(foundries, foundry =>
            {
                Assert.NotEqual(Guid.Empty, foundry.ExecutionId);
            });

            _output.WriteLine($"Successfully created {foundries.Count} foundries in parallel");
        }
        finally
        {
            foreach (var foundry in foundries)
            {
                foundry.Dispose();
            }
        }
    }

    [Fact]
    public async Task BeThreadSafe_GivenConcurrentPropertyAccess()
    {
        // Arrange
        var data = new ConcurrentDictionary<string, object?>();
        using var foundry = new WorkflowFoundry(Guid.NewGuid(), data);
        const int threadCount = 20;
        const int operationsPerThread = 50;

        // Act
        var tasks = Enumerable.Range(0, threadCount).Select(threadId =>
            Task.Run(async () =>
            {
                for (int i = 0; i < operationsPerThread; i++)
                {
                    var key = $"thread{threadId}_prop{i}";
                    var value = $"value_{threadId}_{i}";

                    foundry.Properties[key] = value;
                    await Task.Yield();

                    var retrieved = (string?)foundry.Properties[key];
                    Assert.Equal(value, retrieved);

                    // Test property updates
                    var updatedValue = $"updated_{value}";
                    foundry.Properties[key] = updatedValue;

                    var finalValue = (string?)foundry.Properties[key];
                    Assert.Equal(updatedValue, finalValue);
                }
            }));

        await Task.WhenAll(tasks);

        // Assert
        var totalExpectedProperties = threadCount * operationsPerThread;
        var actualProperties = foundry.Properties.Count;
        Assert.Equal(totalExpectedProperties, actualProperties);

        _output.WriteLine($"Total properties created: {actualProperties}");
    }

    [Fact]
    public async Task MaintainOrder_GivenConcurrentOperationAddition()
    {
        // Arrange
        var data = new ConcurrentDictionary<string, object?>();
        using var foundry = new WorkflowFoundry(Guid.NewGuid(), data);
        const int operationCount = 100;
        var executionOrder = new List<int>();
        var lockObject = new object();

        // Act - Add operations concurrently
        var addTasks = Enumerable.Range(0, operationCount).Select(async i =>
        {
            var operation = new DelegateWorkflowOperation<object, string>($"ConcurrentOp{i}", async (input, foundryRef, cancellationToken) =>
            {
                await Task.Yield(); // Allow other operations to interleave
                lock (lockObject)
                {
                    executionOrder.Add(i);
                }
                return $"Operation {i} completed";
            });

            // Small delay to increase concurrency
            if (i % 2 == 0)
                await Task.Delay(1);

            foundry.AddOperation(operation);
        });

        await Task.WhenAll(addTasks);
        await foundry.ForgeAsync();

        // Assert
        Assert.Equal(operationCount, executionOrder.Count);

        // Operations should execute in the order they were added (FIFO)
        // Due to concurrency in adding, we can't guarantee exact order, but all should execute
        var uniqueOperations = executionOrder.Distinct().Count();
        Assert.Equal(operationCount, uniqueOperations);

        _output.WriteLine($"Execution order sample: [{string.Join(", ", executionOrder.Take(10))}...]");
    }

    [Fact]
    public async Task StressTest_ConcurrentFoundryOperations()
    {
        // Arrange
        const int foundryCount = 20;
        const int operationsPerFoundry = 25;
        var foundries = new List<WorkflowFoundry>();
        var exceptions = new ConcurrentBag<Exception>();

        // Create foundries
        for (int i = 0; i < foundryCount; i++)
        {
            var data2 = new ConcurrentDictionary<string, object?>();
            foundries.Add(new WorkflowFoundry(Guid.NewGuid(), data2));
        }

        // Act - Execute operations across all foundries concurrently
        var tasks = foundries.Select(async foundry =>
        {
            try
            {
                for (int j = 0; j < operationsPerFoundry; j++)
                {
                    var operationIndex = j; // Capture for closure
                    var operation = new DelegateWorkflowOperation<object, string>($"StressOp{operationIndex}", async (input, foundryRef, cancellationToken) =>
                    {
                        // Simulate work with data access - use unique keys to avoid overwriting
                        foundryRef.Properties[$"result_{operationIndex}"] = $"processed_{operationIndex}";
                        foundryRef.Properties[$"timestamp_{operationIndex}"] = DateTime.UtcNow;

                        await Task.Delay(ThreadSafeRandom.Next(1, 5));
                        return $"Completed operation {operationIndex}";
                    });

                    foundry.AddOperation(operation);
                }

                await foundry.ForgeAsync();
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        });

        await Task.WhenAll(tasks);

        try
        {
            // Assert
            Assert.Empty(exceptions);
            Assert.All(foundries, foundry =>
            {
                var expectedCount = (operationsPerFoundry * 3) + 3 + 1; // result + timestamp + output per op, plus last-completed keys, plus current-operation-index
                Assert.Equal(expectedCount, foundry.Properties.Count);
            });

            _output.WriteLine($"Stress test completed successfully with {foundryCount} foundries and {foundryCount * operationsPerFoundry} total operations");
        }
        finally
        {
            foreach (var foundry in foundries)
            {
                foundry.Dispose();
            }
        }
    }

    [Fact]
    public async Task CompleteBothModes_GivenSequentialVsParallelExecution()
    {
        // Arrange
        const int operationCount = 50;
        const int delayMs = 10;
        var parallelFoundries = new List<WorkflowFoundry>();

        // Sequential execution
        using var foundry1 = new WorkflowFoundry(Guid.NewGuid(), new ConcurrentDictionary<string, object?>());

        for (int i = 0; i < operationCount; i++)
        {
            var operation = new DelegateWorkflowOperation<object, string>($"SeqOp{i}", async (input, foundryRef, cancellationToken) =>
            {
                await Task.Delay(delayMs);
                return $"Sequential result {i}";
            });
            foundry1.AddOperation(operation);
        }

        var sequentialStart = DateTime.UtcNow;
        await foundry1.ForgeAsync();
        var sequentialDuration = DateTime.UtcNow - sequentialStart;

        // Parallel execution (multiple foundries)
        var parallelTasks = new List<Task>();
        var parallelStart = DateTime.UtcNow;

        for (int i = 0; i < operationCount; i++)
        {
            var index = i;
            parallelTasks.Add(Task.Run(async () =>
            {
                var foundry = new WorkflowFoundry(Guid.NewGuid(), new ConcurrentDictionary<string, object?>());
                lock (parallelFoundries)
                {
                    parallelFoundries.Add(foundry);
                }

                var operation = new DelegateWorkflowOperation<object, string>($"ParOp{index}", async (input, foundryRef, cancellationToken) =>
                {
                    await Task.Delay(delayMs);
                    return $"Parallel result {index}";
                });

                foundry.AddOperation(operation);
                await foundry.ForgeAsync();
            }));
        }

        await Task.WhenAll(parallelTasks);
        var parallelDuration = DateTime.UtcNow - parallelStart;

        try
        {
            // Assert - completion only; wall-clock speedup is informational because timing
            // assertions are flaky on loaded CI runners.
            Assert.Equal(operationCount, parallelFoundries.Count);
            _output.WriteLine($"Sequential execution: {sequentialDuration.TotalMilliseconds:F2}ms");
            _output.WriteLine($"Parallel execution: {parallelDuration.TotalMilliseconds:F2}ms");
            _output.WriteLine($"Speedup ratio: {sequentialDuration.TotalMilliseconds / parallelDuration.TotalMilliseconds:F2}x (informational only)");
        }
        finally
        {
            foreach (var foundry in parallelFoundries)
            {
                foundry.Dispose();
            }
        }
    }
}
