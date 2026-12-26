using System.Text;
using System.Text.Json;

namespace Gate.Contracts;

internal static class SelectionText
{
    public static string Report(IReadOnlyList<SelectedMutant> plans)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartArray();
            foreach (var (plan, selected) in plans)
            {
                json.WriteStartObject();
                json.WriteString("mutant", plan.Id);
                json.WriteString("reason", selected.Reason);
                json.WriteBoolean("fullSuite", selected.Names.Count == 0 && selected.Files.Count == 0 && plan.Status.Length == 0);
                Strings(json, "files", selected.Files);
                Strings(json, "names", selected.Names);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Strings(Utf8JsonWriter json, string key, IReadOnlyList<string> values)
    {
        json.WriteStartArray(key);
        foreach (var value in values)
        {
            json.WriteStringValue(value);
        }

        json.WriteEndArray();
    }
}
