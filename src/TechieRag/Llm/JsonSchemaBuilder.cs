using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace TechieRag.Llm;

/// <summary>
/// Builds the JSON schema of a type for a structured-output request (REQ-RAG-008). Written here because
/// <c>JsonSchemaExporter</c> is not part of .NET 8, which the package still targets.
/// </summary>
internal static class JsonSchemaBuilder
{
    private static readonly JsonSerializerOptions Options = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    /// <summary>Builds the schema of a type as the serializer reads it.</summary>
    /// <param name="type">The type to describe.</param>
    /// <returns>The schema as JSON text.</returns>
    public static string Build(Type type) => Describe(type, []).ToJsonString();

    private static JsonObject Describe(Type type, HashSet<Type> open)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(bool)) return Of("boolean");
        if (type.IsEnum) return Of("integer");

        var code = Type.GetTypeCode(type);
        if (code is >= TypeCode.SByte and <= TypeCode.UInt64) return Of("integer");
        if (code is >= TypeCode.Single and <= TypeCode.Decimal) return Of("number");
        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type == typeof(DateTime)
            || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly)
            || type == typeof(TimeSpan) || type == typeof(Uri) || type == typeof(byte[]))
        {
            return Of("string");
        }

        var info = Options.GetTypeInfo(type);
        return info.Kind switch
        {
            JsonTypeInfoKind.Object => DescribeObject(info, open),
            JsonTypeInfoKind.Enumerable => new JsonObject { ["type"] = "array", ["items"] = Describe(ElementOf(type), open) },
            JsonTypeInfoKind.Dictionary => Of("object"),
            // A converter of its own (JsonElement, JsonNode, object): any value.
            _ => Of("object")
        };
    }

    private static JsonObject DescribeObject(JsonTypeInfo info, HashSet<Type> open)
    {
        // A type that contains itself is described once; the inner copy is left open.
        if (!open.Add(info.Type)) return Of("object");

        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var property in info.Properties.Where(p => p.Set is not null || p.Get is not null))
        {
            properties[property.Name] = Describe(property.PropertyType, open);
            required.Add(property.Name);
        }

        open.Remove(info.Type);
        var schema = Of("object");
        if (properties.Count > 0)
        {
            schema["properties"] = properties;
            schema["required"] = required;
        }

        return schema;
    }

    private static Type ElementOf(Type type) =>
        type.IsArray
            ? type.GetElementType()!
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GetGenericArguments()[0] ?? typeof(object);

    private static JsonObject Of(string type) => new() { ["type"] = type };
}
