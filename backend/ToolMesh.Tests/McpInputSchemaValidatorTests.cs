using System.Text.Json;
using ToolMesh.Application;

namespace ToolMesh.Tests;

public sealed class McpInputSchemaValidatorTests
{
    [Fact]
    public void Validate_accepts_required_properties_that_match_nested_schema()
    {
        const string schema = """
            {
              "type": "object",
              "required": ["query", "options"],
              "additionalProperties": false,
              "properties": {
                "query": { "type": "string", "minLength": 1 },
                "options": {
                  "type": "object",
                  "properties": { "limit": { "type": "integer", "minimum": 1, "maximum": 10 } }
                }
              }
            }
            """;
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>(
            """{"query":"status","options":{"limit":5}}""")!;

        Assert.Null(McpInputSchemaValidator.Validate(schema, arguments));
    }

    [Theory]
    [InlineData("""{"query":"status"}""")]
    [InlineData("""{"query":7,"options":{"limit":5}}""")]
    [InlineData("""{"query":"status","options":{"limit":11}}""")]
    [InlineData("""{"query":"status","options":{"limit":5},"admin":true}""")]
    public void Validate_rejects_missing_or_invalid_arguments(string json)
    {
        const string schema = """
            {
              "type": "object",
              "required": ["query", "options"],
              "additionalProperties": false,
              "properties": {
                "query": { "type": "string" },
                "options": { "type": "object", "properties": { "limit": {
                  "type": "integer", "minimum": 1, "maximum": 10
                } } }
              }
            }
            """;
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;

        Assert.NotNull(McpInputSchemaValidator.Validate(schema, arguments));
    }

    [Fact]
    public void Validate_supports_local_references_and_pattern_constraints()
    {
        const string schema = """
            {
              "type": "object",
              "properties": {
                "name": { "$ref": "#/$defs/name" }
              },
              "required": ["name"],
              "$defs": { "name": { "type": "string", "pattern": "^[a-z]+$" } }
            }
            """;

        Assert.Null(McpInputSchemaValidator.Validate(
            schema,
            new Dictionary<string, object?> { ["name"] = "toolmesh" }));
        Assert.NotNull(McpInputSchemaValidator.Validate(
            schema,
            new Dictionary<string, object?> { ["name"] = "ToolMesh1" }));
    }

    [Fact]
    public void Validate_rejects_remote_schema_references()
    {
        var error = McpInputSchemaValidator.Validate(
            """{"type":"object","$ref":"https://example.test/schema.json"}""",
            new Dictionary<string, object?>());

        Assert.Contains("local JSON Schema references", error, StringComparison.Ordinal);
    }
}
