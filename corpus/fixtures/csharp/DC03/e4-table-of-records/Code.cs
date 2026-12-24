using System.Collections.Generic;

namespace Fixture;

public sealed record Relic(double Chance, int Runs);

public static class Code
{
    private static readonly Dictionary<string, Relic> Relics = new()
    {
        { "intact", new Relic(0.26, 20) },
        { "wrecked", new Relic(Chance: 0.14, Runs: 3) },
    };

    private static readonly Dictionary<string, Relic> Copies = new()
    {
        ["intact"] = new Relic(0.52, 40),
        ["wrecked"] = new Relic(0.28, 6),
    };

    public static int Runs(string name)
    {
        return Relics[name].Runs + Copies[name].Runs;
    }
}
