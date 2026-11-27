using System.Text.Json;
using Json.Schema;

namespace ToolMesh.Application;

public static class McpInputSchemaValidator
{
    public static string? Validate(
        string schemaText,
        IReadOnlyDictionary<string, object?> arguments)
    {
        try
        {
            using var schemaDocument = JsonDocument.Parse(schemaText);
            using var argumentsDocument = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
            var schemaRoot = schemaDocument.RootElement;
            if (schemaRoot.ValueKind != JsonValueKind.Object ||
                !schemaRoot.TryGetProperty("type", out var schemaType) ||
                schemaType.ValueKind != JsonValueKind.String ||
                !string.Equals(schemaType.GetString(), "object", StringComparison.Ordinal))
            {
                return "The tool has an invalid input schema.";
            }

            var referenceError = ValidateReferences(schemaRoot);
            if (referenceError is not null)
            {
                return referenceError;
            }

            var registry = new SchemaRegistry
            {
                Fetch = static (uri, _) =>
                    throw new InvalidOperationException($"Remote schema reference resolution is disabled: {uri}"),
            };
            var schema = JsonSchema.Build(
                schemaRoot,
                new BuildOptions
                {
                    Dialect = Dialect.Draft202012,
                    SchemaRegistry = registry,
                });
            var evaluation = schema.Evaluate(
                argumentsDocument.RootElement,
                new EvaluationOptions { OutputFormat = OutputFormat.List });

            return evaluation.IsValid
                ? null
                : "The tool arguments do not match the input schema.";
        }
        catch (JsonException)
        {
            return "The tool schema or arguments are not valid JSON.";
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
        catch (ArgumentException)
        {
            return "The tool has an invalid input schema.";
        }
    }

    private static string? ValidateReferences(JsonElement schema)
    {
        if (schema.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in schema.EnumerateObject())
            {
                if ((property.Name is "$ref" or "$dynamicRef" or "$recursiveRef") &&
                    (property.Value.ValueKind != JsonValueKind.String ||
                     property.Value.GetString() is not { } reference ||
                     !reference.StartsWith('#')))
                {
                    return "Only local JSON Schema references are supported.";
                }

                var nestedError = ValidateReferences(property.Value);
                if (nestedError is not null)
                {
                    return nestedError;
                }
            }
        }
        else if (schema.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in schema.EnumerateArray())
            {
                var nestedError = ValidateReferences(item);
                if (nestedError is not null)
                {
                    return nestedError;
                }
            }
        }

        return null;
    }
}
