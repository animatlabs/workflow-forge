using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.WorkflowFoundryTests
{
    public class ForgeAsyncShould
    {
        [Fact]
        public Task KeepOriginalStackTrace_GivenStepFails() =>
            AssertKeepsThrowingMethodAsync(new InvalidOperationException("step failed"));

        [Fact]
        public Task KeepOriginalStackTrace_GivenStepIsCancelled() =>
            AssertKeepsThrowingMethodAsync(new OperationCanceledException("step cancelled"));

        [Fact]
        public async Task NotReportFailure_GivenStepPauses()
        {
            using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry($"Pause_{Guid.NewGuid():N}");
            var failures = 0;
            foundry.OperationFailed += (_, _) => failures++;
            foundry.AddOperation(new ThrowingStep(new WorkflowPausedException("approve")));

            await Assert.ThrowsAsync<WorkflowPausedException>(() => foundry.ForgeAsync());

            Assert.Equal(0, failures);
            Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastFailedIndex));
            Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastFailedName));
        }

        private static async Task AssertKeepsThrowingMethodAsync(Exception error)
        {
            using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry($"Trace_{Guid.NewGuid():N}");
            foundry.AddOperation(new ThrowingStep(error));

            var thrown = await Record.ExceptionAsync(() => foundry.ForgeAsync());

            Assert.NotNull(thrown);
            var original = thrown!;
            while (!ReferenceEquals(original, error) && original.InnerException != null)
            {
                original = original.InnerException;
            }

            Assert.Same(error, original);
            Assert.Contains(nameof(ThrowingStep.ThrowFromStep), original.StackTrace);
        }

        private sealed class ThrowingStep : WorkflowOperationBase
        {
            private readonly Exception _error;

            public ThrowingStep(Exception error) => _error = error;

            public override string Name => "Throwing";

            protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken)
            {
                ThrowFromStep();
                return Task.FromResult<object?>(null);
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal void ThrowFromStep() => throw _error;
        }
    }
}