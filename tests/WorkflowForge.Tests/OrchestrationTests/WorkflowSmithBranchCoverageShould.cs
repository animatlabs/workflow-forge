using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Loggers;
using WorkflowForge.Options;

namespace WorkflowForge.Tests.OrchestrationTests
{
    public class WorkflowSmithBranchCoverageShould : IDisposable
    {
        private readonly string _uniqueTestId;

        public WorkflowSmithBranchCoverageShould()
        {
            _uniqueTestId = $"{DateTime.UtcNow.Ticks}_{Guid.NewGuid():N}";
        }

        public void Dispose()
        { }

        [Fact]
        public async Task CompleteSuccessfully_GivenConcurrentDictionaryData()
        {
            using var smith = WorkflowForge.CreateSmith();
            var data = new ConcurrentDictionary<string, object?>();
            data["InputKey"] = "InputValue";

            var capturedValue = string.Empty;
            var workflow = WorkflowForge.CreateWorkflow($"DataOverload-{_uniqueTestId}")
                .AddOperation("ReadData", (foundry, ct) =>
                {
                    if (foundry.Properties.TryGetValue("InputKey", out var val))
                        capturedValue = val?.ToString() ?? string.Empty;
                    return Task.CompletedTask;
                })
                .Build();

            await smith.ForgeAsync(workflow, data);

            Assert.Equal("InputValue", capturedValue);
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullWorkflowWithConcurrentDictionaryData()
        {
            using var smith = WorkflowForge.CreateSmith();
            var data = new ConcurrentDictionary<string, object?>();

            await Assert.ThrowsAsync<ArgumentNullException>(() => smith.ForgeAsync(null!, data));
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullConcurrentDictionaryData()
        {
            using var smith = WorkflowForge.CreateSmith();
            var workflow = WorkflowForge.CreateWorkflow($"NullData-{_uniqueTestId}")
                .AddOperation("NoOp", (_, ct) => Task.CompletedTask)
                .Build();

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                smith.ForgeAsync(workflow, (ConcurrentDictionary<string, object?>)null!));
        }

        [Fact]
        public async Task ThrottleConcurrency_GivenConcurrencyLimiterConfigured()
        {
            var options = new WorkflowForgeOptions { MaxConcurrentWorkflows = 2 };
            using var smith = WorkflowForge.CreateSmith(options: options);

            var activeCount = 0;
            var maxObserved = 0;
            var lockObj = new object();

            var tasks = Enumerable.Range(0, 6).Select(i =>
            {
                var workflow = WorkflowForge.CreateWorkflow($"Throttle-{_uniqueTestId}-{i}")
                    .AddOperation($"Op-{i}", async (_, ct) =>
                    {
                        var current = Interlocked.Increment(ref activeCount);
                        lock (lockObj)
                        {
                            if (current > maxObserved)
                                maxObserved = current;
                        }
                        await Task.Delay(50, ct);
                        Interlocked.Decrement(ref activeCount);
                    })
                    .Build();
                return smith.ForgeAsync(workflow);
            }).ToArray();

            await Task.WhenAll(tasks);

            Assert.True(maxObserved <= 2, $"Max concurrent was {maxObserved}, expected <= 2");
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullWorkflowWithExplicitFoundry()
        {
            using var smith = WorkflowForge.CreateSmith();
            using var foundry = smith.CreateFoundry();

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                smith.ForgeAsync(null!, foundry));
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullExplicitFoundry()
        {
            using var smith = WorkflowForge.CreateSmith();
            var workflow = WorkflowForge.CreateWorkflow($"NullFoundry-{_uniqueTestId}")
                .AddOperation("NoOp", (_, ct) => Task.CompletedTask)
                .Build();

            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                smith.ForgeAsync(workflow, (IWorkflowFoundry)null!));
        }

        [Fact]
        public void ReturnIsolatedFoundry_GivenMultipleCreateFoundryCalls()
        {
            using var smith = WorkflowForge.CreateSmith();

            using var foundry1 = smith.CreateFoundry();
            using var foundry2 = smith.CreateFoundry();

            Assert.NotEqual(foundry1.ExecutionId, foundry2.ExecutionId);
            foundry1.Properties["key"] = "val1";
            Assert.False(foundry2.Properties.ContainsKey("key"));
        }

        [Fact]
        public void UseProvidedLogger_GivenLoggerOverride()
        {
            using var smith = WorkflowForge.CreateSmith();
            var customLogger = NullLogger.Instance;

            using var foundry = smith.CreateFoundry(customLogger);

            Assert.NotNull(foundry);
            Assert.NotEqual(Guid.Empty, foundry.ExecutionId);
        }

        [Fact]
        public void AssociateWorkflow_GivenCreateFoundryForWithWorkflow()
        {
            using var smith = WorkflowForge.CreateSmith();
            var workflow = WorkflowForge.CreateWorkflow($"Assoc-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.CompletedTask)
                .Build();

            using var foundry = smith.CreateFoundryFor(workflow);

            Assert.NotNull(foundry);
            Assert.NotEqual(Guid.Empty, foundry.ExecutionId);
        }

        [Fact]
        public void ThrowArgumentNullException_GivenNullWorkflowForCreateFoundryFor()
        {
            using var smith = WorkflowForge.CreateSmith();

            Assert.Throws<ArgumentNullException>(() => smith.CreateFoundryFor(null!));
        }

        [Fact]
        public void ReturnFoundryWithSharedData_GivenCreateFoundryWithData()
        {
            using var smith = WorkflowForge.CreateSmith();
            var data = new ConcurrentDictionary<string, object?>();
            data["shared"] = 42;

            using var foundry = smith.CreateFoundryWithData(data);

            Assert.True(foundry.Properties.ContainsKey("shared"));
            Assert.Equal(42, foundry.Properties["shared"]);
        }

        [Fact]
        public void ThrowArgumentNullException_GivenNullDataForCreateFoundryWithData()
        {
            using var smith = WorkflowForge.CreateSmith();

            Assert.Throws<ArgumentNullException>(() =>
                smith.CreateFoundryWithData(null!));
        }

        [Fact]
        public void ThrowArgumentNullException_GivenNullMiddleware()
        {
            using var smith = WorkflowForge.CreateSmith();

            Assert.Throws<ArgumentNullException>(() => smith.AddWorkflowMiddleware(null!));
        }

        [Fact]
        public void ThrowObjectDisposedException_GivenAddMiddlewareAfterDispose()
        {
            var smith = WorkflowForge.CreateSmith();
            smith.Dispose();

            Assert.Throws<ObjectDisposedException>(() =>
                smith.AddWorkflowMiddleware(new Mock<IWorkflowMiddleware>().Object));
        }

        [Fact]
        public void ThrowObjectDisposedException_GivenCreateFoundryAfterDispose()
        {
            var smith = WorkflowForge.CreateSmith();
            smith.Dispose();

            Assert.Throws<ObjectDisposedException>(() => smith.CreateFoundry());
        }

        [Fact]
        public void ThrowObjectDisposedException_GivenCreateFoundryForAfterDispose()
        {
            var smith = WorkflowForge.CreateSmith();
            smith.Dispose();
            var workflow = WorkflowForge.CreateWorkflow($"Disposed-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.CompletedTask)
                .Build();

            Assert.Throws<ObjectDisposedException>(() => smith.CreateFoundryFor(workflow));
        }

        [Fact]
        public void ThrowObjectDisposedException_GivenCreateFoundryWithDataAfterDispose()
        {
            var smith = WorkflowForge.CreateSmith();
            smith.Dispose();

            Assert.Throws<ObjectDisposedException>(() =>
                smith.CreateFoundryWithData(new ConcurrentDictionary<string, object?>()));
        }

        [Fact]
        public async Task ExecuteMiddleware_GivenWorkflowMiddlewareAdded()
        {
            using var smith = WorkflowForge.CreateSmith();
            var middlewareExecuted = false;

            var middleware = new Mock<IWorkflowMiddleware>();
            middleware
                .Setup(m => m.ExecuteAsync(
                    It.IsAny<IWorkflow>(),
                    It.IsAny<IWorkflowFoundry>(),
                    It.IsAny<Func<Task>>(),
                    It.IsAny<CancellationToken>()))
                .Returns<IWorkflow, IWorkflowFoundry, Func<Task>, CancellationToken>(
                    async (_, _, next, _) =>
                    {
                        middlewareExecuted = true;
                        await next();
                    });

            smith.AddWorkflowMiddleware(middleware.Object);

            var workflow = WorkflowForge.CreateWorkflow($"Middleware-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.CompletedTask)
                .Build();

            await smith.ForgeAsync(workflow);

            Assert.True(middlewareExecuted);
        }

        [Fact]
        public async Task ExecuteInCorrectOrder_GivenMultipleWorkflowMiddlewares()
        {
            using var smith = WorkflowForge.CreateSmith();
            var executionOrder = new List<string>();

            smith.AddWorkflowMiddleware(new WorkflowOrderTrackingMiddleware("MW1", executionOrder));
            smith.AddWorkflowMiddleware(new WorkflowOrderTrackingMiddleware("MW2", executionOrder));
            smith.AddWorkflowMiddleware(new WorkflowOrderTrackingMiddleware("MW3", executionOrder));

            var workflow = WorkflowForge.CreateWorkflow($"WorkflowMiddlewareOrder-{_uniqueTestId}")
                .AddOperation("Op1", (_, _) =>
                {
                    executionOrder.Add("Operation");
                    return Task.CompletedTask;
                })
                .Build();

            await smith.ForgeAsync(workflow);

            var expectedOrder = new[]
            {
                "MW1-Before", "MW2-Before", "MW3-Before",
                "Operation",
                "MW3-After", "MW2-After", "MW1-After"
            };

            Assert.Equal(expectedOrder.Length, executionOrder.Count);
            for (int i = 0; i < expectedOrder.Length; i++)
            {
                Assert.Equal(expectedOrder[i], executionOrder[i]);
            }
        }

        [Fact]
        public async Task EmitStartedAndCompletedEvents_GivenSuccessfulForgeAsync()
        {
            using var smith = WorkflowForge.CreateSmith();
            var startedFired = false;
            var completedFired = false;
            TimeSpan? reportedDuration = null;

            smith.WorkflowStarted += (_, args) => startedFired = true;
            smith.WorkflowCompleted += (_, args) =>
            {
                completedFired = true;
                reportedDuration = args.Duration;
            };

            var workflow = WorkflowForge.CreateWorkflow($"Events-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.CompletedTask)
                .Build();

            await smith.ForgeAsync(workflow);

            Assert.True(startedFired);
            Assert.True(completedFired);
            Assert.NotNull(reportedDuration);
        }

        [Fact]
        public async Task ThrowOperationCancelledAndNotFireCompleted_GivenCancellation()
        {
            using var smith = WorkflowForge.CreateSmith();
            var completedFired = false;

            smith.WorkflowCompleted += (_, _) => completedFired = true;

            using var cts = new CancellationTokenSource();
            var workflow = WorkflowForge.CreateWorkflow($"Cancel-{_uniqueTestId}")
                .AddOperation("SlowOp", async (_, ct) =>
                {
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(1000, ct);
                })
                .Build();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                smith.ForgeAsync(workflow, cts.Token));

            Assert.False(completedFired);
        }

        [Fact]
        public async Task CompleteSuccessfully_GivenPoolOverflow()
        {
            using var smith = WorkflowForge.CreateSmith();
            var poolSize = Environment.ProcessorCount * 2;

            var tasks = Enumerable.Range(0, poolSize + 10).Select(i =>
            {
                var wf = WorkflowForge.CreateWorkflow($"Overflow-{_uniqueTestId}-{i}")
                    .AddOperation($"Op-{i}", (_, ct) => Task.CompletedTask)
                    .Build();
                return smith.ForgeAsync(wf);
            }).ToArray();

            var ex = await Record.ExceptionAsync(() => Task.WhenAll(tasks));

            Assert.Null(ex);
        }

        [Fact]
        public async Task ThrottleCorrectly_GivenConcurrencyLimiterWithExplicitFoundry()
        {
            var options = new WorkflowForgeOptions { MaxConcurrentWorkflows = 1 };
            using var smith = WorkflowForge.CreateSmith(options: options);

            var activeCount = 0;
            var maxObserved = 0;
            var lockObj = new object();
            var completed = 0;
            var tasks = Enumerable.Range(0, 3).Select(async i =>
            {
                using var foundry = smith.CreateFoundry();
                var workflow = WorkflowForge.CreateWorkflow($"ThrottleFoundry-{_uniqueTestId}-{i}")
                    .AddOperation($"Op-{i}", async (_, ct) =>
                    {
                        var current = Interlocked.Increment(ref activeCount);
                        lock (lockObj)
                        {
                            if (current > maxObserved)
                                maxObserved = current;
                        }
                        await Task.Delay(20, ct);
                        Interlocked.Decrement(ref activeCount);
                    })
                    .Build();
                await smith.ForgeAsync(workflow, foundry);
                Interlocked.Increment(ref completed);
            }).ToArray();

            await Task.WhenAll(tasks);

            Assert.Equal(3, completed);
            Assert.True(maxObserved <= 1, $"Max concurrent was {maxObserved}, expected <= 1");
        }

        [Fact]
        public async Task FireCompensationEvents_GivenOperationFailure()
        {
            using var smith = WorkflowForge.CreateSmith();
            var compensationTriggered = false;
            var compensationCompleted = false;
            // Capture args and assert AFTER ForgeAsync: assertions inside event handlers are swallowed
            // by the smith's subscriber-exception isolation and can never fail the test.
            string? failedOperationName = null;
            Exception? compensationException = null;
            var successCount = -1;

            smith.CompensationTriggered += (_, args) =>
            {
                compensationTriggered = true;
                failedOperationName = args.FailedOperationName;
                compensationException = args.Exception;
            };
            smith.CompensationCompleted += (_, args) =>
            {
                compensationCompleted = true;
                successCount = args.SuccessCount;
            };

            var workflow = WorkflowForge.CreateWorkflow($"CompEvents-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.FromResult<object?>("done"))
                .AddOperation("FailOp", (_, ct) => throw new InvalidOperationException("fail"))
                .Build();

            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow));

            Assert.True(compensationTriggered);
            Assert.True(compensationCompleted);
            Assert.Equal("FailOp", failedOperationName);
            Assert.NotNull(compensationException);
            Assert.Contains("FailOp", compensationException!.Message);
            Assert.True(successCount >= 0);
        }

        [Fact]
        public void ThrowArgumentException_GivenInvalidOptions()
        {
            // Invalid options surface as ArgumentException with the original message,
            // matching CreateWorkflow's exemption of ArgumentException
            var options = new WorkflowForgeOptions { MaxConcurrentWorkflows = -1 };

            Assert.Throws<ArgumentException>(() =>
                WorkflowForge.CreateSmith(options: options));
        }

        [Fact]
        public async Task ThrowArgumentNullException_GivenNullWorkflow()
        {
            using var smith = WorkflowForge.CreateSmith();

            await Assert.ThrowsAsync<ArgumentNullException>(() => smith.ForgeAsync(null!));
        }

        [Fact]
        public async Task FireOperationRestoreEvents_GivenCompensationDuringFailure()
        {
            using var smith = WorkflowForge.CreateSmith();
            var restoreStarted = false;
            var restoreCompleted = false;
            // Capture args and assert AFTER ForgeAsync (handler exceptions are isolated by the smith).
            object? restoredOperation = null;
            var restoreDuration = TimeSpan.FromSeconds(-1);

            smith.OperationRestoreStarted += (_, args) =>
            {
                restoreStarted = true;
                restoredOperation = args.Operation;
            };
            smith.OperationRestoreCompleted += (_, args) =>
            {
                restoreCompleted = true;
                restoreDuration = args.Duration;
            };

            var workflow = WorkflowForge.CreateWorkflow($"RestoreEvents-{_uniqueTestId}")
                .AddOperation("Op1", (_, ct) => Task.FromResult<object?>("data"))
                .AddOperation("FailOp", (_, ct) => throw new InvalidOperationException("oops"))
                .Build();

            await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow));

            Assert.True(restoreStarted);
            Assert.True(restoreCompleted);
            Assert.NotNull(restoredOperation);
            Assert.True(restoreDuration >= TimeSpan.Zero);
        }

        [Fact]
        public async Task StopCompensationEarly_GivenFailFastCompensationAndRestoreFailure()
        {
            var options = new WorkflowForgeOptions
            {
                FailFastCompensation = true,
                ThrowOnCompensationError = true
            };

            using var smith = WorkflowForge.CreateSmith(options: options);
            var restoredOperations = new List<string>();

            var op1 = new BranchTestOperation("Op1",
                forge: () => Task.FromResult<object?>("one"),
                restore: () =>
                {
                    restoredOperations.Add("Op1");
                    return Task.CompletedTask;
                });

            var op2 = new BranchTestOperation("Op2",
                forge: () => Task.FromResult<object?>("two"),
                restore: () => throw new InvalidOperationException("restore-op2-failed"));

            var fail = new BranchTestOperation("Fail",
                forge: () => throw new InvalidOperationException("forge-failed"),
                restore: () => Task.CompletedTask);

            var workflow = WorkflowForge.CreateWorkflow($"FailFastComp-{_uniqueTestId}")
                .AddOperation(op1)
                .AddOperation(op2)
                .AddOperation(fail)
                .Build();

            await Assert.ThrowsAsync<AggregateException>(() => smith.ForgeAsync(workflow));

            Assert.DoesNotContain("Op1", restoredOperations);
        }

        [Fact]
        public async Task SkipRestoreError_GivenNotSupportedExceptionDuringCompensation()
        {
            var options = new WorkflowForgeOptions
            {
                ThrowOnCompensationError = true
            };

            using var smith = WorkflowForge.CreateSmith(options: options);

            var op1 = new BranchTestOperation("Op1",
                forge: () => Task.FromResult<object?>("one"),
                restore: () => throw new NotSupportedException("no compensation"));

            var fail = new BranchTestOperation("Fail",
                forge: () => throw new InvalidOperationException("forge-failed"),
                restore: () => Task.CompletedTask);

            var workflow = WorkflowForge.CreateWorkflow($"SkipComp-{_uniqueTestId}")
                .AddOperation(op1)
                .AddOperation(fail)
                .Build();

            await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow));
        }

