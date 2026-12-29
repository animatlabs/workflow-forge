using System;
using System.Collections.Generic;
using System.Text.Json;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Relational;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class RelationalSnapshotSerializerShould
{
    [Fact]
    public void RoundTrip_TypedProperties_AsTheirOriginalTypes()
    {
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = Guid.NewGuid(),
            WorkflowId = Guid.NewGuid(),
            WorkflowName = "Typed",
            NextOperationIndex = 3,
            Properties = new Dictionary<string, object?>
            {
                ["int"] = 42,
                ["bool"] = true,
                ["string"] = "hello",
                ["guid"] = Guid.NewGuid(),
                ["dateTimeOffset"] = new DateTimeOffset(2026, 12, 30, 14, 5, 1, TimeSpan.FromHours(2)),
                ["list"] = new List<string> { "a", "b" },
                ["nested"] = new Order { Id = 7, Total = 9.5m },
                ["explicitNull"] = null,
            },
        };

        var restored = RelationalSnapshotSerializer.Deserialize(RelationalSnapshotSerializer.Serialize(snapshot));

        Assert.Equal(snapshot.FoundryExecutionId, restored.FoundryExecutionId);
        Assert.Equal(snapshot.WorkflowId, restored.WorkflowId);
        Assert.Equal("Typed", restored.WorkflowName);
        Assert.Equal(3, restored.NextOperationIndex);
        Assert.Equal(42, restored.Properties["int"]);
        Assert.IsType<int>(restored.Properties["int"]);
        Assert.Equal(true, restored.Properties["bool"]);
        Assert.Equal("hello", restored.Properties["string"]);
        Assert.Equal(snapshot.Properties["guid"], restored.Properties["guid"]);
        var offset = Assert.IsType<DateTimeOffset>(restored.Properties["dateTimeOffset"]);
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 14, 5, 1, TimeSpan.FromHours(2)), offset);
        var list = Assert.IsType<List<string>>(restored.Properties["list"]);
        Assert.Equal(new[] { "a", "b" }, list);
        var order = Assert.IsType<Order>(restored.Properties["nested"]);
        Assert.Equal(7, order.Id);
        Assert.Equal(9.5m, order.Total);
        Assert.Null(restored.Properties["explicitNull"]);
    }

    [Fact]
    public void RoundTrip_JsonElement_AsJsonElement()
    {
        using var document = JsonDocument.Parse("""{"amount": 12, "approved": true}""");
        var snapshot = new WorkflowExecutionSnapshot
        {
            Properties = new Dictionary<string, object?> { ["payload"] = document.RootElement.Clone() },
        };

        var restored = RelationalSnapshotSerializer.Deserialize(RelationalSnapshotSerializer.Serialize(snapshot));

        var element = Assert.IsType<JsonElement>(restored.Properties["payload"]);
        Assert.Equal(JsonValueKind.Object, element.ValueKind);
        Assert.Equal(12, element.GetProperty("amount").GetInt32());
        Assert.True(element.GetProperty("approved").GetBoolean());
    }

    [Fact]
    public void FallBackToString_GivenUnserializableValue()
    {
        var snapshot = new WorkflowExecutionSnapshot
        {
            Properties = new Dictionary<string, object?> { ["runtimeType"] = typeof(string) },
        };

        var restored = RelationalSnapshotSerializer.Deserialize(RelationalSnapshotSerializer.Serialize(snapshot));

        // System.Type cannot be JSON-serialized; the lossy fallback keeps its ToString() form.
        Assert.Equal("System.String", restored.Properties["runtimeType"]);
    }

    [Fact]
    public void DegradeToRawJson_GivenUnresolvableTypeName()
    {
        var json = """
            {
              "FoundryExecutionId": "00000000-0000-0000-0000-000000000000",
              "WorkflowId": "00000000-0000-0000-0000-000000000000",
              "WorkflowName": null,
              "NextOperationIndex": 0,
              "Properties": {
                "gone": { "TypeName": "Missing.Namespace.Gone, Missing.Assembly", "Json": "42" }
              }
            }
            """;

        var restored = RelationalSnapshotSerializer.Deserialize(json);

        Assert.Equal("42", restored.Properties["gone"]);
    }

    [Fact]
    public void Throw_GivenNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() => RelationalSnapshotSerializer.Serialize(null!));
    }

    [Fact]
    public void Throw_GivenMissingJson()
    {
        Assert.Throws<ArgumentException>(() => RelationalSnapshotSerializer.Deserialize(" "));
    }

    private sealed class Order
    {
        public int Id { get; set; }

        public decimal Total { get; set; }
    }

    [Fact]
    public void FallBackToLossyValue_GivenObjectCycle()
    {
        var cyclic = new System.Collections.Generic.Dictionary<string, object?>();
        cyclic["self"] = cyclic;
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = Guid.NewGuid(),
            WorkflowId = Guid.NewGuid(),
            WorkflowName = "Cyclic",
            NextOperationIndex = 1,
            Properties = new System.Collections.Generic.Dictionary<string, object?> { ["cycle"] = cyclic },
        };

        var json = RelationalSnapshotSerializer.Serialize(snapshot);
        var restored = RelationalSnapshotSerializer.Deserialize(json);

        Assert.NotNull(restored.Properties["cycle"]);
    }
}
