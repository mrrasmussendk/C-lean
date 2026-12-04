using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

/// <summary>Strict parsing keeps an unsupported or misspelled promise from becoming an unconstrained domain.</summary>
internal static class ApiText
{
    private static readonly IReadOnlyList<string> Types = ["number", "string", "boolean"];

    public static IReadOnlyList<ApiOperation> Read(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Fields(root, ["operations"]);
        var operations = Array(root, "operations").Select(Operation).ToList();
        Unique(operations.Select(operation => operation.Id), "operation IDs");
        return operations;
    }

    private static ApiOperation Operation(JsonElement item)
    {
        Fields(item, ["id", "parameters", "result", "examples"]);
        if (item.TryGetProperty("examples", out _))
        {
            foreach (var example in Array(item, "examples"))
            {
                Fields(example, ["arguments", "result"]);
                Array(example, "arguments");
                Require(example.TryGetProperty("result", out _) ? "" : "an example needs a result");
            }
        }

        var id = RequiredText(item, "id");
        var parameters = Array(item, "parameters").Select(Parameter).ToList();
        Unique(parameters.Select(parameter => parameter.Name), $"{id} parameter names");
        Require(!parameters.SkipWhile(parameter => parameter.Required).Any(parameter => parameter.Required) ? "" : $"{id}: required parameters must precede optional parameters");
        return new ApiOperation(id, parameters, Domain(Json.Object(item, "result")));
    }

    private static ApiParameter Parameter(JsonElement item)
    {
        Fields(item, ["name", "required", "domain"]);
        return new ApiParameter(RequiredText(item, "name"), Boolean(item, "required"), Domain(Json.Object(item, "domain")));
    }

    private static ValueDomain Domain(JsonElement item)
    {
        Fields(item, ["type", "nullable", "min", "max", "values"]);
        var type = RequiredText(item, "type");
        Require(Types.Contains(type) ? "" : $"unsupported domain type '{type}'; use number, string or boolean");
        var min = Number(item, "min");
        var max = Number(item, "max");
        IReadOnlyList<string>? values = item.TryGetProperty("values", out _) ? Array(item, "values").Select(String).ToList() : null;
        Require(type == "number" || min is null && max is null ? "" : "min and max apply only to number domains");
        Require(type == "string" || values is null ? "" : "values applies only to string domains");
        Require(!(min > max) && values?.Count != 0 ? "" : "a domain must contain at least one non-null value");
        return new ValueDomain(type, Boolean(item, "nullable"), min, max, values);
    }

    private static double? Number(JsonElement item, string key)
    {
        if (!item.TryGetProperty(key, out var value))
        {
            return null;
        }

        Require(value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) ? "" : $"{key} must be a finite number");
        return value.GetDouble();
    }

    private static bool Boolean(JsonElement item, string key)
    {
        Require(item.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? "" : $"{key} must be an explicit boolean");
        return value.ValueKind == JsonValueKind.True;
    }

    private static IReadOnlyList<JsonElement> Array(JsonElement item, string key)
    {
        Require(item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array ? "" : $"{key} must be an array");
        return Json.Items(item, key);
    }

    private static string RequiredText(JsonElement item, string key)
    {
        var value = Json.Text(item, key);
        Require(!string.IsNullOrWhiteSpace(value) ? "" : $"{key} must be a nonempty string");
        return value;
    }

    private static string String(JsonElement item)
    {
        Require(item.ValueKind == JsonValueKind.String ? "" : "values must contain strings");
        return item.GetString() ?? "";
    }

    private static void Fields(JsonElement item, IReadOnlyList<string> allowed)
    {
        Require(item.ValueKind == JsonValueKind.Object ? "" : "expected a contract object");
        var names = item.EnumerateObject().Select(property => property.Name).ToList();
        Unique(names, "object keys");
        Require(names.All(allowed.Contains) ? "" : $"unknown contract field: {string.Join(", ", names.Except(allowed))}");
    }

    private static void Unique(IEnumerable<string> names, string label) =>
        Require(names.Distinct().Count() == names.Count() ? "" : $"duplicate {label}");

    private static void Require(string reason)
    {
        if (reason.Length > 0)
        {
            throw new JsonException(reason);
        }
    }
}
