using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.ExtensionsTests;

/// <summary>
/// Regression tests for foundry extension methods over caller-supplied sequences: the
/// sequence must be materialized once, so a lazy generator is not enumerated twice.
/// </summary>
public class FoundryPropertyExtensionsEnumerationShould
{
    [Fact]
    public void EnumerateOperationsOnce_GivenLazySequence()
    {
        using var foundry = new FakeWorkflowFoundry();
        var sequence = new CountingEnumerable(new[]
        {
            new NoopOperation("One"),
            new NoopOperation("Two")
        });

        foundry.WithOperations(sequence);

        Assert.Equal(1, sequence.EnumerationCount);
        Assert.Equal(2, foundry.Operations.Count);
    }

    private sealed class CountingEnumerable : IEnumerable<IWorkflowOperation>
    {
        private readonly IReadOnlyList<IWorkflowOperation> _operations;
        public int EnumerationCount { get; private set; }

        public CountingEnumerable(IReadOnlyList<IWorkflowOperation> operations)
        {
            _operations = operations;
        }

        public IEnumerator<IWorkflowOperation> GetEnumerator()
        {
            EnumerationCount++;
            return _operations.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class NoopOperation : WorkflowOperationBase
    {
        public NoopOperation(string name) => Name = name;

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);
    }
}
