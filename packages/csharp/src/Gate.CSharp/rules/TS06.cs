// TS06: A test must not depend on the real clock, unseeded randomness, a remote host or a file it writes at a fixed path
using System.Collections.Generic;
using Gate.CSharp.Analysis;
using Gate.CSharp.Model;

namespace Gate.CSharp.Rules;

internal static class TS06
{
    public static IEnumerable<Finding> Check(FunctionUnit unit, Settings settings)
    {
        var causes = TestCode.IsTest(unit.Node) ? Repeatability.Causes(unit) : [];
        if (causes.Count == 0)
        {
            return [];
        }
        var message = $"TS06: test {unit.Name} depends on {string.Join(", ", causes)}. "
            + "Use a fixed time, a seeded generator, a local replacement for the host, or a temporary directory.";
        return [Findings.OnFunction("TS06", unit, message)];
    }
}
