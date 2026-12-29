using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions;
using WorkflowForge.Loggers;
using WorkflowForge.Options.Middleware;

namespace WorkflowForge.Tests.MiddlewareTests.PauseTests
{
    public class ExecuteAsyncShould
    {
        public static IEnumerable<object[]> Middlewares()
        {
            yield return new object[] { new global::WorkflowForge.Middleware.ErrorHandlingMiddleware(NullLogger.Instance, rethrowExceptions: false) };
            yield return new object[] { new global::WorkflowForge.Middleware.ErrorHandlingMiddleware(NullLogger.Instance) };
            yield return new object[] { new global::WorkflowForge.Middleware.LoggingMiddleware(NullLogger.Instance) };
            yield return new object[] { new global::WorkflowForge.Middleware.TimingMiddleware(new TimingMiddlewareOptions { IncludeDetailedTimings = true }) };
        }

        [Theory]
        [MemberData(nameof(Middlewares))]
        public async Task StopWithoutRecordingFailure_GivenStepPauses(IWorkflowOperationMiddleware middleware)
        {
            var shipped = false;
            using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry($"Pause_{Guid.NewGuid():N}");
            foundry.AddMiddleware(middleware);
            foundry.WithOperation("Wait", _ => throw new WorkflowPausedException("approve"));
            foundry.WithOperation("Ship", _ =>
            {
                shipped = true;
                return Task.CompletedTask;
            });

            await Assert.ThrowsAsync<WorkflowPausedException>(() => foundry.ForgeAsync());

            Assert.False(shipped);
            Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorMessage));
            Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.TimingFailed));
        }
    }
}
