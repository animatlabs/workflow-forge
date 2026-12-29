using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ConcurrencyTests;

public class ResumeConcurrencyShould
{
    [Fact]
    public async Task ExecuteWorkflowOnce_GivenTwoResumesObservingTheSameVersion()
    {
        var runAttempts = 0;
        var workStarted = new TaskCompletionSource<bool>();
        var provider = new GatedSavePersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("Resumable", 1, () => WorkflowForge.CreateWorkflow("Resumable")
            .AddOperation("Work", async (_, ct) =>
            {
                if (Interlocked.Increment(ref runAttempts) == 1)
                {
                    workStarted.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, ct);
                }
            })
            .AddOperation("Done", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        var run = runner.StartAsync("Resumable", 1, instanceId: id, cancellationToken: cts.Token);

        await workStarted.Task;
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal(WorkflowInstanceStatus.Interrupted, (await runner.TryGetAsync(id))!.Status);

        provider.Arm();
        var resume1 = runner.ResumeAsync(id);
        var resume2 = runner.ResumeAsync(id);
        var bothSavesArrived = Task.WhenAll(provider.FirstSaveArrived, provider.SecondSaveArrived);
        var firstToFinish = await Task.WhenAny(bothSavesArrived, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.Same(bothSavesArrived, firstToFinish);
        provider.Release();

        var failures = new List<Exception>();
        foreach (var resume in new[] { resume1, resume2 })
        {
            try
            {
                await resume;
            }
            catch (Exception ex)
            {
                failures.Add(ex);
            }
        }

        Assert.Equal(2, runAttempts);
        Assert.Single(failures);
        var conflict = Assert.IsType<InvalidOperationException>(failures[0]);
        Assert.Contains("Concurrent update detected", conflict.Message);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(id))!.Status);
    }
}