        [Fact]
        public async Task FireOperationRestoreFailed_GivenCompensationRestoreThrows()
        {
            var options = new WorkflowForgeOptions
            {
                ThrowOnCompensationError = true
            };

            using var smith = WorkflowForge.CreateSmith(options: options);
            var restoreFailedEventRaised = false;
            // Capture args and assert AFTER ForgeAsync (handler exceptions are isolated by the smith).
            Exception? restoreException = null;

            smith.OperationRestoreFailed += (_, args) =>
            {
                restoreFailedEventRaised = true;
                restoreException = args.Exception;
            };

            var op1 = new BranchTestOperation("Op1",
                forge: () => Task.FromResult<object?>("one"),
                restore: () => throw new InvalidOperationException("restore-failed"));

            var fail = new BranchTestOperation("Fail",
                forge: () => throw new InvalidOperationException("forge-failed"),
                restore: () => Task.CompletedTask);

            var workflow = WorkflowForge.CreateWorkflow($"RestoreFailedEvt-{_uniqueTestId}")
                .AddOperation(op1)
                .AddOperation(fail)
                .Build();

            await Assert.ThrowsAsync<AggregateException>(() => smith.ForgeAsync(workflow));

            Assert.True(restoreFailedEventRaised);
            Assert.NotNull(restoreException);
        }

