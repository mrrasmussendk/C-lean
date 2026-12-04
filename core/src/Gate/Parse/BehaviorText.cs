using System.Text;
using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

internal static class BehaviorText
{
    private const double DefaultTimeoutSeconds = 30;
    private const double MaximumTimeoutSeconds = 3600;

    public static ContractSuite Suite(string text)
    {
        var root = Yaml.Root(text);
        var commands = Yaml.Map(root, "implementations");
        var names = Yaml.Keys(commands);
        var seconds = Yaml.Keys(root).Contains("timeout_seconds") ? FitnessText.Measurement(Yaml.Text(root, "timeout_seconds")) : DefaultTimeoutSeconds;
        if (names.Count == 0 || names.Any(name => string.IsNullOrWhiteSpace(Yaml.Text(commands, name))) || seconds is null or <= 0 or > MaximumTimeoutSeconds || Yaml.Keys(root).Except(["implementations", "timeout_seconds"]).Any())
        {
            throw new JsonException("contracts.yaml needs nonempty implementations: {name: command} and timeout_seconds in (0, 3600]; no other fields are supported");
        }

        return new ContractSuite(names.Select(name => new ContractRunner(name, Yaml.Text(commands, name))).ToList(), seconds.Value);
    }

    public static IReadOnlyList<BehaviorCase> Cases(string text)
    {
        var operations = ApiText.Read(text).ToDictionary(operation => operation.Id);
        using var document = JsonDocument.Parse(text);
        var cases = Json.Items(document.RootElement, "operations").SelectMany(item => Cases(operations[Json.Text(item, "id")], Json.Items(item, "examples"))).ToList();
        if (operations.Count == 0 || operations.Keys.Except(cases.Select(test => test.Operation)).Any())
        {
            throw new JsonException("shared contracts need at least one valid example for every operation");
        }

        return cases;
    }

    public static bool Matches(string expected, string actual)
    {
        try
        {
            using var wanted = JsonDocument.Parse(expected);
            using var observed = JsonDocument.Parse(actual);
            return JsonElement.DeepEquals(wanted.RootElement, observed.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IEnumerable<BehaviorCase> Cases(ApiOperation operation, IReadOnlyList<JsonElement> examples) =>
        examples.Select(example => Case(operation, example));

    private static BehaviorCase Case(ApiOperation operation, JsonElement example)
    {
        var arguments = Json.Items(example, "arguments");
        var result = Json.Object(example, "result");
        var valid = Json.Object(example, "arguments").ValueKind == JsonValueKind.Array
            && arguments.Count >= operation.Parameters.Count(parameter => parameter.Required) && arguments.Count <= operation.Parameters.Count
            && arguments.Select((argument, index) => Contains(operation.Parameters[index].Domain, argument)).All(holds => holds)
            && Contains(operation.Result, result);
        if (!valid)
        {
            throw new JsonException($"{operation.Id}: example arguments/result violate the declared domains");
        }

        return new BehaviorCase(operation.Id, Request(operation.Id, arguments), result.GetRawText());
    }

    private static bool Contains(ValueDomain domain, JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? domain.Nullable
        : domain.Type == "number" ? value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && !(number < domain.Min || number > domain.Max)
        : domain.Type == "string" ? value.ValueKind == JsonValueKind.String && (domain.Values is null || domain.Values.Contains(value.GetString() ?? ""))
        : domain.Type == "boolean" && value.ValueKind is JsonValueKind.True or JsonValueKind.False;

    private static string Request(string operation, IReadOnlyList<JsonElement> arguments)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("operation", operation);
            json.WriteStartArray("arguments");
            foreach (var argument in arguments)
            {
                argument.WriteTo(json);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
