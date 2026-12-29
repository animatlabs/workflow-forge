using System;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Extension methods to enable persistence using a user-provided provider.
    /// </summary>
    public static class PersistenceExtensions
    {
        /// <summary>
        /// Adds persistence checkpoints after each operation using the provided persistence provider with options.
        /// Restores foundry properties and skips already-completed operations when resuming.
        /// </summary>
        /// <param name="foundry">The foundry to enable persistence on.</param>
        /// <param name="provider">The persistence provider that manages snapshots.</param>
        /// <param name="options">Configuration options for persistence behavior.</param>
        /// <returns>The same <see cref="IWorkflowFoundry"/> for fluent chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="foundry"/> or <paramref name="provider"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when persistence middleware is already registered on the foundry.</exception>
        public static IWorkflowFoundry UsePersistence(
            this IWorkflowFoundry foundry,
            IWorkflowPersistenceProvider provider,
            PersistenceOptions? options = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (provider == null)
                throw new ArgumentNullException(nameof(provider));

            options ??= new PersistenceOptions();

            if (!options.Enabled)
            {
                foundry.Logger.LogInformation("Persistence middleware is disabled via configuration");
                return foundry;
            }

            if (foundry.Properties.TryGetValue(PersistenceMiddleware.MiddlewareRegisteredKey, out var already) && already is true)
            {
                throw new InvalidOperationException(
                    "Persistence middleware is already registered on this foundry. Call UsePersistence only once per foundry.");
            }

            foundry.Properties[PersistenceMiddleware.MiddlewareRegisteredKey] = true;
            foundry.AddMiddleware(new PersistenceMiddleware(provider, options));
            return foundry;
        }

        /// <summary>
        /// Binds stable snapshot lookup keys on the foundry before the first operation runs.
        /// Bound keys take precedence over the keys <see cref="PersistenceMiddleware"/> would otherwise derive.
        /// They must match <see cref="PersistenceOptions.InstanceId"/> and <see cref="PersistenceOptions.WorkflowKey"/> when those are set.
        /// </summary>
        /// <param name="foundry">The foundry whose snapshot keys are set.</param>
        /// <param name="foundryKey">Stable foundry execution identifier for <see cref="IWorkflowPersistenceProvider.TryLoadAsync"/>.</param>
        /// <param name="workflowKey">Stable workflow identifier for snapshot lookup.</param>
        /// <returns>The same <see cref="IWorkflowFoundry"/> for fluent chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="foundry"/> is null.</exception>
        public static IWorkflowFoundry BindPersistenceSnapshotKeys(
            this IWorkflowFoundry foundry,
            Guid foundryKey,
            Guid workflowKey)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            foundry.Properties[PersistenceMiddleware.SnapshotFoundryKey] = foundryKey;
            foundry.Properties[PersistenceMiddleware.SnapshotWorkflowKey] = workflowKey;
            foundry.Properties[PersistenceMiddleware.SnapshotKeysBoundFlag] = true;
            return foundry;
        }
    }
}
