using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

/// <summary>What each coding agent prints when it runs without a person, read into one shape.</summary>
internal static class AgentText
{
    /// <summary>Claude Code with `--output-format json`: one result object. A failed turn can still say `subtype: success`.</summary>
    public static AgentReply Claude(string output)
    {
        var result = Lines(output).LastOrDefault(line => Json.Text(line, "type") == "result");
        var said = Json.Text(result, "result");
        var reasons = new[] { said }.Concat(Json.Texts(result, "errors")).Append(Json.Text(result, "subtype"));
        return new AgentReply(Json.Text(result, "session_id"), said, Json.Flag(result, "is_error") ? reasons.First(reason => reason.Length > 0) : "")
        {
            Cost = Json.Amount(result, "total_cost_usd"),
        };
    }

    /// <summary>Codex with `--json`: one event per line. An `error` item can be a mere warning; only a failed turn is a failure.</summary>
    public static AgentReply Codex(string output)
    {
        var events = Lines(output);
        var session = events.Select(line => Json.Text(line, "thread_id")).FirstOrDefault(id => id.Length > 0, "");
        var messages = events.Select(line => Json.Object(line, "item")).Where(item => Json.Text(item, "type") == "agent_message");
        var failures = events.Where(line => Json.Text(line, "type") == "turn.failed").Select(line => Json.Text(Json.Object(line, "error"), "message"));
        return new AgentReply(session, messages.Select(item => Json.Text(item, "text")).LastOrDefault(""), failures.LastOrDefault(""));
    }

    /// <summary>OpenCode with `--format json`: one event per line, with the cost of each step.</summary>
    public static AgentReply OpenCode(string output)
    {
        var events = Lines(output);
        var session = events.Select(line => Json.Text(line, "sessionID")).FirstOrDefault(id => id.Length > 0, "");
        var texts = events.Where(line => Json.Text(line, "type") == "text").Select(line => Json.Text(Json.Object(line, "part"), "text"));
        var failures = events.Where(line => Json.Text(line, "type") == "error").Select(line => Reason(Json.Object(line, "error")));
        var costs = events.Select(line => Json.Amount(Json.Object(line, "part"), "cost")).Where(cost => cost is not null).ToList();
        return new AgentReply(session, texts.LastOrDefault(""), failures.LastOrDefault("")) { Cost = costs.Count > 0 ? costs.Sum() : null };
    }

    private static string Reason(JsonElement error)
    {
        var message = Json.Text(Json.Object(error, "data"), "message");
        return message.Length > 0 ? message : $"{Json.Text(error, "name")} without a message";
    }

    /// <summary>The JSON objects among the lines; an agent may print warnings between them.</summary>
    private static IReadOnlyList<JsonElement> Lines(string output) =>
        output.Split('\n').Where(Json.IsObject).Select(Element).ToList();

    private static JsonElement Element(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.Clone();
    }
}
