using System.Text.Json;
using System.Text.Json.Nodes;
using Gate.Model;

namespace Gate.Parse;

/// <summary>The file of one run: the evidence for a person, and what a later run goes on from.</summary>
internal static class RunText
{
    public static string Text(RunState state) =>
        new JsonObject
        {
            ["outcome"] = state.Outcome,
            ["digest"] = state.Digest,
            ["before"] = new JsonObject(state.Before.Select(check => KeyValuePair.Create<string, JsonNode?>(check.Key, JsonValue.Create(check.Value)))),
            ["fixed"] = new JsonObject(state.Fixed.Select(file => KeyValuePair.Create<string, JsonNode?>(file.Key, JsonValue.Create(file.Value)))),
            ["rounds"] = new JsonArray(state.Rounds.Select(Round).ToArray()),
        }.ToJsonString() + "\n";

    /// <summary>The state a file holds, or null when the file is missing or damaged: that is a run that has not begun.</summary>
    public static RunState? State(string text)
    {
        if (!Json.IsObject(text))
        {
            return null;
        }

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        return new RunState(Json.Text(root, "digest"),
            Json.Members(root, "fixed").ToDictionary(file => file.Name, file => file.Value.GetString() ?? ""),
            Json.Members(root, "before").ToDictionary(check => check.Name, check => check.Value.GetInt32()))
        {
            Outcome = Json.Text(root, "outcome"),
            Rounds = Json.Items(root, "rounds")
                .Select(round => new RunRound(Json.Text(round, "agent"), Json.Text(round, "session"), Json.Amount(round, "cost"), Json.Texts(round, "open"))).ToList(),
        };
    }

    private static JsonNode Round(RunRound round) =>
        new JsonObject
        {
            ["agent"] = round.Agent,
            ["session"] = round.Session,
            ["cost"] = JsonValue.Create(round.Cost),
            ["open"] = new JsonArray(round.Open.Select(name => (JsonNode?)JsonValue.Create(name)).ToArray()),
        };
}
