namespace Gate.Model;

/// <summary>
/// A fitness function a repository adds to the gate: one file under .gate/fitness. A command measures one number
/// on the whole code, and the number is held to a fixed limit, to what the base of the change measures, or both.
/// </summary>
internal sealed record FitnessFunction(string Id, string Definition, Severity Severity, string Command)
{
    public const string Down = "down";
    public const string Up = "up";
    public const double DefaultTimeoutSeconds = 300;

    /// <summary>The measurement must not be above this.</summary>
    public double? Max { get; init; }

    /// <summary>Explicit identity for constraints on the same measurement and scale; empty means this ID only.</summary>
    public string Metric { get; init; } = "";

    /// <summary>The measurement must not be below this.</summary>
    public double? Min { get; init; }

    /// <summary>`down`: the measurement must not be above the base's. `up`: not below it. Empty: the base is not measured.</summary>
    public string Ratchet { get; init; } = "";

    /// <summary>What the number counts, for the report.</summary>
    public string Unit { get; init; } = "";

    /// <summary>Globs: the function is measured only when the change touches a matching file. Empty: on every change.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>What to do when the limit is broken.</summary>
    public string Fix { get; init; } = "";

    public double TimeoutSeconds { get; init; } = DefaultTimeoutSeconds;
}

/// <summary>What a fitness function is judged on: the number at the head, and at the base when it has a ratchet and the base could be measured.</summary>
internal sealed record FitnessEvidence(FitnessFunction Function, double Head)
{
    public double? Base { get; init; }
}

/// <summary>What a repository adds to the gate: its own rules and its own fitness functions.</summary>
internal sealed record Extensions(IReadOnlyList<CustomRule> Rules, IReadOnlyList<FitnessFunction> Fitness);
