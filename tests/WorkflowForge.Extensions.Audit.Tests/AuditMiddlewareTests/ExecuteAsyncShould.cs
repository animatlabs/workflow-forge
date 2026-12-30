using System.Linq;
using System.Threading.Tasks;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Audit.Options;
using Xunit;

namespace WorkflowForge.Extensions.Audit.Tests.AuditMiddlewareTests;

public class ExecuteAsyncShould
{
    [Fact]
    public async Task RecordPauseInsteadOfFailure_GivenStepPauses()
    {
        var provider = new InMemoryAuditProvider();
        using var foundry = WorkflowForge.CreateFoundry("Pause");
        foundry.AddMiddleware(new AuditMiddleware(provider, new AuditMiddlewareOptions()));
        foundry.WithOperation("Wait", _ => throw new WorkflowPausedException("approve"));

        await Assert.ThrowsAsync<WorkflowPausedException>(() => foundry.ForgeAsync());

        var entry = provider.Entries.Last();
        Assert.Equal(AuditEventType.OperationPaused, entry.EventType);
        Assert.Equal("Paused", entry.Status);
        Assert.Null(entry.ErrorMessage);
        Assert.DoesNotContain(provider.Entries, e => e.EventType == AuditEventType.OperationFailed);
    }
}
