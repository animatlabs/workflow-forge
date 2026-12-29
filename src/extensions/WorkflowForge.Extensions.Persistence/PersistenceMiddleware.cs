using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Persists and resumes workflow execution by checkpointing after each operation via a user-provided provider.
    /// The current operation position comes from <see cref="FoundryPropertyKeys.CurrentOperationIndex"/>, which the
    /// foundry sets before each middleware invocation. The snapshot is loaded once per run and cached on the
    /// foundry, so a run costs one provider load regardless of its length. Safe for nested workflows because each
    /// foundry has its own property dictionary.
    /// </summary>
    public sealed class PersistenceMiddleware : IWorkflowOperationMiddleware
    {
        private readonly IWorkflowPersistenceProvider _provider;
        private readonly Guid? _precomputedInstanceId;
        private readonly Guid? _precomputedWorkflowKey;
        private readonly bool _persistOnOperationComplete = true;
        private readonly bool _persistOnWorkflowComplete = true;
        private readonly bool _persistOnFailure = true;
        private readonly bool _deleteSnapshotOnWorkflowComplete = true;

        /// <summary>
        /// Internal property key used to flag that persistence middleware is already registered on the foundry.
        /// Run-scoped: it is never persisted into snapshots, so a resumed foundry can register persistence again.
        /// </summary>
        internal const string MiddlewareRegisteredKey = "__wf_persistence_middleware_registered__";

        /// <summary>
        /// Internal property key used to flag that snapshot state has been restored.
        /// </summary>
        internal const string RestoredFlagKey = "__wf_persistence_restored__";

        /// <summary>Resolved snapshot lookup key (stable instance id) for this foundry session.</summary>
        internal const string SnapshotFoundryKey = "__wf_persistence_snapshot_foundry_key__";

        /// <summary>Resolved snapshot lookup key (workflow id) for this foundry session.</summary>
        internal const string SnapshotWorkflowKey = "__wf_persistence_snapshot_workflow_key__";

        /// <summary>Marks the snapshot keys as chosen by the caller rather than derived by this middleware.</summary>
        internal const string SnapshotKeysBoundFlag = "__wf_persistence_snapshot_keys_bound__";

        /// <summary>Internal property key caching the snapshot loaded at the start of the current run.</summary>
        internal const string LoadedSnapshotKey = "__wf_persistence_loaded_snapshot__";

        /// <summary>Foundry service key for the lease-end flush that corrects the failure checkpoint after compensation.</summary>
        internal const string FailureFlushServiceKey = "__wf_persistence_failure_flush__";

        /// <summary>
        /// Initializes a new instance of the <see cref="PersistenceMiddleware"/> class.
        /// </summary>
        /// <param name="provider">The persistence provider that saves, loads, and deletes workflow snapshots.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is null.</exception>
        public PersistenceMiddleware(IWorkflowPersistenceProvider provider)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PersistenceMiddleware"/> class with options for stable keys.
        /// </summary>
        /// <param name="provider">The persistence provider.</param>
        /// <param name="options">Options controlling stable keys for cross-process resume.</param>
        public PersistenceMiddleware(IWorkflowPersistenceProvider provider, PersistenceOptions options)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            if (options == null)
                throw new ArgumentNullException(nameof(options));

            if (!string.IsNullOrWhiteSpace(options.InstanceId))
            {
                _precomputedInstanceId = DeterministicGuid(options.InstanceId!);
            }

            if (!string.IsNullOrWhiteSpace(options.WorkflowKey))
            {
                _precomputedWorkflowKey = DeterministicGuid(options.WorkflowKey!);
            }

            _persistOnOperationComplete = options.PersistOnOperationComplete;
            _persistOnWorkflowComplete = options.PersistOnWorkflowComplete;
            _persistOnFailure = options.PersistOnFailure;
            _deleteSnapshotOnWorkflowComplete = options.DeleteSnapshotOnWorkflowComplete;
        }

        /// <summary>
        /// Executes an operation within the persistence pipeline. Restores state when available,
        /// skips operations that were already completed, and checkpoints after successful execution.
        /// The current operation index is read from <see cref="FoundryPropertyKeys.CurrentOperationIndex"/>
        /// which the foundry sets before each middleware invocation.
        /// </summary>
        /// <param name="operation">The operation being executed.</param>
        /// <param name="foundry">The foundry execution context.</param>
        /// <param name="inputData">The input data for the operation.</param>
        /// <param name="next">Delegate to invoke the next middleware/operation.</param>
        /// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
        /// <returns>The operation result or the passthrough input when the step is skipped.</returns>
        /// <exception cref="WorkflowPersistenceResumeBlockedException">Thrown when a loaded snapshot records that compensation failed and execution must not resume.</exception>
        public async Task<object?> ExecuteAsync(
            IWorkflowOperation operation,
            IWorkflowFoundry foundry,
            object? inputData,
            Func<CancellationToken, Task<object?>> next,
            CancellationToken cancellationToken = default)
        {
            var workflow = foundry.CurrentWorkflow;
            if (workflow == null)
            {
                return await next(cancellationToken).ConfigureAwait(false);
            }

            var currentIndex = GetCurrentOperationIndex(foundry);
            var (foundryKey, workflowKey) = ResolveKeys(foundry, workflow);
            foundry.Properties[SnapshotFoundryKey] = foundryKey;
            foundry.Properties[SnapshotWorkflowKey] = workflowKey;

            var snapshot = await LoadSnapshotOncePerRunAsync(foundry, foundryKey, workflowKey, currentIndex, cancellationToken).ConfigureAwait(false);
            if (currentIndex == 0)
            {
                // A new run supersedes the previous run's pending flush: whatever this run does next
                // (pause, complete, or fail and re-arm) decides the stored checkpoint.
                DisarmFailureCheckpointFlush(foundry);
                WorkflowPersistenceResumeBlockedException.ThrowIfSnapshotBlocked(snapshot);
            }

            // Steps below this index already finished, except those that compensation undid.
            // Restore at currentIndex 0 too: a first-operation failure or pause checkpoints at
            // index 0 and must not lose the properties captured with it.
            var finishedIndex = snapshot?.NextOperationIndex ?? 0;
            if (snapshot != null && (finishedIndex > currentIndex || currentIndex == 0))
            {
                ApplyRestoredSnapshotIfNeeded(foundry, snapshot);
            }

            var (shouldSkip, skippedOutput) = TryGetSkippedOperationOutput(snapshot, foundry, operation, currentIndex, inputData);
            if (shouldSkip)
            {
                if (currentIndex + 1 >= workflow.Operations.Count)
                {
                    // Every operation was skipped, so the run is complete without executing anything.
                    DisarmFailureCheckpointFlush(foundry);
                }

                return skippedOutput;
            }

            object? result;
            try
            {
                result = await next(cancellationToken).ConfigureAwait(false);
            }
            catch (WorkflowPausedException)
            {
                // A paused workflow continues from this checkpoint, so it is always saved and a storage error is reported.
                await SaveSnapshotAsync(
                    foundryKey, workflowKey, workflow, foundry, Math.Max(currentIndex, finishedIndex), CancellationToken.None).ConfigureAwait(false);

                throw;
            }
            catch (Exception)
            {
                if (_persistOnFailure)
                {
                    // NextOperationIndex stays at the failed operation so a resume re-runs it.
                    await TrySaveFailureSnapshotAsync(
                        foundryKey, workflowKey, workflow, foundry, Math.Max(currentIndex, finishedIndex)).ConfigureAwait(false);

                    // Compensation runs after this pipeline unwinds and records what it undid on the foundry.
                    // Arm a lease-end flush so the stored checkpoint reflects that post-compensation state.
                    // The in-flight index is recorded now: the foundry never marks a cancellation as a
                    // failure, so the flush must not fall back to the end of the workflow.
                    // Instance orchestration (WorkflowInstanceRunner) owns its snapshot after the run —
                    // it rewrites status and guards writes with conditional saves — so it must stay the
                    // last writer.
                    if (!IsInstanceOrchestration(foundry))
                    {
                        ArmFailureCheckpointFlush(foundry, workflow, Math.Max(currentIndex, finishedIndex));
                    }
                }

                throw;
            }

            PersistenceCompensationState.RemoveCompensatedIndex(foundry, currentIndex);
            await CheckpointAndCleanupAsync(
                foundryKey, workflowKey, workflow, foundry, currentIndex, Math.Max(currentIndex + 1, finishedIndex)).ConfigureAwait(false);

            return result;
        }

        private async Task<WorkflowExecutionSnapshot?> LoadSnapshotOncePerRunAsync(
            IWorkflowFoundry foundry,
            Guid foundryKey,
            Guid workflowKey,
            int currentIndex,
            CancellationToken cancellationToken)
        {
            // The first operation of a run refreshes the cache; later operations reuse it, so a run
            // costs one provider load instead of one per operation.
            if (currentIndex == 0 || !foundry.Properties.TryGetValue(LoadedSnapshotKey, out var cached))
            {
                var loaded = await _provider.TryLoadAsync(foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
                foundry.Properties[LoadedSnapshotKey] = loaded;
                return loaded;
            }

            return cached as WorkflowExecutionSnapshot;
        }

        private static bool IsInstanceOrchestration(IWorkflowFoundry foundry)
        {
            return foundry.Properties.TryGetValue(PersistenceOrchestrationMarkers.InstanceOrchestration, out var value)
                && value switch
                {
                    bool b => b,
                    string s => string.Equals(s, "true", StringComparison.OrdinalIgnoreCase),
                    _ => false
                };
        }

        private void ArmFailureCheckpointFlush(IWorkflowFoundry foundry, IWorkflow workflow, int inFlightNextIndex)
        {
            if (!foundry.Services.TryGet(FailureFlushServiceKey, out FailureCheckpointFlush? existing) || existing == null)
            {
                existing = new FailureCheckpointFlush(_provider, foundry);
                foundry.Services.Set(FailureFlushServiceKey, existing);
            }

            existing.Arm(workflow, inFlightNextIndex);
        }

        private static void DisarmFailureCheckpointFlush(IWorkflowFoundry foundry)
        {
            if (foundry.Services.TryGet(FailureFlushServiceKey, out FailureCheckpointFlush? flush) && flush != null)
            {
                flush.Disarm();
            }
        }

        private static int GetCurrentOperationIndex(IWorkflowFoundry foundry)
        {
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.CurrentOperationIndex, out var indexObj) && indexObj is int idx)
            {
                return idx;
            }

            return 0;
        }

        private static (bool shouldSkip, object? output) TryGetSkippedOperationOutput(
            WorkflowExecutionSnapshot? snapshot,
            IWorkflowFoundry foundry,
            IWorkflowOperation operation,
            int currentIndex,
            object? inputData)
        {
            if (snapshot == null || snapshot.NextOperationIndex <= currentIndex)
            {
                return (false, null);
            }

            if (PersistenceCompensationState.IsCompensatedOperationIndex(snapshot, currentIndex))
            {
                return (false, null);
            }

            var outputKey = string.Format(FoundryPropertyKeys.OperationOutputFormat, currentIndex, operation.Name);
            if (foundry.Properties.TryGetValue(outputKey, out var storedOutput))
            {
                return (true, storedOutput);
            }

            return (true, inputData);
        }

        private static void ApplyRestoredSnapshotIfNeeded(IWorkflowFoundry foundry, WorkflowExecutionSnapshot snapshot)
        {
            if (foundry.Properties.ContainsKey(RestoredFlagKey))
            {
                return;
            }

            PersistenceSnapshotProperties.RestoreTo(foundry, snapshot);
            foundry.Properties[RestoredFlagKey] = true;
        }

        private async Task CheckpointAndCleanupAsync(
            Guid foundryKey,
            Guid workflowKey,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            int currentIndex,
            int nextIndex)
        {
            // The step has finished, so record it even if the caller cancels now. Losing this
            // checkpoint would repeat the step, and its side effects, on resume.
            var isFinalOperation = currentIndex + 1 >= workflow.Operations.Count;
            var shouldSave = isFinalOperation ? _persistOnWorkflowComplete : _persistOnOperationComplete;

            if (shouldSave)
            {
                await SaveSnapshotAsync(foundryKey, workflowKey, workflow, foundry, nextIndex, CancellationToken.None).ConfigureAwait(false);
            }

            if (isFinalOperation && _deleteSnapshotOnWorkflowComplete)
            {
                await _provider.DeleteAsync(foundryKey, workflowKey, CancellationToken.None).ConfigureAwait(false);
            }

            if (isFinalOperation)
            {
                // The workflow completed; a lease-end flush must not write a failure checkpoint over the
                // completed (or deleted) one.
                DisarmFailureCheckpointFlush(foundry);
            }
        }

        private async Task TrySaveFailureSnapshotAsync(
            Guid foundryKey,
            Guid workflowKey,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            int nextOperationIndex)
        {
            try
            {
                await SaveSnapshotAsync(
                    foundryKey, workflowKey, workflow, foundry, nextOperationIndex, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception saveError)
            {
                // The caller needs the step's own error, not the storage error.
                foundry.Logger.LogError(saveError, "Failed to save the failure checkpoint");
            }
        }

        private Task SaveSnapshotAsync(
            Guid foundryKey,
            Guid workflowKey,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            int nextOperationIndex,
            CancellationToken cancellationToken)
        {
            var snapshot = new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = foundryKey,
                WorkflowId = workflowKey,
                WorkflowName = workflow.Name,
                NextOperationIndex = nextOperationIndex,
                Properties = PersistenceSnapshotProperties.CloneFromFoundry(foundry.Properties)
            };

            return _provider.SaveAsync(snapshot, cancellationToken);
        }

        private (Guid foundryKey, Guid workflowKey) ResolveKeys(IWorkflowFoundry foundry, IWorkflow workflow)
        {
            if (TryGetBoundKeys(foundry, out var boundFoundryKey, out var boundWorkflowKey))
            {
                ThrowIfKeysConflict(_precomputedInstanceId, boundFoundryKey, nameof(PersistenceOptions.InstanceId));
                ThrowIfKeysConflict(_precomputedWorkflowKey, boundWorkflowKey, nameof(PersistenceOptions.WorkflowKey));
                return (boundFoundryKey, boundWorkflowKey);
            }

            var foundryKey = _precomputedInstanceId ?? foundry.ExecutionId;
            var workflowKey = _precomputedWorkflowKey ?? workflow.Id;

            return (foundryKey, workflowKey);
        }

        private static bool TryGetBoundKeys(IWorkflowFoundry foundry, out Guid foundryKey, out Guid workflowKey)
        {
            foundryKey = Guid.Empty;
            workflowKey = Guid.Empty;
            return foundry.Properties.ContainsKey(SnapshotKeysBoundFlag)
                && foundry.Properties.TryGetValue(SnapshotFoundryKey, out var rawFoundryKey)
                && PersistedValueReader.TryReadGuid(rawFoundryKey, out foundryKey)
                && foundry.Properties.TryGetValue(SnapshotWorkflowKey, out var rawWorkflowKey)
                && PersistedValueReader.TryReadGuid(rawWorkflowKey, out workflowKey);
        }

        private static void ThrowIfKeysConflict(Guid? optionKey, Guid boundKey, string optionName)
        {
            if (optionKey.HasValue && optionKey.Value != boundKey)
            {
                throw new InvalidOperationException(
                    $"PersistenceOptions.{optionName} produces a different snapshot key from the one bound to this foundry. " +
                    "Set only one of them, or make them match, so that saved progress can be found again.");
            }
        }

        private static Guid DeterministicGuid(string input)
        {
            // SHA1 is used purely to derive a stable GUID from a caller-supplied key string; it is
            // NOT used for any security/cryptographic purpose. The algorithm must stay stable so
            // persisted snapshot keys remain resolvable across versions, so it is intentionally SHA1.
#pragma warning disable S4790 // "Use a stronger hashing algorithm" — not applicable, see above.
            using var sha1 = System.Security.Cryptography.SHA1.Create();
#pragma warning restore S4790
            var bytes = System.Text.Encoding.UTF8.GetBytes(input);
            var hash = sha1.ComputeHash(bytes);
            var guidBytes = new byte[16];
            Array.Copy(hash, guidBytes, 16);
            return new Guid(guidBytes);
        }
    }
}