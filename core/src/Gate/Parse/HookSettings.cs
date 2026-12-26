using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gate.Parse;

/// <summary>An agent's settings file, which belongs to the repository and may already hold hooks of its own.</summary>
internal static class HookSettings
{
    private const string Hooks = "hooks";
    private const string Command = "c-lean hook";
    private const string Ahead = "--ahead";

    /// <summary>
    /// The settings with the hooks they lack appended, unchanged when they lack none, and empty when they cannot be
    /// merged: JSON with comments, or `hooks` in another shape. Rewriting those could lose what a person wrote.
    /// </summary>
    public static string Merged(string settings, string wanted)
    {
        try
        {
            var root = Parsed(settings);
            var missing = Missing(root, Parsed(wanted));
            return missing.Count == 0 ? settings : Text(With(root, missing));
        }
        catch (Exception problem) when (problem is JsonException or InvalidOperationException or ArgumentException)
        {
            return "";
        }
    }

    /// <summary>Whether every wanted hook is there.</summary>
    public static bool Complete(string settings, string wanted) =>
        settings.Length > 0 && Merged(settings, wanted) == settings;

    private static JsonObject Parsed(string text) =>
        JsonNode.Parse(text) as JsonObject ?? throw new InvalidOperationException("not a JSON object");

    private static IReadOnlyList<KeyValuePair<string, JsonArray>> Missing(JsonObject root, JsonObject wanted)
    {
        var present = root[Hooks]?.AsObject() ?? [];
        return Events(wanted[Hooks]?.AsObject() ?? [])
            .Select(entry => KeyValuePair.Create(entry.Key, Lacking(present[entry.Key]?.AsArray() ?? [], entry.Value)))
            .Where(entry => entry.Value.Count > 0).ToList();
    }

    private static IEnumerable<KeyValuePair<string, JsonArray>> Events(JsonObject hooks) =>
        hooks.Select(entry => KeyValuePair.Create(entry.Key, entry.Value?.AsArray() ?? []));

    private static JsonArray Lacking(JsonArray present, JsonArray wanted) =>
        new([.. wanted.Where(group => !present.Any(own => Runs(own, Runs(group, true)))).Select(group => group?.DeepClone())]);

    /// <summary>Whether a group of hooks runs the gate, by whatever path the command is written: ahead of the check, or at once.</summary>
    private static bool Runs(JsonNode? group, bool ahead) =>
        (group?[Hooks]?.AsArray() ?? []).Any(hook => hook?["command"]?.GetValue<string>() is { } command
            && command.Contains(Command) && command.Contains(Ahead) == ahead);

    private static JsonObject With(JsonObject root, IReadOnlyList<KeyValuePair<string, JsonArray>> missing)
    {
        var merged = root.DeepClone().AsObject();
        var hooks = merged[Hooks]?.AsObject() ?? [];
        foreach (var (name, groups) in missing)
        {
            hooks[name] = new JsonArray([.. (hooks[name]?.AsArray() ?? []).Concat(groups).Select(group => group?.DeepClone())]);
        }

        merged[Hooks] = hooks.DeepClone();
        return merged;
    }

    private static string Text(JsonObject root)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            root.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
