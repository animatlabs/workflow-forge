using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using WorkflowForge.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceSmithExtensionsTests;

public class SaveCompensationCheckpointShould
{
    [Fact]
    public async Task LogWarning_GivenProviderSaveFailsOnCompensation()
    {
        var provider = new TestPersistenceProvider
        {
            BeforeSave = snapshot =>
            {
                if (snapshot.Properties.ContainsKey("__wf_persistence_compensated_indices__"))
                {
                    throw new IOException("disk full");
                }
            },
        };
        var logger = new CapturingLogger();
        var workflow = WorkflowForge.CreateWorkflow("Cp")
            .AddOperation(new CompensatingStep("Charge", () => Task.CompletedTask, () => Task.CompletedTask))
            .AddOperation(new ThrowingStep("Ship"))
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("Cp", logger);
        foundry.UsePersistence(provider, new PersistenceOptions());
        using var smith = WorkflowForge.CreateSmith();
        smith.EnableCompensationCheckpointing(provider);

        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));

        Assert.Contains(
            logger.Warnings,
            w => w.Message.Contains("Failed to save post-compensation checkpoint", StringComparison.Ordinal));
    }

    private sealed class CompensatingStep : WorkflowOperationBase
    {
        private readonly string _name;
        private readonly Func<Task> _execute;
        private readonly Func<Task> _restore;

        public CompensatingStep(string name, Func<Task> execute, Func<Task> restore)
        {
            _name = name;
            _execute = execute;
            _restore = restore;
        }

        public override string Name => _name;

        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
            => _execute().ContinueWith(_ => (object?)null, cancellationToken);

        public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => _restore();
    }

    private sealed class ThrowingStep : WorkflowOperationBase
    {
        private readonly string _name;

        public ThrowingStep(string name) => _name = name;

        public override string Name => _name;

        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Ship failed");
    }
}