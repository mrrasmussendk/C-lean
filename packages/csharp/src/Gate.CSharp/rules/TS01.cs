// TS01: A test must contain at least one assertion
using System.Collections.Generic;
using System.Linq;
using Gate.CSharp.Analysis;
using Gate.CSharp.Model;

namespace Gate.CSharp.Rules;

internal static class TS01
{
    public static IEnumerable<Finding> Check(FunctionUnit unit, Settings settings)
    {
        var assertions = TestCode.Assertions(unit.Body).Count() + TestCode.HelperAssertions(unit);
        if (!TestCode.IsTest(unit.Node) || assertions > 0)
        {
            return [];
        }
        var message = $"TS01: test {unit.Name} contains 0 assertions, minimum 1. "
            + "Assert on the observable result of the code under test.";
        return [Findings.OnFunction("TS01", unit, message)];
    }
}
