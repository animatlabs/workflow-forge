using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.LifecycleTests;

public class InstanceLifecycleEventsShould
{
    [Fact]
    public async Task FireStartedWaitingSignalReceivedResumedCompletedInOrder_GivenStartThenSignal()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Lifecycle", 1, () => WorkflowForge.CreateWorkflow("Lifecycle")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var transitions = new List<WorkflowInstanceLifecycleEventArgs>();
        runner.Started += (_, e) => transitions.Add(e);
        runner.Waiting += (_, e) => transitions.Add(e);
        runner.SignalReceived += (_, e) => transitions.Add(e);
        runner.Resumed += (_, e) => transitions.Add(e);
        runner.Completed += (_, e) => transitions.Add(e);
        runner.Failed += (_, e) => transitions.Add(e);

        var id = await runner.StartAsync("Lifecycle", 1);
        await runner.SignalAsync(id, "approve", payload: "manager-ok");

        Assert.Equal(
            new[]
            {
                WorkflowInstanceTransition.Started,
                WorkflowInstanceTransition.Waiting,
                WorkflowInstanceTransition.SignalReceived,
                WorkflowInstanceTransition.Resumed,
                WorkflowInstanceTransition.Completed,
            },
            transitions.ConvertAll(t => t.Transition));

        Assert.All(transitions, t => Assert.Equal(id, t.InstanceId));
        Assert.All(transitions, t => Assert.Equal("Lifecycle", t.WorkflowName));
        Assert.All(transitions, t => Assert.Equal(1, t.WorkflowVersion));

        var waiting = transitions[1];
        Assert.Equal("approve", waiting.SignalName);
        Assert.Equal("order-42", waiting.EventKey);

        var signalReceived = transitions[2];
        Assert.Equal("approve", signalReceived.SignalName);
        Assert.Equal("order-42", signalReceived.EventKey);
        Assert.Equal("manager-ok", signalReceived.Payload);

        Assert.Null(transitions[0].SignalName);
        Assert.Null(transitions[4].Exception);
    }

    [Fact]
    public async Task FireResumedWithoutSignalReceived_GivenResumeAsync()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Lifecycle", 1, () => WorkflowForge.CreateWorkflow("Lifecycle")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var transitions = new List<WorkflowInstanceLifecycleEventArgs>();
        runner.Resumed += (_, e) => transitions.Add(e);
        runner.SignalReceived += (_, e) => transitions.Add(e);

        var id = await runner.StartAsync("Lifecycle", 1);
        await runner.ResumeAsync(id);

        var resumed = Assert.Single(transitions);
        Assert.Equal(WorkflowInstanceTransition.Resumed, resumed.Transition);
        Assert.Equal(id, resumed.InstanceId);
    }

    [Fact]
    public async Task FireWaitingPerPublish_GivenPublishFanOut()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Fanout", 1, () => WorkflowForge.CreateWorkflow("Fanout")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "batch-7"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var resumed = new List<WorkflowInstanceLifecycleEventArgs>();
        runner.Resumed += (_, e) => resumed.Add(e);

        var first = await runner.StartAsync("Fanout", 1);
        var second = await runner.StartAsync("Fanout", 1);
        await runner.PublishSignalAsync("approve", "batch-7");

        Assert.Equal(2, resumed.Count);
        Assert.Contains(resumed, e => e.InstanceId == first);
        Assert.Contains(resumed, e => e.InstanceId == second);
        Assert.All(resumed, e => Assert.Equal("batch-7", e.EventKey));
    }

    [Fact]
    public async Task FireFailedWithException_GivenFailingWorkflow()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Boom", 1, () => WorkflowForge.CreateWorkflow("Boom")
            .AddOperation("Explode", (_, _) => throw new InvalidOperationException("workflow exploded"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        WorkflowInstanceLifecycleEventArgs? failedArgs = null;
        runner.Failed += (_, e) => failedArgs = e;

        // The run itself still fails loudly; the event only observes the transition.
        await Assert.ThrowsAnyAsync<Exception>(() => runner.StartAsync("Boom", 1));

        Assert.NotNull(failedArgs);
        Assert.Equal(WorkflowInstanceTransition.Failed, failedArgs!.Transition);
        Assert.Equal("Boom", failedArgs.WorkflowName);
        Assert.NotNull(failedArgs.Exception);
    }

    [Fact]
    public async Task IsolateHandlerExceptions_GivenThrowingHandler()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Isolated", 1, () => WorkflowForge.CreateWorkflow("Isolated")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var secondHandlerInvoked = false;
        runner.Completed += (_, _) => throw new InvalidOperationException("observer exploded");
        runner.Completed += (_, _) => secondHandlerInvoked = true;

        var id = await runner.StartAsync("Isolated", 1);
        await runner.SignalAsync(id, "approve");

        var record = await runner.TryGetAsync(id);
        Assert.True(secondHandlerInvoked);
        Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
    }
}
