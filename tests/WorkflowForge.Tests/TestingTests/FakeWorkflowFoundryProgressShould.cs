using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Operations;
using WorkflowForge.Extensions;
using WorkflowForge.Tests.Helpers;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.TestingTests;

/// <summary>
/// Regression tests for the fake foundry mirroring the production foundry's execution-progress
/// behavior: progress properties written per operation, cleared at run start, and a Reset that
/// cannot corrupt an in-flight run.
/// </summary>
public class FakeWorkflowFoundryProgressShould
{
    [Fact]
    public async Task WriteProgressProperties_PerOperation_LikeTheProductionFoundry()
    {
        using var foundry = new FakeWorkflowFoundry();
        var currentIndexAtStart = new List<int>();
        var lastCompletedIndexAtStart = new List<int?>();
        foundry.AddOperation(new ProgressRecordingOperation("Op0", currentIndexAtStart, lastCompletedIndexAtStart));
        foundry.AddOperation(new ProgressRecordingOperation("Op1", currentIndexAtStart, lastCompletedIndexAtStart));
        foundry.AddOperation(new ProgressRecordingOperation("Op2", currentIndexAtStart, lastCompletedIndexAtStart));

        await foundry.ForgeAsync();

        // Each operation sees the index it runs at and the previous operation's completion.
        Assert.Equal(new[] { 0, 1, 2 }, currentIndexAtStart);
        Assert.Null(lastCompletedIndexAtStart[0]);
        Assert.Equal(0, lastCompletedIndexAtStart[1]);
        Assert.Equal(1, lastCompletedIndexAtStart[2]);

        Assert.Equal(2, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);
        Assert.Equal("Op2", foundry.Properties[FoundryPropertyKeys.LastCompletedName]);
        Assert.Equal(foundry.Operations[2].Id, foundry.Properties[FoundryPropertyKeys.LastCompletedId]);
        Assert.Equal(2, foundry.Properties[FoundryPropertyKeys.CurrentOperationIndex]);
    }

    [Fact]
    public async Task WriteLastFailedProperties_WhenAnOperationFails()
    {
        using var foundry = new FakeWorkflowFoundry();
        foundry.AddOperation(new ProgressRecordingOperation("Ok", new List<int>(), new List<int?>()));
        foundry.AddOperation(new ThrowingOperation("Boom"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => foundry.ForgeAsync());

        Assert.Equal(1, foundry.Properties[FoundryPropertyKeys.LastFailedIndex]);
        Assert.Equal("Boom", foundry.Properties[FoundryPropertyKeys.LastFailedName]);
        Assert.Equal(foundry.Operations[1].Id, foundry.Properties[FoundryPropertyKeys.LastFailedId]);
        Assert.Equal(0, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);
    }

    [Fact]
    public async Task ClearPriorRunProgress_WhenTheSameFoundryIsReRun()
    {
        using var foundry = new FakeWorkflowFoundry();
        var lastCompletedIndexAtStart = new List<int?>();
        foundry.AddOperation(new ProgressRecordingOperation("First-0", new List<int>(), lastCompletedIndexAtStart));
        foundry.AddOperation(new ProgressRecordingOperation("First-1", new List<int>(), lastCompletedIndexAtStart));

        await foundry.ForgeAsync();
        Assert.Equal(1, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);

        foundry.ReplaceOperations(new[] { new ProgressRecordingOperation("Second-0", new List<int>(), lastCompletedIndexAtStart) });
        await foundry.ForgeAsync();

        // The prologue of the second run cleared the first run's progress before the operation ran.
        Assert.Null(lastCompletedIndexAtStart[2]);
        Assert.Equal(0, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);
        Assert.Equal("Second-0", foundry.Properties[FoundryPropertyKeys.LastCompletedName]);
    }

    [Fact]
    public async Task ThrowInvalidOperationException_GivenResetDuringExecution()
    {
        using var foundry = new FakeWorkflowFoundry();
        var started = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        foundry.AddOperation(new GateOperation(started, release));

        var run = foundry.ForgeAsync();
        await started.Task;

        Assert.Throws<InvalidOperationException>(() => foundry.Reset());

        release.SetResult(null);
        await run;

        // The in-flight run was not corrupted by the rejected Reset.
        Assert.Single(foundry.ExecutedOperations);
        Assert.False(foundry.IsFrozen);
    }

    [Fact]
    public async Task ThrowObjectDisposedException_GivenResetAfterDispose()
    {
        var foundry = new FakeWorkflowFoundry();
        foundry.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
        {
            foundry.Reset();
            return Task.CompletedTask;
        });
    }

