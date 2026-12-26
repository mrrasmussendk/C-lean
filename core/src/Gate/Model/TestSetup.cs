namespace Gate.Model;

/// <summary>
/// How a project runs its tests, as `c-lean init` worked it out. Without a command, Hint says what a person does.
/// </summary>
internal sealed record TestSetup(string Command)
{
    /// <summary>Run once in a fresh checkout before the tests. Empty when nothing is needed.</summary>
    public string Setup { get; init; } = "";

    /// <summary>What a CI machine installs first, when the tests use the machine's own packages.</summary>
    public string Machine { get; init; } = "";

    public string Hint { get; init; } = "";
}

/// <summary>What package.json says about the tests.</summary>
internal sealed record NodePackage(string TestScript, IReadOnlyList<string> Dependencies);
