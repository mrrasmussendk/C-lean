namespace Fixture;

public sealed record Relic(double Chance, int Runs);

public static class Code
{
    private static readonly Relic Intact = new Relic(
        0.26,
        20);

    public static int Runs()
    {
        return Intact.Runs;
    }
}
