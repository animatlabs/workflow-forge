using System;
using System.Runtime.CompilerServices;
using System.Threading;
using WorkflowForge.Abstractions;
using WorkflowForge.Events;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Smith-level persistence hooks that run outside operation middleware (for example after compensation).
    /// </summary>
    public static class PersistenceSmithExtensions
    {
        private static readonly ConditionalWeakTable<IWorkflowSmith, CompensationCheckpointSubscription> Subscriptions =
            new();

        // Serializes check-and-add on Subscriptions: ConcurrentWeakTable operations are individually
        // thread-safe, but TryGetValue followed by Add is not atomic, and concurrent registration
        // with the same provider must converge instead of throwing ArgumentException.
        private static readonly object SubscriptionLock = new();

        /// <summary>
        /// Saves an updated checkpoint when compensation completes so resume respects undone steps.
        /// Calling it again with the same provider has no effect.
        /// </summary>
        /// <param name="smith">The smith whose compensation-completed event is observed.</param>
        /// <param name="provider">The persistence provider used to write the post-compensation snapshot.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="smith"/> or <paramref name="provider"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the smith already writes checkpoints to a different provider.</exception>
        /// <remarks>
        /// The compensation-completed handler runs synchronously before <see cref="IWorkflowSmith"/> returns from
        /// <c>ForgeAsync</c>, so the checkpoint is written before callers observe failure. Checkpoint failures are
        /// logged on the foundry logger; they do not throw to the compensation handler.
        /// </remarks>
        public static void EnableCompensationCheckpointing(
            this IWorkflowSmith smith,
            IWorkflowPersistenceProvider provider)
        {
            if (smith == null)
                throw new ArgumentNullException(nameof(smith));
            if (provider == null)
                throw new ArgumentNullException(nameof(provider));

            lock (SubscriptionLock)
            {
                if (Subscriptions.TryGetValue(smith, out var existing))
                {
                    if (!ReferenceEquals(existing.Provider, provider))
                    {
                        throw new InvalidOperationException(
                            "This smith already writes compensation checkpoints to a different persistence provider. Use one smith per provider.");
                    }

                    return;
                }

                Subscriptions.Add(smith, new CompensationCheckpointSubscription(smith, provider));
            }
        }

        private sealed class CompensationCheckpointSubscription
        {
            internal IWorkflowPersistenceProvider Provider { get; }

            public CompensationCheckpointSubscription(
                IWorkflowSmith smith,
                IWorkflowPersistenceProvider provider)
            {
                Provider = provider;
                smith.CompensationCompleted += OnCompensationCompleted;
            }

            private void OnCompensationCompleted(object? sender, CompensationCompletedEventArgs args)
            {
                var foundry = args.Foundry;
                var workflow = foundry.CurrentWorkflow;
                if (workflow == null)
                {
                    return;
                }

                try
                {
                    // CompensationCompleted is raised synchronously; block until the provider persists so recovery
                    // cannot observe a stale snapshot when ForgeAsync returns.
                    PersistenceSnapshotWriter.SaveFoundryStateAsync(
                            Provider,
                            workflow,
                            foundry,
                            CancellationToken.None)
                        .ConfigureAwait(false)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (Exception ex)
                {
                    foundry.Logger.LogWarning(ex, "Failed to save post-compensation checkpoint");
                }
            }
        }
    }
}