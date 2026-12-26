using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gate.CSharp.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gate.CSharp.Analysis;

/// <summary>What makes a test give another result on another day or machine: time, chance, remote hosts and fixed
/// paths.</summary>
internal static class Repeatability
{
    private static readonly string[] Sleeps = ["Thread.Sleep", "Task.Delay"];

    private static readonly Regex Remote = new(@"^https?://(?!localhost|127\.|\[::1\]|0\.0\.0\.0)");

    private static readonly Regex Writes = new(@"^(Write|Append|Create|Open(Write|Text)?$)");

    /// <summary>The APIs, in source order and without repeats, that keep the test from being repeatable.</summary>
    public static IReadOnlyList<string> Causes(FunctionUnit unit)
    {
        var nodes = unit.Body.DescendantNodesAndSelf().ToList();
        var effects = EffectApis.Uses(nodes, unit.File.Model).ToList();
        var calls = nodes.OfType<InvocationExpressionSyntax>().ToList();
        var clock = effects.Where(use => use.Group == "clock" && use.Api != "System.TimeProvider").Select(use => use.Api);
        var sleeps = calls.Select(call => call.Expression.ToString())
            .SelectMany(called => Sleeps.Where(sleep => called == sleep || called.EndsWith($".{sleep}")));
        var chance = nodes.OfType<BaseObjectCreationExpressionSyntax>().Where(made => IsUnseeded(made, unit.File.Model))
            .Select(_ => "new Random()")
            .Concat(calls.Where(call => call.Expression.ToString().Contains("Random.Shared.")).Select(_ => "Random.Shared"));
        return [.. clock.Concat(sleeps).Concat(chance).Concat(RemoteCalls(nodes, calls)).Concat(FixedWrites(calls)).Distinct()];
    }

    private static bool IsUnseeded(BaseObjectCreationExpressionSyntax made, SemanticModel model) =>
        made.ArgumentList is not { Arguments.Count: > 0 }
        && Symbols.Lookup(model, made)?.ContainingType.ToDisplayString() == "System.Random";

    /// <summary>A client that is given a handler talks to that handler, so only a plain client reaches out.</summary>
    private static IEnumerable<string> RemoteCalls(
        IReadOnlyList<SyntaxNode> nodes,
        IReadOnlyList<InvocationExpressionSyntax> calls)
    {
        var plain = nodes.OfType<ObjectCreationExpressionSyntax>()
            .Any(made => made.Type.ToString().EndsWith("HttpClient") && made.ArgumentList is not { Arguments.Count: > 0 });
        return plain ? calls.Select(FirstText).Where(address => Remote.IsMatch(address)) : [];
    }

    private static IEnumerable<string> FixedWrites(IReadOnlyList<InvocationExpressionSyntax> calls) =>
        from call in calls
        where call.Expression is MemberAccessExpressionSyntax member
            && member.Expression.ToString().Split('.').Last() == "File"
            && Writes.IsMatch(member.Name.Identifier.ValueText)
        let path = FirstText(call)
        where path.Length > 0
        select $"{call.Expression}(\"{path}\")";

    private static string FirstText(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal
            ? literal.Token.ValueText : "";
}
