using System;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using WorkflowForge.Loggers;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.RecoveryCoordinatorTests;

public class ResumeAsyncShould
{
    [Fact]
    public async Task ChargeAgainOnEachRetry_GivenEveryFailedAttemptIsCompensated()
    {
        var provider = new TestPersistenceProvider();
        var options = new PersistenceOptions
        {
            InstanceId = Guid.NewGuid().ToString("N"),
            WorkflowKey = Guid.NewGuid().ToString("N")
        };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey);
        var charge = new ChargeStep();
        var balanceWhenShipped = -1;
        var ship = new PlainStep("Ship", attempt =>
        {
            if (attempt <= 3)
            {
                throw new InvalidOperationException("Ship failed");
            }

            balanceWhenShipped = charge.Balance;
        });
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation(charge)
            .AddOperation(ship)
            .Build();

        IWorkflowFoundry CreateFoundry()
        {
            var foundry = WorkflowForge.CreateFoundry("Order");
            foundry.UsePersistence(provider, options);
            return foundry;
        }

        using (var foundry = CreateFoundry())
        using (var smith = WorkflowForge.CreateSmith())
        {
            smith.EnableCompensationCheckpointing(provider);
            await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow, foundry));
        }

        var coordinator = new RecoveryCoordinator(
            provider,
            NullLogger.Instance,
            new RecoveryMiddlewareOptions { MaxRetryAttempts = 3, BaseDelay = TimeSpan.FromMilliseconds(1) });
        await coordinator.ResumeAsync(CreateFoundry, () => workflow, foundryKey, workflowKey);

        Assert.Equal(1, balanceWhenShipped);
        Assert.Equal(1, charge.Balance);
    }
}
