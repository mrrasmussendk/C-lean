using System.Collections.Generic;
using System.Linq;
using Gate.CSharp.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gate.CSharp.Graph;

/// <summary>Bind explicit using directives even when no member is called. Only analyzed source trees
/// can be endpoints, excluding metadata, generated code and the compiler's implicit usings.</summary>
internal static class GraphImports
{
    public static GraphNode Module(SourceFile file) =>
        new(Id(file), "module", file.Component, file.Path, 1, file.IsTest, false, false, false);

    // The slash keeps module IDs distinct from types such as class cs in namespace Foo, in Foo.cs.
    private static string Id(SourceFile file) => $"csharp:{file.Assembly}:./{file.Path}";

    public static IEnumerable<GraphEdge> Of(IReadOnlyList<SourceFile> files)
    {
        var modules = files.ToDictionary(file => file.Tree, Id);
        return files.SelectMany(file => file.Tree.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>()
            .SelectMany(directive => Targets(file.Model, directive))
            .Where(modules.ContainsKey)
            .Select(tree => new GraphEdge(Id(file), modules[tree], "import")));
    }

    private static IEnumerable<SyntaxTree> Targets(SemanticModel model, UsingDirectiveSyntax directive)
    {
        var target = directive.NamespaceOrType;
        var symbol = model.GetSymbolInfo(target).Symbol;
        var isStatic = directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword);
        if (symbol is INamespaceSymbol space && !isStatic)
        {
            return NamespaceFiles(space);
        }
        if (symbol is not ITypeSymbol or IErrorTypeSymbol || (!isStatic && directive.Alias is null))
        {
            return [];
        }
        // A type alias can also name local types inside a constructed generic or tuple.
        return target.DescendantNodesAndSelf().OfType<SimpleNameSyntax>()
            .Select(name => model.GetSymbolInfo(name).Symbol)
            .OfType<INamedTypeSymbol>()
            .SelectMany(type => type.OriginalDefinition.DeclaringSyntaxReferences)
            .Select(reference => reference.SyntaxTree);
    }

    /// <summary>A namespace can span files and assemblies. Only a single, local defining file
    /// gives a namespace import a definite target. Never fan it out to all files sharing the name.</summary>
    private static IEnumerable<SyntaxTree> NamespaceFiles(INamespaceSymbol space)
    {
        const int ambiguousFileCount = 2;
        if (space.Locations.Any(location => !location.IsInSource))
        {
            return [];
        }
        var trees = space.GetTypeMembers().SelectMany(type => type.DeclaringSyntaxReferences)
            .Select(reference => reference.SyntaxTree).Distinct().Take(ambiguousFileCount).ToList();
        return trees.Count == 1 ? trees : [];
    }
}
