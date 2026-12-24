using System.Text;
using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

/// <summary>The JSON an agent passes to its hooks, and the JSON a hook answers with.</summary>
internal static class HookText
{
    private const string ClaudeCode = "claude-code";

    public static HookEvent Event(string text)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var name = Json.Text(root, "hook_event_name");
        var agent = Json.Text(root, "agent");
        return new HookEvent(name, Json.Text(root, "cwd"), Json.Text(Json.Object(root, "tool_input"), "file_path"))
        {
            Session = Json.Text(root, "session_id"),
            Subagent = Json.Text(root, "agent_id"),
            Agent = agent.Length == 0 && name.Length > 0 ? ClaudeCode : agent,
            Model = Json.Text(root, "model"),
            Tool = Json.Text(root, "tool_name"),
            HeldUp = Json.Flag(root, "stop_hook_active"),
        };
    }

    /// <summary>The answer that adds text to what the agent knows, without deciding whether its tool may run.</summary>
    public static string Context(string name, string text) => Written(json =>
    {
        json.WriteStartObject("hookSpecificOutput");
        json.WriteString("hookEventName", name);
        json.WriteString("additionalContext", text);
        json.WriteEndObject();
    });

    /// <summary>The answer that shows a line to the person who runs the agent.</summary>
    public static string Notice(string text) => Written(json => json.WriteString("systemMessage", text));

    private static string Written(Action<Utf8JsonWriter> members)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            members(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
