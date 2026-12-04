using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

internal static class ApiFiles
{
    public const string Manifest = ".gate/api.json";
    public const string OfflineBase = ".gate/base/api.json";

    public static ApiRevision Read(string root, string baseTree)
    {
        var headPath = Path.Combine(root, Manifest);
        var basePath = Path.Combine(baseTree.Length > 0 ? baseTree : root, baseTree.Length > 0 ? Manifest : OfflineBase);
        if (baseTree.Length == 0 && Files.Exists(headPath) && !Files.Exists(basePath))
        {
            throw new GateFailure($"{OfflineBase}: compatibility needs a saved base contract in offline mode. Copy the base revision's {Manifest} here; for an initially empty API use {{\"operations\":[]}}.");
        }

        return new ApiRevision(ReadExisting(basePath), ReadExisting(headPath));
    }

    private static IReadOnlyList<ApiOperation> ReadExisting(string path) =>
        Files.Exists(path) ? Documents.Read(path, ApiText.Read) : [];
}
