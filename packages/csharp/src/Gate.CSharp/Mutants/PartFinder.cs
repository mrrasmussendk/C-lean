using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gate.CSharp.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gate.CSharp.Mutants;

/// <summary>A condition, a call that is a statement, or a returned value, which a mutant replaces as a whole.</summary>
internal sealed record Part(string Mutator, SyntaxNode Node, string Replacement)
{
    public bool Logs { get; init; }
}

/// <summary>Finds what a mutant can replace where no operator need be involved.</summary>
internal static class PartFinder
{
    /// <summary>A condition that declares a variable is still evaluated, and its answer is dropped.</summary>
    public const string Dropped = " && false";

    private const string Empty = "default!";

    /// <summary>Empty already, or a truth value, which has a mutant of its own.</summary>
    private static readonly Regex Plain = new("^(null|default|true|false|0)!?$");

    /// <summary>One machine sees only one answer to a question about the platform.</summary>
    private static readonly Regex Platform = new(@"\b(OperatingSystem|RuntimeInformation|OSVersion)\b");

    public static IEnumerable<Part> Of(SyntaxNode root) => root.DescendantNodes().SelectMany(Parts);

    private static IEnumerable<Part> Parts(SyntaxNode node) => node switch
    {
        IfStatementSyntax branch => Condition(branch.Condition),
        WhileStatementSyntax loop => Condition(loop.Condition),
        ConditionalExpressionSyntax choice => Condition(choice.Condition),
        ExpressionStatementSyntax statement when IsCall(statement.Expression) =>
            [new Part("CallStatement", statement, "{ }") { Logs = LogCalls.IsLog(statement.Expression) }],
        ReturnStatementSyntax { Expression: { } value } => Returned(value),
        ArrowExpressionClauseSyntax body when Answers(body.Parent) => Returned(body.Expression),
        _ => [],
    };

    private static IEnumerable<Part> Condition(ExpressionSyntax condition)
    {
        var text = condition.ToString();
        return Plain.IsMatch(text) || Platform.IsMatch(text) ? []
            : [new Part("ConditionalExpression", condition, Declares(condition) ? $"({text}){Dropped}" : "false")];
    }

    /// <summary>`out var` or a pattern with a name: what stands after the condition needs the variable.</summary>
    public static bool Declares(SyntaxNode node) =>
        node.DescendantNodesAndSelf().Any(inner => inner is SingleVariableDesignationSyntax or DeclarationExpressionSyntax);

    private static IEnumerable<Part> Returned(ExpressionSyntax value) =>
        value is ThrowExpressionSyntax or RefExpressionSyntax || Plain.IsMatch(value.ToString()) ? []
            : [new Part("ReturnValue", value, Empty)];

    private static bool IsCall(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax => true,
        AwaitExpressionSyntax awaited => IsCall(awaited.Expression),
        ConditionalAccessExpressionSyntax access => IsCall(access.WhenNotNull),
        _ => false,
    };

    /// <summary>Whether the member with this body has a value. The body of a lambda is left alone.</summary>
    private static bool Answers(SyntaxNode? member) => member switch
    {
        MethodDeclarationSyntax method => !IsVoid(method.ReturnType),
        LocalFunctionStatementSyntax function => !IsVoid(function.ReturnType),
        AccessorDeclarationSyntax accessor => accessor.IsKind(SyntaxKind.GetAccessorDeclaration),
        PropertyDeclarationSyntax or IndexerDeclarationSyntax or BaseMethodDeclarationSyntax
            and (OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax) => true,
        _ => false,
    };

    private static bool IsVoid(TypeSyntax type) =>
        type is PredefinedTypeSyntax named && named.Keyword.IsKind(SyntaxKind.VoidKeyword);
}
