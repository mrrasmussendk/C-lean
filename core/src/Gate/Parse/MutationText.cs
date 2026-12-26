using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

/// <summary>The Stryker mutation testing report schema. Test IDs are resolved to test names.</summary>
internal static class MutationText
{
    /// <summary>An interrupted or malformed sidecar cannot justify selecting fewer files.</summary>
    public static IReadOnlyList<SwitchHit> Hits(string text)
    {
        var hits = new List<SwitchHit>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Json.IsObject(line))
            {
                return [];
            }

            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            hits.Add(new SwitchHit(Json.Text(row, "id"), Json.Text(row, "root"), Json.Text(row, "file"))
            {
                Differs = Json.Object(row, "differs").ValueKind != JsonValueKind.False,
            });
        }

        return hits;
    }

    /// <summary>Only scheduling hints. Ignore partial writes and invalid durations.</summary>
    public static IReadOnlyDictionary<string, double> Timings(string text)
    {
        var times = new Dictionary<string, double>();
        if (!Json.IsObject(text))
        {
            return times;
        }

        using var document = JsonDocument.Parse(text);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var value = Json.Object(entry.Value, "seconds");
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var seconds) && double.IsFinite(seconds) && seconds >= 0)
            {
                times[entry.Name] = Json.Flag(entry.Value, "timeout") ? double.PositiveInfinity : seconds;
            }
        }

        return times;
    }

    /// <summary>On upgrade, an existing kill matrix can still identify likely timeouts.</summary>
    public static IReadOnlyDictionary<string, double> Timeouts(string text)
    {
        var times = new Dictionary<string, double>();
        if (!Json.IsObject(text))
        {
            return times;
        }

        using var document = JsonDocument.Parse(text);
        foreach (var mutant in Json.Members(document.RootElement, "files").SelectMany(file => Json.Items(file.Value, "mutants")))
        {
            if (Json.Text(mutant, "status") == "Timeout")
            {
                times[Json.Text(mutant, "id")] = double.PositiveInfinity;
            }
        }

        return times;
    }

    public static IReadOnlyList<Mutant> Mutants(string json)
    {
        if (json.Length == 0)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var names = TestNames(document.RootElement);
        return Json.Members(document.RootElement, "files")
            .SelectMany(file =>
            {
                var lines = Json.Text(file.Value, "source").Split('\n');
                return Json.Items(file.Value, "mutants").Select(mutant => Mutant(file.Name, mutant, names))
                    .Select(mutant => mutant with { Code = lines.ElementAtOrDefault(mutant.Line - 1)?.Trim() ?? "" });
            })
            .ToList();
    }

    /// <summary>mutants.json, as a native package's `mutants` command writes it.</summary>
    public static MutantSheet Sheet(string json)
    {
        if (json.Length == 0)
        {
            return new MutantSheet(false, []);
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new MutantSheet(Json.Flag(root, "switched"), Json.Items(root, "mutants").Select(Plan).ToList());
    }

    private static MutantPlan Plan(JsonElement mutant) =>
        new(Json.Text(mutant, "id"), Json.Text(mutant, "file"), Json.Text(mutant, "mutator"), Json.Text(mutant, "replacement"))
        {
            Line = Json.Number(mutant, "line"),
            Column = Json.Number(mutant, "column"),
            Start = Json.Number(mutant, "start"),
            End = Json.Number(mutant, "end"),
            Context = Json.Text(mutant, "context"),
            Status = Json.Text(mutant, "status"),
        };

    public static IReadOnlyList<string> Tests(string json)
    {
        if (json.Length == 0)
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        return TestNames(document.RootElement).Values.Distinct().Order().ToList();
    }

    private static IReadOnlyDictionary<string, string> TestNames(JsonElement root) =>
        Json.Members(root, "testFiles")
            .SelectMany(file => Json.Items(file.Value, "tests"))
            .GroupBy(test => Json.Text(test, "id"))
            .ToDictionary(group => group.Key, group => Json.Text(group.First(), "name"));

    private static Mutant Mutant(string file, JsonElement mutant, IReadOnlyDictionary<string, string> names)
    {
        var line = Json.Number(Json.Object(Json.Object(mutant, "location"), "start"), "line");
        var killers = Json.Texts(mutant, "killedBy").Select(id => names.GetValueOrDefault(id, id)).ToList();
        return new Mutant(file.Replace('\\', '/'), line, Json.Text(mutant, "mutatorName"), Json.Text(mutant, "status"))
        {
            KilledBy = killers,
            Context = Json.Text(mutant, "description"),
            Replacement = Json.Text(mutant, "replacement"),
            Id = Json.Text(mutant, "id"),
        };
    }
}
