using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Process-local <see cref="IWorkflowPersistenceProvider"/> for tests, samples, and single-node hosts.
    /// Implements <see cref="IWorkflowPersistenceConditionalSave"/> for optimistic concurrency and
    /// <see cref="IWorkflowInstanceQuery"/> for signal-addressed lookup of waiting instances.
    /// </summary>
    public sealed class InMemoryWorkflowPersistenceProvider
        : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave, IWorkflowInstanceQuery
    {
        private readonly ConcurrentDictionary<(Guid Foundry, Guid Workflow), Entry> _entries = new();

        // Reserved snapshot keys written by WorkflowForge.Extensions.Instances. The literals must
        // match InstanceSnapshotKeys in that extension; its integration tests pin the two together.
        private const string StatusKey = "__wf_instance_status__";
        private const string ExpectedSignalKey = "__wf_instance_expected_signal__";
        private const string ExpectedEventKeyKey = "__wf_instance_expected_event_key__";
        private const string WaitingStatus = "Waiting";

        /// <inheritdoc />
        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var key = (snapshot.FoundryExecutionId, snapshot.WorkflowId);
            _entries.AddOrUpdate(
                key,
                _ => new Entry { Snapshot = Clone(snapshot), Version = 1 },
                // Replace rather than mutate: TrySaveIfVersionAsync compares entries by reference,
                // so an in-place update would let its CAS succeed against a concurrently saved entry.
                (_, existing) => new Entry { Snapshot = Clone(snapshot), Version = existing.Version + 1 });

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_entries.TryGetValue((foundryExecutionId, workflowId), out var entry))
            {
                return Task.FromResult<WorkflowExecutionSnapshot?>(Clone(entry.Snapshot));
            }

            return Task.FromResult<WorkflowExecutionSnapshot?>(null);
        }

        /// <inheritdoc />
        public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _entries.TryRemove((foundryExecutionId, workflowId), out _);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<bool> TrySaveIfVersionAsync(
            WorkflowExecutionSnapshot snapshot,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var key = (snapshot.FoundryExecutionId, snapshot.WorkflowId);

            for (var attempt = 0; attempt < 8; attempt++)
            {
                if (!_entries.TryGetValue(key, out var existing))
                {
                    if (expectedVersion != 0)
                    {
                        return Task.FromResult(false);
                    }

                    var created = new Entry { Snapshot = Clone(snapshot), Version = 1 };
                    if (_entries.TryAdd(key, created))
                    {
                        return Task.FromResult(true);
                    }

                    continue;
                }

                if (existing.Version != expectedVersion)
                {
                    return Task.FromResult(false);
                }

                var replacement = new Entry { Snapshot = Clone(snapshot), Version = expectedVersion + 1 };
                if (_entries.TryUpdate(key, replacement, existing))
                {
                    return Task.FromResult(true);
                }
            }

            return Task.FromResult(false);
        }

        /// <summary>
        /// Returns the current stored version for a key, or <c>0</c> when none exists.
        /// </summary>
        public long GetStoredVersion(Guid foundryExecutionId, Guid workflowId)
        {
            return _entries.TryGetValue((foundryExecutionId, workflowId), out var entry) ? entry.Version : 0;
        }

        /// <inheritdoc />
        public Task<long> GetStoredVersionAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(GetStoredVersion(foundryExecutionId, workflowId));
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<Guid>> FindWaitingAsync(
            string? signalName = null,
            string? eventKey = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matches = new List<Guid>();
            foreach (var entry in _entries)
            {
                var properties = entry.Value.Snapshot.Properties;
                if (!TryReadString(properties, StatusKey, out var status)
                    || !string.Equals(status, WaitingStatus, StringComparison.Ordinal))
                {
                    continue;
                }

                if (signalName == null)
                {
                    matches.Add(entry.Key.Foundry);
                    continue;
                }

                if (!TryReadString(properties, ExpectedSignalKey, out var expectedSignal)
                    || !string.Equals(expectedSignal, signalName, StringComparison.Ordinal))
                {
                    continue;
                }

                TryReadString(properties, ExpectedEventKeyKey, out var expectedKey);
                if (!string.Equals(expectedKey, eventKey, StringComparison.Ordinal))
                {
                    continue;
                }

                matches.Add(entry.Key.Foundry);
            }

            return Task.FromResult<IReadOnlyList<Guid>>(matches);
        }

        private static bool TryReadString(Dictionary<string, object?> properties, string key, out string? value)
        {
            if (!properties.TryGetValue(key, out var raw) || raw == null)
            {
                value = null;
                return false;
            }

            // JsonElement(string).ToString() returns the unquoted string, so snapshots that passed
            // through a JSON serializer still match.
            value = raw as string ?? raw.ToString();
            return value != null;
        }

        private static WorkflowExecutionSnapshot Clone(WorkflowExecutionSnapshot source)
        {
            var properties = new Dictionary<string, object?>(source.Properties.Count);
            foreach (var pair in source.Properties)
            {
                properties[pair.Key] = CloneValue(pair.Value);
            }

            return new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = source.FoundryExecutionId,
                WorkflowId = source.WorkflowId,
                WorkflowName = source.WorkflowName,
                NextOperationIndex = source.NextOperationIndex,
                Properties = properties,
            };
        }

        /// <summary>
        /// Clones the mutable collection shapes callers commonly place in snapshots. Arbitrary
        /// reference types are left as-is because the provider cannot safely clone unknown object
        /// graphs; the contract is that snapshot values must not be mutated after saving.
        /// </summary>
        private static object? CloneValue(object? value)
        {
            switch (value)
            {
                case null:
                    return null;
                case string:
                case ValueType:
                    return value;
                case Array array when array.Rank == 1:
                    var elementType = array.GetType().GetElementType()!;
                    var arrayCopy = Array.CreateInstance(elementType, array.Length);
                    for (var i = 0; i < array.Length; i++)
                    {
                        arrayCopy.SetValue(CloneValue(array.GetValue(i)), i);
                    }

                    return arrayCopy;
                case System.Collections.IDictionary dictionary
                    when value.GetType().IsGenericType
                        && value.GetType().GetGenericTypeDefinition() == typeof(Dictionary<,>):
                    var dictionaryCopy = (System.Collections.IDictionary)Activator.CreateInstance(value.GetType())!;
                    foreach (System.Collections.DictionaryEntry entry in dictionary)
                    {
                        dictionaryCopy[entry.Key] = CloneValue(entry.Value);
                    }

                    return dictionaryCopy;
                case System.Collections.IList list
                    when value.GetType().IsGenericType
                        && value.GetType().GetGenericTypeDefinition() == typeof(List<>):
                    var listCopy = (System.Collections.IList)Activator.CreateInstance(value.GetType())!;
                    foreach (var item in list)
                    {
                        listCopy.Add(CloneValue(item));
                    }

                    return listCopy;
                default:
                    return value;
            }
        }

        private sealed class Entry
        {
            public WorkflowExecutionSnapshot Snapshot { get; set; } = null!;

            public long Version { get; set; }
        }
    }
}