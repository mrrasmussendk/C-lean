// TS04: A test must not assert only on constants, on a value compared with itself, or on a value merely being present
using System.Collections.Generic;
using System.Linq;
using Gate.CSharp.Analysis;
using Gate.CSharp.Model;

namespace Gate.CSharp.Rules;

internal static class TS04
{
    public static IEnumerable<Finding> Check(FunctionUnit unit, Settings settings)
    {
        var assertions = TestCode.Assertions(unit.Body).ToList();
        if (!TestCode.IsTest(unit.Node) || assertions.Count == 0 || !assertions.All(AssertionStrength.IsVacuous)
            || TestCode.HelperAssertions(unit) > 0)
        {
            return [];
        }
        var message = $"TS04: test {unit.Name} makes {assertions.Count} assertions, and all hold for almost any code. "
            + "Assert on the exact value or effect the code under test should produce.";
        return [Findings.OnFunction("TS04", unit, message)];
    }
}
