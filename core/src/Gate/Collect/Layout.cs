namespace Gate.Collect;

/// <summary>Where the gate's files are, relative to the repository root. Pure path arithmetic.</summary>
internal static class Layout
{
    public const string Config = "gate.yaml";
    public const string Architecture = "architecture.yaml";
    public const string Lock = "gate.lock";
    public const string ChangeSet = ".gate/changeset.yaml";
    public const string Baseline = ".gate/baseline.yaml";
    public const string Acknowledged = ".gate/acks.yaml";
    public const string Ignore = ".c-leanignore";
    public const string Rules = ".gate/rules";
    public const string Fitness = ".gate/fitness";
    public const string MutationIgnore = ".gate/mutation-ignore.yaml";
    public const string Waivers = ".gate/mutation-waivers.yaml";
    public const string HeadOut = ".gate/out";
    public const string BaseOut = ".gate/base";
    public const string Nightly = ".gate/nightly";
    public const string TraceEdges = "trace-edges.jsonl";
    /// <summary>What the head's tests did on the production code of the base, next to `tests.xml`.</summary>
    public const string Regression = "regression.xml";
    public const string EditOut = ".gate/edit";
    /// <summary>The analysis of where the branch started, for the check of finished work.</summary>
    public const string StartOut = ".gate/edit/start";
    public const string Attempts = ".gate/edit/attempts.tsv";
    public const string Ahead = ".gate/edit/ahead";
    public const string Sessions = ".gate/edit/sessions";
    /// <summary>The state and evidence of `c-lean run`, in a directory that git already ignores.</summary>
    public static string Run(string id) => $".gate/edit/runs/{FileName(id)}.json";

    public const string Log = ".gate/log/checks.jsonl";
    public const string Conflicts = "conflicts";

    /// <summary>The instruction files of the agents the gate knows: Claude Code reads the first, Codex and OpenCode the second.</summary>
    public static readonly IReadOnlyList<string> AgentInstructions = [ClaudeInstructions, "AGENTS.md"];

    public const string ClaudeInstructions = "CLAUDE.md";

    public const string ClaudeSettings = ".claude/settings.json";

    /// <summary>What steers an agent: its instructions and the hooks that check it. An agent that edits these checks itself.</summary>
    public static readonly IReadOnlyList<string> AgentFiles =
        [.. AgentInstructions, ClaudeSettings, ".claude/settings.local.json", ".claude/hooks/**", ".opencode/plugins/**"];

    /// <summary>What the hooks remember of one agent session.</summary>
    public static string Session(string id) => $"{Sessions}/{FileName(id)}";

    /// <summary>A name made of letters, digits and dashes only: an id from outside must not become a path.</summary>
    public static string FileName(string id) =>
        id.Any(char.IsAsciiLetterOrDigit) ? string.Concat(id.Where(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-')) : "unnamed";

    public const string Records = "changes";

    public static string Record(string id) => $"{Records}/{id}.yaml";

    public static bool IsRecord(string path) => Path.GetDirectoryName(path) == Records && Path.GetExtension(path) == ".yaml";
}
