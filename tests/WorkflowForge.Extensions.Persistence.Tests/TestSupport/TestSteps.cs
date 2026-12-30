using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;

namespace WorkflowForge.Extensions.Persistence.Tests.TestSupport;

/// <summary>A step with no restore logic. The callback receives the attempt number, starting at 1.</summary>
internal sealed class PlainStep : WorkflowOperationBase
{
    private readonly Action<int> _onExecute;

    public PlainStep(string name, Action<int>? onExecute = null)
    {
        Name = name;
        _onExecute = onExecute ?? (_ => { });
    }

    public override string Name { get; }

    public int Executions { get; private set; }

    protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
    {
        Executions++;
        _onExecute(Executions);
        return Task.FromResult<object?>(null);
    }
}

/// <summary>A step that can be undone. Balance is the number of charges not refunded.</summary>
internal sealed class ChargeStep : WorkflowOperationBase
{
    private readonly Action<int> _onExecute;

    public ChargeStep(Action<int>? onExecute = null)
    {
        _onExecute = onExecute ?? (_ => { });
    }

    public override string Name => "Charge";

    public int Executions { get; private set; }

    public int Balance { get; private set; }

    protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
    {
        Executions++;
        _onExecute(Executions);
        Balance++;
        return Task.FromResult<object?>(null);
    }

    public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
    {
        Balance--;
        return Task.CompletedTask;
    }
}