    private sealed class ProgressRecordingOperation : WorkflowOperationBase
    {
        private readonly List<int> _currentIndexAtStart;
        private readonly List<int?> _lastCompletedIndexAtStart;

        public ProgressRecordingOperation(string name, List<int> currentIndexAtStart, List<int?> lastCompletedIndexAtStart)
        {
            Name = name;
            _currentIndexAtStart = currentIndexAtStart;
            _lastCompletedIndexAtStart = lastCompletedIndexAtStart;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _currentIndexAtStart.Add((int)foundry.Properties[FoundryPropertyKeys.CurrentOperationIndex]!);
            _lastCompletedIndexAtStart.Add(foundry.Properties.TryGetValue(FoundryPropertyKeys.LastCompletedIndex, out var value)
                ? (int)value!
                : null);
            return Task.FromResult<object?>(null);
        }
    }

    private sealed class ThrowingOperation : WorkflowOperationBase
    {
        public ThrowingOperation(string name)
        {
            Name = name;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("boom");
        }
    }

    private sealed class GateOperation : WorkflowOperationBase
    {
        private readonly TaskCompletionSource<object?> _started;
        private readonly TaskCompletionSource<object?> _release;

        public GateOperation(TaskCompletionSource<object?> started, TaskCompletionSource<object?> release)
        {
            Name = "Gate";
            _started = started;
            _release = release;
        }

        public override string Name { get; }

        protected override async Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _started.SetResult(null);
            await _release.Task;
            return null;
        }
    }

    [Fact]
    public async Task WriteOperationOutputProperties_LikeTheProductionFoundry()
    {
        using var foundry = new FakeWorkflowFoundry();
        foundry.AddOperation(new ResultOperation("Op0", "first"));
        foundry.AddOperation(new ResultOperation("Op1", "second"));

        await foundry.ForgeAsync();

        Assert.Equal("first", foundry.Properties[string.Format(FoundryPropertyKeys.OperationOutputFormat, 0, "Op0")]);
        Assert.Equal("second", foundry.Properties[string.Format(FoundryPropertyKeys.OperationOutputFormat, 1, "Op1")]);
        Assert.Equal("first", foundry.GetOperationOutput(0, "Op0"));
        Assert.Equal("second", foundry.GetOperationOutput(1, "Op1"));
    }

    [Fact]
    public async Task ClearErrorAndTimeoutProperties_WhenTheSameFoundryIsReRun()
    {
        using var foundry = new FakeWorkflowFoundry();
        foundry.AddOperation(new ThrowingOperation("Boom"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => foundry.ForgeAsync());
        foundry.Properties[FoundryPropertyKeys.ErrorMessage] = "boom";
        foundry.Properties[FoundryPropertyKeys.ErrorStackTrace] = "stack";

        foundry.ReplaceOperations(new[] { new ResultOperation("Ok", "done") });
        foundry.Properties[FoundryPropertyKeys.WorkflowTimedOut] = true;
        foundry.Properties["Operation.0:Ok.Timeout"] = TimeSpan.FromSeconds(1);

        await foundry.ForgeAsync();

        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorMessage));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorStackTrace));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.WorkflowTimedOut));
        Assert.False(foundry.Properties.ContainsKey("Operation.0:Ok.Timeout"));
    }

    [Fact]
    public void ClearPropertiesAndEvents_WhenDisposed()
    {
        var foundry = new FakeWorkflowFoundry();
        foundry.Properties["key"] = "value";
        var raised = false;
        foundry.OperationStarted += (_, _) => raised = true;

        foundry.Dispose();

        Assert.Empty(foundry.Properties);
        foundry.Dispose();
        Assert.False(raised);
    }

    [Fact]
    public void UseFoundryLogger_ForServiceDisposalFailures()
    {
        var logger = new RecordingLogger();
        var foundry = new FakeWorkflowFoundry { Logger = logger };
        foundry.Services.Set("throwing", new ThrowingDisposable());

        foundry.Dispose();

        Assert.Contains(logger.MessagesAt(WorkflowForgeLogLevel.Warning), m => m.Contains("threw during disposal"));
    }

    private sealed class ResultOperation : WorkflowOperationBase
    {
        private readonly object? _result;

        public ResultOperation(string name, object? result)
        {
            Name = name;
            _result = result;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken ct)
            => Task.FromResult(_result);
    }

    private sealed class ThrowingDisposable : IDisposable
    {
        public void Dispose() => throw new InvalidOperationException("dispose failed");
    }
}
