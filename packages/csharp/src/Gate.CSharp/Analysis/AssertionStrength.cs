using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gate.CSharp.Analysis;

/// <summary>How much an assertion shows: nothing about a value, only that a double was called, or something real.
/// </summary>
internal static class AssertionStrength
{
    private static readonly string[] Presence = ["NotNull", "IsNotNull", "NotBeNull", "ShouldNotBeNull"];

    private static readonly string[] Truths = ["True", "False", "IsTrue", "IsFalse", "BeTrue", "BeFalse", "ShouldBeTrue"];

    private static readonly string[] Equalities =
        ["Equal", "AreEqual", "Same", "AreSame", "StrictEqual", "Be", "BeEquivalentTo", "ShouldBe"];

    /// <summary>A search or a lookup by key: whether something is found is the result itself.</summary>
    private static readonly Regex Lookup = new("^(Find|Search|Match|Query|Get|Lookup|Select|TryGet)([A-Z]|$)");

    /// <summary>Holds for almost any code: constants, a value against itself, or a value that is merely there.
    /// </summary>
    public static bool IsVacuous(Assertion assertion)
    {
        var (name, values) = Check(assertion);
        return assertion.Actuals.Count > 0
            && (Presence.Contains(name) && !IsLookup(assertion.Actuals[0])
                || Truths.Contains(name) && values.Count > 0 && IsConstant(values[0])
                || Equalities.Contains(name) && values.Count > 1 && SaysNothing(values[0], values[1]));
    }

    /// <summary>A Verify or Received call has no actual value: it only checks what the double was asked.</summary>
    public static bool IsInteraction(Assertion assertion) => assertion.Actuals.Count == 0;

    /// <summary>The check an assertion makes and the values it compares. In `total.Should().Be(3)` the check is the
    /// call after `Should()`.</summary>
    private static (string Name, IReadOnlyList<ExpressionSyntax> Values) Check(Assertion assertion)
    {
        var call = assertion.Call;
        var name = CalledName(call);
        if (name != "Should")
        {
            var arguments = Arguments(call);
            return (name, name.StartsWith("Should") ? [.. assertion.Actuals, .. arguments] : arguments);
        }
        var next = call.Parent?.Parent as InvocationExpressionSyntax;
        return next is null ? ("", []) : (CalledName(next), [.. assertion.Actuals, .. Arguments(next)]);
    }

    private static bool IsLookup(ExpressionSyntax value) =>
        value is InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } call && Lookup.IsMatch(CalledName(call));

    private static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => "",
    };

    private static IReadOnlyList<ExpressionSyntax> Arguments(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.Select(argument => argument.Expression).ToList();

    /// <summary>Two constants, or one value twice. Calling a method twice checks that it is repeatable, so it counts.
    /// </summary>
    private static bool SaysNothing(ExpressionSyntax left, ExpressionSyntax right) =>
        IsConstant(left) && IsConstant(right)
        || !left.DescendantNodesAndSelf().Any(node => node is InvocationExpressionSyntax or ObjectCreationExpressionSyntax)
            && SyntaxFactory.AreEquivalent(left, right);

    private static bool IsConstant(ExpressionSyntax value) =>
        value is LiteralExpressionSyntax || value is PrefixUnaryExpressionSyntax { Operand: LiteralExpressionSyntax };
}
