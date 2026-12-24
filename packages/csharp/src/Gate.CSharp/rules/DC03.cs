// DC03: A numeric literal other than -1, 0 and 1 must be a named constant in production code
using System.Collections.Generic;
using System.Linq;
using Gate.CSharp.Analysis;
using Gate.CSharp.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gate.CSharp.Rules;

internal static class DC03
{
    public static IEnumerable<Finding> Check(SourceFile file, Settings settings) =>
        file.Tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>()
            .Where(literal => literal.IsKind(SyntaxKind.NumericLiteralExpression))
            .Where(literal => !IsAllowedValue(literal) && !IsNamed(Table(Outermost(literal))))
            .Select(literal => Findings.OnLine("DC03", file, Lines.Of(literal), Message(literal)));

    private static string Message(LiteralExpressionSyntax literal) =>
        $"DC03: numeric literal {literal.Token.Text} is not one of -1, 0 and 1 and has no name. "
        + "Declare it as a named constant and use the name.";

    private static bool IsAllowedValue(LiteralExpressionSyntax literal) =>
        System.Convert.ToDouble(literal.Token.Value, System.Globalization.CultureInfo.InvariantCulture) is 0 or 1;

    /// <summary>The literal with its sign and parentheses, so that the whole initializer can be recognised.</summary>
    private static SyntaxNode Outermost(SyntaxNode expression) =>
        expression.Parent is ParenthesizedExpressionSyntax or PrefixUnaryExpressionSyntax
            ? Outermost(expression.Parent) : expression;

    /// <summary>The outermost collection literal that holds the value as an element, or the value itself.</summary>
    private static SyntaxNode Table(SyntaxNode value) => value.Parent switch
    {
        ArgumentSyntax { Parent: ArgumentListSyntax { Parent: BaseObjectCreationExpressionSyntax row } } =>
            Row(value, row),
        AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax, Parent: InitializerExpressionSyntax entries } =>
            Table(Creation(entries)),
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { Parent: BaseObjectCreationExpressionSyntax row } } =>
            Row(value, row),
        InitializerExpressionSyntax list when !list.IsKind(SyntaxKind.ObjectInitializerExpression) =>
            Table(Creation(list)),
        ExpressionElementSyntax { Parent: CollectionExpressionSyntax collection } => Table(collection),
        _ => value,
    };

    /// <summary>A record in a table is a row like any other. A record that stands alone does not name its values.</summary>
    private static SyntaxNode Row(SyntaxNode value, BaseObjectCreationExpressionSyntax row) =>
        Table(row) is var table && table == row ? value : table;

    /// <summary>`new[] { ... }` and `new T { ... }` as a whole, or the bare initializer.</summary>
    private static SyntaxNode Creation(InitializerExpressionSyntax list) =>
        list.Parent is ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax
            or BaseObjectCreationExpressionSyntax
            ? list.Parent
            : list;

    private static bool IsNamed(SyntaxNode value) => value.Parent switch
    {
        EqualsValueClauseSyntax { Parent: EnumMemberDeclarationSyntax } => true,
        EqualsValueClauseSyntax { Parent.Parent.Parent: FieldDeclarationSyntax field } => IsConstant(field.Modifiers),
        EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax local } =>
            IsConstant(local.Modifiers),
        _ => false,
    };

    private static bool IsConstant(SyntaxTokenList modifiers) =>
        modifiers.Any(SyntaxKind.ConstKeyword)
            || (modifiers.Any(SyntaxKind.StaticKeyword) && modifiers.Any(SyntaxKind.ReadOnlyKeyword));
}
