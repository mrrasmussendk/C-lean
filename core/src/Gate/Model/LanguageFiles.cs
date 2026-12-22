namespace Gate.Model;

/// <summary>Built-in file associations, extended by packages.&lt;language&gt;.extensions in gate.yaml.</summary>
internal static class LanguageFiles
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> BuiltIn =
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["csharp"] = [".cs"],
            ["typescript"] = [".ts", ".tsx", ".mts", ".cts"],
            ["javascript"] = [".js", ".jsx", ".mjs", ".cjs"],
            ["python"] = [".py"],
        };

    public static IReadOnlyList<string> Extensions(Config config, string language) =>
        config.Extensions.GetValueOrDefault(language, BuiltIn.GetValueOrDefault(language, []));
}
