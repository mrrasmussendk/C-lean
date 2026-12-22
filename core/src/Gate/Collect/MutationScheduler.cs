using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

internal sealed record MutationRun(SelectedMutant Item, MutantResult Result, double Seconds);

/// <summary>Dispatch switched commands as capacity becomes available, including while a slow command waits.</summary>
internal static class MutationScheduler
{
    public static IReadOnlyList<MutationRun> Run(string directory, IReadOnlyList<SelectedMutant> items,
        Func<SelectedMutant, (SelectedMutant Item, MutantResult Result)> execute)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var path = Path.Combine(directory, "mutation-times.json");
        var previous = MutationText.Timings(Files.Read(path));
        if (previous.Count == 0)
        {
            previous = MutationText.Timeouts(Files.Read(Path.Combine(directory, "mutation.json")));
        }

        var processors = Surroundings.Processors();
        var runs = new MutationRun[items.Count];
        Dispatch(MutationSchedule.Order(items, previous, processors), processors, job =>
        {
            var start = Surroundings.Seconds();
            var (item, result) = execute(job.Item);
            runs[job.Index] = new MutationRun(item, result, Surroundings.Seconds() - start);
        });

        var measured = runs.Where(run => run.Item.Plan.Status.Length == 0 && run.Result.Status != Mutation.NoCoverage);
        Files.Write(path, MutationSchedule.Timings(measured.Select(run => (run.Item.Plan.Id, run.Seconds, run.Result.Status))));
        return runs;
    }

    internal static void Dispatch(IEnumerable<MutationJob> jobs, int available, Action<MutationJob> run)
    {
        var active = new Dictionary<Task, int>();
        try
        {
            foreach (var job in jobs)
            {
                while (available < job.Slots)
                {
                    var finished = Task.WhenAny(active.Keys).GetAwaiter().GetResult();
                    available += active[finished];
                    active.Remove(finished);
                    finished.GetAwaiter().GetResult();
                }

                available -= job.Slots;
                active.Add(Task.Run(() => run(job)), job.Slots);
            }
        }
        finally
        {
            // Even on error, finish every command before the checkout can be reused.
            Task.WhenAll(active.Keys).GetAwaiter().GetResult();
        }
    }
}
