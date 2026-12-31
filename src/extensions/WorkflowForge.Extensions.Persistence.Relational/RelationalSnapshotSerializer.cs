using System;
using System.Collections.Generic;
using System.Text.Json;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence.Relational
{
    /// <summary>
    /// Serializes <see cref="WorkflowExecutionSnapshot"/> instances to typed JSON for relational
    /// storage. Each property value is stored together with its assembly-qualified .NET type, so a
    /// loaded snapshot carries the same value types it had before the checkpoint: an <c>int</c>
    /// stays an <c>int</c>, a <c>List&lt;string&gt;</c> stays a list, and a <c>JsonElement</c>
    /// stays a <c>JsonElement</c> (the Instances extension reads those back out of snapshots).
    /// Values that cannot be represented fail explicitly rather than being silently converted to strings.
    /// </summary>
    internal static class RelationalSnapshotSerializer
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General);

        /// <summary>
        /// Serializes a snapshot, including per-property type information.
        /// </summary>
        /// <param name="snapshot">Snapshot to serialize. Must not be null.</param>
        /// <returns>The JSON document to store in the snapshots table.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
        public static string Serialize(WorkflowExecutionSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var dto = new SnapshotDto
            {
                FoundryExecutionId = snapshot.FoundryExecutionId,
                WorkflowId = snapshot.WorkflowId,
                WorkflowName = snapshot.WorkflowName,
                NextOperationIndex = snapshot.NextOperationIndex,
                Properties = SerializeProperties(snapshot.Properties),
            };
            return JsonSerializer.Serialize(dto, JsonOptions);
        }

        /// <summary>
        /// Deserializes a snapshot written by <see cref="Serialize"/>.
        /// </summary>
        /// <param name="json">The stored JSON document.</param>
        /// <returns>The snapshot with properties restored to their original .NET types where possible.</returns>
        /// <exception cref="ArgumentException"><paramref name="json"/> is null or whitespace.</exception>
        /// <exception cref="JsonException">The document is not a serialized snapshot.</exception>
        public static WorkflowExecutionSnapshot Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Snapshot JSON is required.", nameof(json));
            }

            var dto = JsonSerializer.Deserialize<SnapshotDto>(json, JsonOptions)
                ?? throw new JsonException("Snapshot JSON deserialized to null.");

            return new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = dto.FoundryExecutionId,
                WorkflowId = dto.WorkflowId,
                WorkflowName = dto.WorkflowName ?? string.Empty,
                NextOperationIndex = dto.NextOperationIndex,
                Properties = DeserializeProperties(dto.Properties),
            };
        }

        private static Dictionary<string, PersistedProperty> SerializeProperties(
            Dictionary<string, object?> properties)
        {
            var persisted = new Dictionary<string, PersistedProperty>(properties.Count);
            foreach (var pair in properties)
            {
                if (pair.Value is null)
                {
                    persisted[pair.Key] = new PersistedProperty();
                    continue;
                }

                var type = pair.Value.GetType();
                try
                {
                    persisted[pair.Key] = new PersistedProperty
                    {
                        TypeName = type.AssemblyQualifiedName,
                        Json = JsonSerializer.Serialize(pair.Value, type, JsonOptions),
                    };
                }
                catch (Exception ex) when (ex is NotSupportedException or JsonException)
                {
                    throw new InvalidOperationException(
                        $"Snapshot property '{pair.Key}' of type '{type.FullName}' cannot be serialized without data loss.", ex);
                }
            }

            return persisted;
        }

        private static Dictionary<string, object?> DeserializeProperties(
            Dictionary<string, PersistedProperty>? properties)
        {
            var restored = new Dictionary<string, object?>();
            if (properties == null)
            {
                return restored;
            }

            foreach (var pair in properties)
            {
                var entry = pair.Value;
                if (entry is null)
                {
                    continue;
                }

                if (entry.TypeName is null)
                {
                    // Written without type information (lossy fallback or explicit null).
                    restored[pair.Key] = entry.Json;
                    continue;
                }

                var type = Type.GetType(entry.TypeName, throwOnError: false);
                if (type == null)
                    throw new InvalidOperationException($"Snapshot property '{pair.Key}' has unavailable type '{entry.TypeName}'.");
                if (entry.Json is null)
                    throw new JsonException($"Snapshot property '{pair.Key}' is missing its serialized value.");

                try
                {
                    restored[pair.Key] = JsonSerializer.Deserialize(entry.Json, type, JsonOptions);
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException($"Snapshot property '{pair.Key}' could not be restored as '{entry.TypeName}'.", ex);
                }
            }

            return restored;
        }

        private sealed class SnapshotDto
        {
            public Guid FoundryExecutionId { get; set; }

            public Guid WorkflowId { get; set; }

            public string? WorkflowName { get; set; }

            public int NextOperationIndex { get; set; }

            public Dictionary<string, PersistedProperty>? Properties { get; set; }
        }

        /// <summary>
        /// One persisted foundry property. <see cref="TypeName"/> is the value's assembly-qualified
        /// type and <see cref="Json"/> its JSON form; when <see cref="TypeName"/> is null the entry
        /// was stored lossily as a plain string (or the value was explicitly null).
        /// </summary>
        private sealed class PersistedProperty
        {
            public string? TypeName { get; set; }

            public string? Json { get; set; }
        }
    }
}
