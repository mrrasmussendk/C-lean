using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>
/// The results of earlier test runs, next to the gate's checkouts and outside the repository. A result is stored under
/// everything it was made from, so it is used again for the same code, base, configuration and gate on the same day, and
/// for nothing else. A run with a failed test is never stored: it may have been a flaky one.
/// </summary>
internal sealed record EvidenceStore(string Home)
{
    private const int Kept = 24;
    private const string Base = "base";
    private const string Marker = "complete";
    private const string Suite = "tests.xml";

    private static readonly IReadOnlyList<string> OfHead =
        [Suite, "instrumented.xml", "mutants.json", "mutation.json", "mutation-times.json", "selection.json", "traces.json", Layout.TraceEdges, Layout.Regression];

    private string Directory => Surroundings.TreeDirectory(Home, "evidence");

    /// <summary>The key of the base: its sources, its analysis and its suite.</summary>
    public static string BaseKey(string root, Config config, string commit) =>
        EvidenceKey.Of(Base, [.. Common(root, config), EvidenceKey.Sources(GitChange.Listing(root, commit))]);

    /// <summary>
    /// The key of the head. The graph selects the tests of a mutant, and with uncommitted edits it is a graph of other
    /// files than the commit's, so it is then part of the key. Without them the commit says it all, also where files git
    /// ignores, such as installed packages, make the graph of a fresh copy a little different.
    /// </summary>
    public static string HeadKey(string root, Config config, string commit, string baseKey) =>
        EvidenceKey.Of("head",
        [
            baseKey, EvidenceKey.Sources(GitChange.Listing(root, commit)),
            .. GitChange.IsClean(root) ? [] : config.Languages.Select(language => Files.Read(Path.Combine(root, Layout.HeadOut, language, "graph.json"))),
        ]);

    private static IEnumerable<string> Common(string root, Config config) =>
    [
        Surroundings.Today(), typeof(EvidenceStore).Module.ModuleVersionId.ToString(),
        .. new[] { Layout.Config, Layout.Architecture, Layout.Ignore, Layout.MutationIgnore }.Select(file => Files.Read(Path.Combine(root, file))),
        .. config.Languages.Select(language => Files.Fingerprint(NativeRunner.Command(root, config, language))),
    ];

    public bool Has(string key) => Files.Exists(Path.Combine(Directory, key, Marker));

    /// <summary>Puts the stored results where a run would have written them. False when there are none.</summary>
    public bool Restore(string key, Config config, string to)
    {
        if (!Has(key))
        {
            return false;
        }

        foreach (var language in config.Languages)
        {
            foreach (var name in OfHead)
            {
                Files.Remove(Path.Combine(to, language, name));
            }

            foreach (var file in Files.In(Path.Combine(Directory, key, language)))
            {
                Files.Copy(file, Path.Combine(to, language, Path.GetFileName(file)));
            }
        }

        return true;
    }

    /// <summary>Stores what a run wrote. The marker is written last, so a run that was stopped halfway leaves nothing that could be used.</summary>
    public void Save(string key, Config config, string from)
    {
        if (!config.Languages.All(language => Green(Path.Combine(from, language, Suite))))
        {
            return;
        }

        Files.RemoveDirectory(Path.Combine(Directory, key));
        foreach (var language in config.Languages)
        {
            foreach (var name in Files.In(Path.Combine(from, language)).Select(Path.GetFileName).OfType<string>().Where(name => key.StartsWith(Base) || OfHead.Contains(name)))
            {
                Files.Copy(Path.Combine(from, language, name), Path.Combine(Directory, key, language, name));
            }
        }

        Files.Write(Path.Combine(Directory, key, Marker), Surroundings.Now());
        foreach (var old in Files.Directories(Directory).Skip(Kept))
        {
            Files.RemoveDirectory(old);
        }
    }

    private static bool Green(string suite) =>
        !Files.Exists(suite) || !Documents.Read(suite, InterchangeText.Tests).Any(test => test.Failed);
}
