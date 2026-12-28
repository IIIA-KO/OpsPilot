using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpsPilot.Application.Analysis;

// Checks the part of JSON Schema that the analysis schema uses. A keyword it does not know is an error, never ignored.
internal sealed class AnalysisSchema
{
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    private readonly JsonElement _root;

    public AnalysisSchema(string schema)
    {
        this._root = JsonElement.Parse(schema);
    }

    // Problems name only places and rules, never the text of the answer.
    public IReadOnlyList<string> Check(JsonElement value)
    {
        List<string> problems = [];
        Check(this._root, value, "$", problems);

        return problems;
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> problems)
    {
        string type = schema.GetProperty("type").GetString()!;
        JsonValueKind expected = type switch
        {
            "object" => JsonValueKind.Object,
            "array" => JsonValueKind.Array,
            "string" => JsonValueKind.String,
            _ => throw new NotSupportedException($"The schema type {type} is not supported."),
        };
        if (value.ValueKind != expected)
        {
            problems.Add($"{path}: must be of type {type}");
            return;
        }

        string? text = null;
        if (expected == JsonValueKind.String && !TryGetText(value, out text))
        {
            problems.Add($"{path}: contains characters that are not allowed");
            return;
        }

        foreach (JsonProperty rule in schema.EnumerateObject())
        {
            switch (rule.Name)
            {
                case "type":
                    break;
                case "required":
                    problems.AddRange(rule.Value.EnumerateArray()
                        .Select(x => x.GetString()!)
                        .Where(x => !value.TryGetProperty(x, out _))
                        .Select(x => $"{path}.{x}: is missing"));
                    break;
                case "additionalProperties" when rule.Value.ValueKind == JsonValueKind.False:
                    if (value.EnumerateObject().Any(x => !schema.GetProperty("properties").TryGetProperty(x.Name, out _)))
                    {
                        problems.Add($"{path}: has a property that the schema does not define");
                    }

                    break;
                case "properties":
                    foreach (JsonProperty property in rule.Value.EnumerateObject())
                    {
                        if (value.TryGetProperty(property.Name, out JsonElement child))
                        {
                            Check(property.Value, child, $"{path}.{property.Name}", problems);
                        }
                    }

                    break;
                case "items":
                    int index = 0;
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        Check(rule.Value, item, string.Create(CultureInfo.InvariantCulture, $"{path}[{index++}]"), problems);
                    }

                    break;
                case "minItems":
                    Require(value.GetArrayLength() >= rule.Value.GetInt32(), $"needs at least {rule.Value} item(s)");
                    break;
                case "maxItems":
                    Require(value.GetArrayLength() <= rule.Value.GetInt32(), $"allows at most {rule.Value} items");
                    break;
                case "minLength":
                    Require(text!.Trim().Length >= rule.Value.GetInt32(), "must not be empty");
                    break;
                case "maxLength":
                    Require(text!.Length <= rule.Value.GetInt32(), $"allows at most {rule.Value} characters");
                    break;
                case "enum":
                    Require(rule.Value.EnumerateArray().Any(x => x.ValueEquals(text)), $"must be one of {rule.Value}");
                    break;
                case "pattern":
                    string pattern = rule.Value.GetString()!;
                    Require(
                        Regex.IsMatch(text!, pattern, RegexOptions.CultureInvariant, PatternTimeout),
                        $"must match {pattern}"
                    );
                    break;
                case "format" when rule.Value.ValueEquals("uuid"):
                    Require(value.TryGetGuid(out _), "must be a UUID");
                    break;
                case "format" when rule.Value.ValueEquals("date-time"):
                    Require(value.TryGetDateTimeOffset(out _), "must be an ISO 8601 date and time");
                    break;
                default:
                    throw new NotSupportedException($"The schema rule {rule.Name} is not supported.");
            }
        }

        void Require(bool met, string message)
        {
            if (!met)
            {
                problems.Add($"{path}: {message}");
            }
        }
    }

    // PostgreSQL stores neither NUL nor half of a surrogate pair.
    private static bool TryGetText(JsonElement value, out string? text)
    {
        try
        {
            text = value.GetString();
            return !text!.Contains('\0');
        }
        catch (InvalidOperationException)
        {
            text = null;
            return false;
        }
    }
}
