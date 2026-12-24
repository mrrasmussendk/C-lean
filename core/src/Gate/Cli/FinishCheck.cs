using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>
/// The check of finished work: the native rules on every changed file, and what the change does to architecture.yaml.
/// It reports what the full check would block, as far as one analysis of the working tree can tell.
/// </summary>
internal static class FinishCheck
{
    private const string StartTree = "finish";

    public static Examined Examine(string root, IReadOnlyList<string> files)
    {
        var started = Surroundings.Seconds();
        var config = InputReader.Config(root);
        var architecture = InputReader.Architecture(root);
        var languages = FileCheck.ByLanguage(config, files).Select(group => group.Language).ToList();
        var own = files.Where(file => !Glob.MatchesAny(config.Protected, file) && !file.StartsWith(C6Hardening.ConflictDirectory)).ToList();
        if (languages.Count == 0 && (own.Count == 0 || architecture.Structure.Count == 0))
        {
            return new Examined(false, [], 0);
        }

        var now = Analyzed(new Analysis(root, root, Path.Combine(root, Layout.EditOut)), languages);
        IReadOnlyList<Finding> found =
        [
            .. now.Findings.Where(finding => files.Contains(finding.Where.File)),
            .. own.Count == 0 ? [] : ProjectStructure.Of(architecture.Structure, ProjectFiles.Working(root, config, architecture), own),
            .. C2ArchitectureDelta.Unplaced(now.Graph, own),
            .. Forbidden(root, architecture, now.Graph, languages),
        ];
        return FileCheck.Weighed(root, config, found) with { Seconds = Surroundings.Seconds() - started };
    }

    private static Snapshot Analyzed(Analysis analysis, IReadOnlyList<string> languages)
    {
        NativeRunner.AnalyzeOnly(analysis, languages);
        return SnapshotReader.Read(analysis.Out, languages);
    }

    /// <summary>
    /// The dependencies between components that the change adds and architecture.yaml does not allow. Those the branch
    /// started with do not block a merge, so where it started is analyzed as well, but only when there is one to judge.
    /// </summary>
    private static IReadOnlyList<Finding> Forbidden(string root, Architecture architecture, Graph now, IReadOnlyList<string> languages)
    {
        var suspects = C2ArchitectureDelta.ComponentEdges(now).Except(architecture.Edges).ToList();
        if (suspects.Count == 0)
        {
            return [];
        }

        try
        {
            var tree = GitChange.Tree(root, StartTree, GitChange.Start(root));
            var before = Analyzed(new Analysis(root, tree, Path.Combine(root, Layout.StartOut)), languages);
            return suspects.Except(C2ArchitectureDelta.ComponentEdges(before.Graph)).Select(edge => C2ArchitectureDelta.Forbidden(now, edge)).ToList();
        }
        catch (GateFailure)
        {
            // Where the start cannot be analyzed nothing says which dependencies are new. The full check decides.
            return [];
        }
    }
}