        [Fact]
        public async Task IsolateThrowingSubscribers_WithoutMaskingExceptionOrAbortingCompensation()
        {
            using var smith = WorkflowForge.CreateSmith();
            var restored = false;

            // Subscribers that throw must neither replace the workflow's real exception nor abort
            // the compensation loop.
            smith.WorkflowFailed += (_, _) => throw new InvalidOperationException("handler-should-be-isolated");
            smith.OperationRestoreStarted += (_, _) => throw new InvalidOperationException("handler-should-be-isolated");

            var op1 = new BranchTestOperation("Op1",
                forge: () => Task.FromResult<object?>("one"),
                restore: () => { restored = true; return Task.CompletedTask; });
            var fail = new BranchTestOperation("Fail",
                forge: () => throw new InvalidOperationException("real-failure"),
                restore: () => Task.CompletedTask);

            var workflow = WorkflowForge.CreateWorkflow($"IsolateSubs-{_uniqueTestId}")
                .AddOperation(op1)
                .AddOperation(fail)
                .Build();

            // The original operation exception propagates — NOT a subscriber's exception.
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow));
            Assert.Equal("real-failure", ex.Message);
            // Compensation still ran despite the throwing OperationRestoreStarted subscriber.
            Assert.True(restored);
        }

        private sealed class BranchTestOperation : IWorkflowOperation
        {
            private readonly Func<Task<object?>> _forge;
            private readonly Func<Task> _restore;

            public BranchTestOperation(string name, Func<Task<object?>> forge, Func<Task> restore)
            {
                Name = name;
                _forge = forge;
                _restore = restore;
            }

            public Guid Id { get; } = Guid.NewGuid();
            public string Name { get; }

            public Task<object?> ForgeAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                return _forge();
            }

            public Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                return _restore();
            }

            public void Dispose()
            {
            }
        }

        private sealed class WorkflowOrderTrackingMiddleware : IWorkflowMiddleware
        {
            private readonly string _name;
            private readonly List<string> _executionOrder;

            public WorkflowOrderTrackingMiddleware(string name, List<string> executionOrder)
            {
                _name = name;
                _executionOrder = executionOrder;
            }

            public async Task ExecuteAsync(
                IWorkflow workflow,
                IWorkflowFoundry foundry,
                Func<Task> next,
                CancellationToken cancellationToken = default)
            {
                _executionOrder.Add($"{_name}-Before");
                await next().ConfigureAwait(false);
                _executionOrder.Add($"{_name}-After");
            }
        }
    }
}
