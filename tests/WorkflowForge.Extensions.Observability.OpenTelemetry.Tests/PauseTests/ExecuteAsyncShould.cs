using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using WorkflowForge.Exceptions;
using Xunit;

namespace WorkflowForge.Extensions.Observability.OpenTelemetry.Tests.PauseTests;

public class ExecuteAsyncShould
{
    [Fact]
    public async Task NotMarkSpansAsErrors_GivenStepPauses()
    {
        var serviceName = $"Pause_{Guid.NewGuid():N}";
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == serviceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        using var service = new WorkflowForgeOpenTelemetryService(serviceName);
        var workflow = WorkflowForge.CreateWorkflow("Pause")
            .AddOperation("Wait", (_, _) => throw new WorkflowPausedException("approve"))
            .Build();
        using var foundry = WorkflowForge.CreateFoundry("Pause");
        foundry.AddMiddleware(new OpenTelemetryOperationMiddleware(service));
        using var smith = WorkflowForge.CreateSmith();
        smith.AddWorkflowMiddleware(new OpenTelemetryWorkflowMiddleware(service));

        await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.Equal(2, spans.Count);
        Assert.All(spans, span => Assert.NotEqual(ActivityStatusCode.Error, span.Status));
        Assert.All(spans, span => Assert.Equal(true, span.TagObjects.Single(tag => tag.Key == "workflowforge.paused").Value));
    }
}
