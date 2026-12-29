using System.Text.Json;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Samples.BasicConsole.Samples;

internal sealed class FilePersistenceProvider : IWorkflowPersistenceProvider
{
    private readonly string _root;

    private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
    {
        WriteIndented = true
    };

    public FilePersistenceProvider(string rootDirectory)
    {
        _root = rootDirectory;
        Directory.CreateDirectory(_root);
    }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var path = GetPath(snapshot.FoundryExecutionId, snapshot.WorkflowId);
        var toStore = new PersistedModel
        {
            FoundryExecutionId = snapshot.FoundryExecutionId,
            WorkflowId = snapshot.WorkflowId,
            WorkflowName = snapshot.WorkflowName,
            NextOperationIndex = snapshot.NextOperationIndex,
            Properties = ConvertPropsToPersisted(snapshot.Properties)
        };
        var json = JsonSerializer.Serialize(toStore, JsonOpts);
        File.WriteAllText(path, json);
        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        var path = GetPath(foundryExecutionId, workflowId);
        if (!File.Exists(path))
            return Task.FromResult<WorkflowExecutionSnapshot?>(null);
        var json = File.ReadAllText(path);
        var model = JsonSerializer.Deserialize<PersistedModel>(json, JsonOpts);
        if (model == null)
            return Task.FromResult<WorkflowExecutionSnapshot?>(null);

        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = model.FoundryExecutionId,
            WorkflowId = model.WorkflowId,
            WorkflowName = model.WorkflowName ?? string.Empty,
            NextOperationIndex = model.NextOperationIndex,
            Properties = ConvertPropsFromPersisted(model.Properties)
        };
        return Task.FromResult<WorkflowExecutionSnapshot?>(snapshot);
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        var path = GetPath(foundryExecutionId, workflowId);
        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    private string GetPath(Guid foundryId, Guid workflowId) => Path.Combine(_root, $"{foundryId:N}_{workflowId:N}.json");

    /// <summary>
    /// Serializes each property as JSON together with its concrete type, so values round-trip
    /// as the same .NET type they had before the checkpoint (List&lt;string&gt; stays a list,
    /// DateTimeOffset keeps its offset, int stays an int). Values System.Text.Json cannot
    /// represent fall back lossy to their ToString() form; see <see cref="PersistedProperty"/>.
    /// </summary>
    private static Dictionary<string, PersistedProperty> ConvertPropsToPersisted(Dictionary<string, object?> props)
    {
        var map = new Dictionary<string, PersistedProperty>();
        foreach (var kv in props)
        {
            if (kv.Value is null)
            {
                map[kv.Key] = new PersistedProperty();
                continue;
            }

            var type = kv.Value.GetType();
            try
            {
                map[kv.Key] = new PersistedProperty
                {
                    TypeName = type.AssemblyQualifiedName,
                    Json = JsonSerializer.Serialize(kv.Value, type, JsonOpts)
                };
            }
            catch (NotSupportedException)
            {
                // Lossy fallback: the value cannot be JSON-serialized (delegate, live handle, ...).
                map[kv.Key] = new PersistedProperty { Json = kv.Value.ToString() };
            }
        }
        return map;
    }

    private static Dictionary<string, object?> ConvertPropsFromPersisted(Dictionary<string, PersistedProperty>? map)
    {
        var dict = new Dictionary<string, object?>();
        if (map == null)
            return dict;
        foreach (var kv in map)
        {
            var entry = kv.Value;
            if (entry is null)
                continue;

            if (entry.TypeName is null)
            {
                // Written without type information (lossy fallback or explicit null).
                dict[kv.Key] = entry.Json;
                continue;
            }

            var type = Type.GetType(entry.TypeName, throwOnError: false);
            if (type == null || entry.Json is null)
            {
                dict[kv.Key] = entry.Json;
                continue;
            }

            try
            {
                dict[kv.Key] = JsonSerializer.Deserialize(entry.Json, type, JsonOpts);
            }
            catch (JsonException)
            {
                dict[kv.Key] = entry.Json;
            }
        }
        return dict;
    }

    private sealed class PersistedModel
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
