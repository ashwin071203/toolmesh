using System.Text.Json.Nodes;

namespace ToolMesh.Application;

public static class AuditDataRedactor
{
    private const int MaximumRedactedJsonLength = 10_000;

    public static string RedactJson(string json)
    {
        var node = JsonNode.Parse(json);
        if (node is JsonObject objectValue)
        {
            RedactObject(objectValue);
        }
        else if (node is JsonArray arrayValue)
        {
            RedactArray(arrayValue);
        }
        else
        {
            return "{\"omitted\":\"non-object-arguments\"}";
        }

        var redacted = node.ToJsonString();
        return redacted.Length <= MaximumRedactedJsonLength
            ? redacted
            : "{\"omitted\":\"exceeds-audit-limit\"}";
    }

    private static void RedactObject(JsonObject value)
    {
        foreach (var pair in value.ToArray())
        {
            if (IsSensitiveKey(pair.Key))
            {
                value[pair.Key] = "[REDACTED]";
            }
            else if (pair.Value is JsonObject nestedObject)
            {
                RedactObject(nestedObject);
            }
            else if (pair.Value is JsonArray nestedArray)
            {
                RedactArray(nestedArray);
            }
        }
    }

    private static void RedactArray(JsonArray value)
    {
        foreach (var item in value)
        {
            if (item is JsonObject nestedObject)
            {
                RedactObject(nestedObject);
            }
            else if (item is JsonArray nestedArray)
            {
                RedactArray(nestedArray);
            }
        }
    }

    private static bool IsSensitiveKey(string key) =>
        key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("token", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("authorization", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("api_key", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("apikey", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("private_key", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("privatekey", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("access_key", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("accesskey", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("cookie", StringComparison.OrdinalIgnoreCase) ||
        key.Contains("session", StringComparison.OrdinalIgnoreCase);
}
