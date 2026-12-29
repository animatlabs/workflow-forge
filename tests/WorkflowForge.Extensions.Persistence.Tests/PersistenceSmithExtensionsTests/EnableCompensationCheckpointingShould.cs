using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceSmithExtensionsTests;

public class EnableCompensationCheckpointingShould
{
    [Fact]
    public void ThrowInvalidOperation_GivenDifferentProviderOnSameSmith()
    {
        using var smith = WorkflowForge.CreateSmith();
        smith.EnableCompensationCheckpointing(new TestPersistenceProvider());

        Assert.Throws<InvalidOperationException>(
            () => smith.EnableCompensationCheckpointing(new TestPersistenceProvider()));
    }

    [Fact]
    public void DoNothing_GivenSameProviderTwice()
    {
        using var smith = WorkflowForge.CreateSmith();
        var provider = new TestPersistenceProvider();
        smith.EnableCompensationCheckpointing(provider);

        var error = Record.Exception(() => smith.EnableCompensationCheckpointing(provider));

        Assert.Null(error);
    }

    [Fact]
    public async Task ConvergeWithoutArgumentException_GivenConcurrentRegistrationWithSameProvider()
    {
        using var smith = WorkflowForge.CreateSmith();
        var provider = new TestPersistenceProvider();
        const int registrations = 32;
        using var barrier = new Barrier(registrations);

        var error = await Record.ExceptionAsync(() => Task.WhenAll(
            Enumerable.Range(0, registrations).Select(_ => Task.Run(() =>
            {
                barrier.SignalAndWait();
                smith.EnableCompensationCheckpointing(provider);
            }))));

        Assert.Null(error);
    }
}
