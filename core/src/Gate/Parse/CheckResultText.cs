using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

/// <summary>`c-lean check --json`: one JSON object, described by spec/schemas/result.schema.json.</summary>
internal static class CheckResultText
{
    private const int SchemaVersion = 1;

    public static string Line(CheckResult result)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("schema", SchemaVersion);
            json.WriteString("version", result.Version);
            json.WriteString("mode", result.Mode);
            json.WriteNumber("exit", result.ExitCode);
            json.WriteString("error", result.Error);
            json.WriteStartArray("findings");
            foreach (var explained in result.Findings)
            {
                Finding(json, explained);
            }

            json.WriteEndArray();
            json.WriteStartArray("advice");
            foreach (var advice in result.Advice)
            {
                json.WriteStringValue(advice);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Finding(Utf8JsonWriter json, Explained explained)
    {
        var finding = explained.Finding;
        json.WriteStartObject();
        json.WriteString("rule", finding.Rule);
        json.WriteString("severity", finding.Severity.Name);
        json.WriteBoolean("stops", finding.Severity.Rank >= Severities.Warn.Rank);
        json.WriteString("file", finding.Where.File);
        json.WriteNumber("line", finding.Where.Line);
        json.WriteString("message", finding.Message);
        json.WriteString("fix", explained.Fix);
        json.WriteString("fingerprint", finding.Fingerprint);
        json.WriteEndObject();
    }
}
