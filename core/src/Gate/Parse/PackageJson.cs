using System.Text.Json;
using Gate.Model;

namespace Gate.Parse;

internal static class PackageJson
{
    /// <summary>Empty when the file is absent or is not JSON.</summary>
    public static NodePackage Read(string text)
    {
        if (!Json.IsObject(text))
        {
            return new NodePackage("", []);
        }

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        return new NodePackage(
            Json.Text(Json.Object(root, "scripts"), "test"),
            new[] { "dependencies", "devDependencies" }.SelectMany(kind => Json.Members(root, kind)).Select(member => member.Name).ToList());
    }
}
