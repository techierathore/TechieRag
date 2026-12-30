using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TechieRag.Local.Runtime;

/// <summary>
/// REQ-RAG-058 / REQ-RAG-063 on the GGUF engine: the llama.cpp grammar (GBNF) that holds an answer to JSON. A typed
/// answer's JSON schema becomes a grammar of exactly that shape (its properties in order, nested objects, arrays,
/// strings, numbers, booleans, enums, alternatives), so <c>CompleteAsync&lt;T&gt;</c> gets the same answers on both
/// engines; JSON mode, and any schema part this converter does not know (such as <c>$ref</c>), allow any JSON there.
/// </summary>
internal static class LlamaGrammar
{
    /// <summary>Any JSON object: llama.cpp's own grammars/json.gbnf.</summary>
    internal const string AnyJsonObject = """
        root   ::= object
        value  ::= object | array | string | number | ("true" | "false" | "null") ws
        object ::= "{" ws ( string ":" ws value ("," ws string ":" ws value)* )? "}" ws
        array  ::= "[" ws ( value ("," ws value)* )? "]" ws
        string ::= "\"" ( [^"\\\x7F\x00-\x1F] | "\\" (["\\bfnrt] | "u" [0-9a-fA-F]{4}) )* "\"" ws
        number ::= ("-"? ([0-9] | [1-9] [0-9]{0,15})) ("." [0-9]+)? ([eE] [-+]? [0-9] [1-9]{0,15})? ws
        ws ::= | " " | "\n" [ \t]{0,20}
        """;

    private const int MaxDepth = 32;

    private static readonly string BaseRules = """
        value  ::= object | array | string | number | ("true" | "false" | "null") ws
        object ::= "{" ws ( string ":" ws value ("," ws string ":" ws value)* )? "}" ws
        array  ::= "[" ws ( value ("," ws value)* )? "]" ws
        string ::= "\"" ( [^"\\\x7F\x00-\x1F] | "\\" (["\\bfnrt] | "u" [0-9a-fA-F]{4}) )* "\"" ws
        number ::= ("-"? ([0-9] | [1-9] [0-9]{0,15})) ("." [0-9]+)? ([eE] [-+]? [0-9] [1-9]{0,15})? ws
        integer ::= ("-"? ([0-9] | [1-9] [0-9]{0,15})) ws
        boolean ::= ("true" | "false") ws
        null ::= "null" ws
        ws ::= | " " | "\n" [ \t]{0,20}
        """;

    /// <summary>The grammar for a generation, or null when the answer is free text.</summary>
    /// <param name="settings">The generation settings.</param>
    /// <returns>The GBNF text, or null.</returns>
    public static string? For(LocalGenerationSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.JsonSchema))
        {
            return FromSchema(settings.JsonSchema);
        }

        return settings.JsonMode ? AnyJsonObject : null;
    }

    /// <summary>Turns a JSON schema into a grammar; a schema that does not parse allows any JSON object.</summary>
    /// <param name="schemaJson">The schema.</param>
    /// <returns>The GBNF text, with <c>root</c> as its start.</returns>
    public static string FromSchema(string schemaJson)
    {
        JsonNode? schema;
        try
        {
            schema = JsonNode.Parse(schemaJson);
        }
        catch (JsonException)
        {
            return AnyJsonObject;
        }

        var rules = new List<string>();
        var root = RuleFor(schema, rules, 0);
        var text = new StringBuilder();
        text.Append("root ::= ").Append(root).Append('\n');
        foreach (var rule in rules)
        {
            text.Append(rule).Append('\n');
        }

        return text.Append(BaseRules).ToString();
    }

    // Returns a rule body or a rule name for one schema node, adding named rules for objects and arrays.
    private static string RuleFor(JsonNode? node, List<string> rules, int depth)
    {
        if (depth > MaxDepth || node is not JsonObject schema)
        {
            return "value";
        }

        if (schema["enum"] is JsonArray values && values.Count > 0)
        {
            return "(" + string.Join(" | ", values.Select(v => Literal(v?.ToJsonString() ?? "null") + " ws")) + ")";
        }

        if (schema.TryGetPropertyValue("const", out var constant))
        {
            return "(" + Literal(constant?.ToJsonString() ?? "null") + " ws)";
        }

        if ((schema["anyOf"] ?? schema["oneOf"]) is JsonArray choices && choices.Count > 0)
        {
            return "(" + string.Join(" | ", choices.Select(c => RuleFor(c, rules, depth + 1))) + ")";
        }

        if (schema["type"] is JsonArray types)
        {
            var alternatives = types.Select(t =>
            {
                var single = (JsonObject)schema.DeepClone();
                single["type"] = t?.GetValue<string>();
                return RuleFor(single, rules, depth + 1);
            });
            return "(" + string.Join(" | ", alternatives) + ")";
        }

        var type = schema["type"] is JsonValue typeValue && typeValue.TryGetValue<string>(out var name) ? name : null;
        return type switch
        {
            "string" => "string",
            "integer" => "integer",
            "number" => "number",
            "boolean" => "boolean",
            "null" => "null",
            "array" => Named(rules, $"\"[\" ws ( {RuleFor(schema["items"], rules, depth + 1)} (\",\" ws {RuleFor(schema["items"], rules, depth + 1)})* )? \"]\" ws"),
            "object" when schema["properties"] is JsonObject properties && properties.Count > 0 => Named(rules, ObjectBody(properties, rules, depth)),
            "object" => "object",
            _ => "value",
        };
    }

    private static string ObjectBody(JsonObject properties, List<string> rules, int depth)
    {
        var body = new StringBuilder("\"{\" ws ");
        var first = true;
        foreach (var (key, property) in properties)
        {
            if (!first)
            {
                body.Append("\",\" ws ");
            }

            body.Append(Literal(JsonSerializer.Serialize(key))).Append(" ws \":\" ws ").Append(RuleFor(property, rules, depth + 1)).Append(' ');
            first = false;
        }

        return body.Append("\"}\" ws").ToString();
    }

    private static string Named(List<string> rules, string body)
    {
        var name = "r" + rules.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        rules.Add($"{name} ::= {body}");
        return name;
    }

    // A GBNF string literal of exact text.
    private static string Literal(string text)
    {
        var literal = new StringBuilder("\"");
        foreach (var c in text)
        {
            literal.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        }

        return literal.Append('"').ToString();
    }
}
