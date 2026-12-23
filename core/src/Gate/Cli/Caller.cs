using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>Who runs a check: what a runner says in its environment, and else what the agent's hook says.</summary>
internal static class Caller
{
    public static RunContext FromEnvironment() =>
        new(Surroundings.Variable("GATE_SESSION"), Surroundings.Variable("GATE_AGENT"), Surroundings.Variable("GATE_MODEL"))
        {
            Attempt = int.TryParse(Surroundings.Variable("GATE_ATTEMPT"), out var attempt) ? attempt : 0,
            Version = DoctorCommand.CoreVersion,
        };

    public static RunContext Of(HookEvent hook)
    {
        var given = FromEnvironment();
        return given with
        {
            Session = Or(given.Session, hook.Session),
            Agent = Or(given.Agent, hook.Agent),
            Model = Or(given.Model, hook.Model),
        };
    }

    private static string Or(string first, string second) => first.Length > 0 ? first : second;
}
