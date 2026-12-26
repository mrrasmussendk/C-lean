// TS05: A test must not assert only on the calls its test doubles received
using System.Collections.Generic;
using System.Linq;
using Gate.CSharp.Analysis;
using Gate.CSharp.Model;

namespace Gate.CSharp.Rules;

internal static class TS05
{
    public static IEnumerable<Finding> Check(FunctionUnit unit, Settings settings)
    {
        var assertions = TestCode.Assertions(unit.Body).ToList();
        if (!TestCode.IsTest(unit.Node) || assertions.Count == 0 || !assertions.All(AssertionStrength.IsInteraction)
            || TestCode.HelperAssertions(unit) > 0)
        {
            return [];
        }
        var message = $"TS05: test {unit.Name} makes {assertions.Count} assertions, all on the calls its doubles received. "
            + "Also assert on what the code returned or changed, unless the call itself is the behaviour.";
        return [Findings.OnFunction("TS05", unit, message)];
    }
}
