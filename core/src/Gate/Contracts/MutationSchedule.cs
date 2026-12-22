using System.Text;
using System.Text.Json;

namespace Gate.Contracts;

internal sealed record MutationJob(int Index, SelectedMutant Item, double Estimate, int Slots);

/// <summary>History changes dispatch order only. Index restores the adapter's order for both reports.</summary>
internal static class MutationSchedule
{
    private const int MinimumCommands = 2;

    public static IEnumerable<MutationJob> Order(IReadOnlyList<SelectedMutant> items,
        IReadOnlyDictionary<string, double> previous, int processors) =>
        items.Select((item, index) => Job(index, item, previous, processors))
            .OrderByDescending(job => job.Estimate);

    private static MutationJob Job(int index, SelectedMutant item, IReadOnlyDictionary<string, double> previous, int processors)
    {
        var estimate = previous.TryGetValue(item.Plan.Id, out var seconds)
            ? seconds : item.Tests.Expected.Sum(test => test.Seconds);
        // An isolated command can start one process per file, even for short tests.
        // Reserve for peak demand while allowing two commands to make progress.
        var demand = item.Tests.Expected.Count == 0 ? 1 : item.Tests.Files.Count;
        var slots = Math.Clamp(demand, 1, Math.Max(1, processors / MinimumCommands));
        return new MutationJob(index, item, estimate, slots);
    }

    public static string Timings(IEnumerable<(string Id, double Seconds, string Status)> runs)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            foreach (var run in runs)
            {
                json.WriteStartObject(run.Id);
                json.WriteNumber("seconds", run.Seconds);
                json.WriteBoolean("timeout", run.Status == Mutation.Timeout);
                json.WriteEndObject();
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
