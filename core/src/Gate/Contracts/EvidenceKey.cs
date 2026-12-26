// When the results of an earlier test run may stand for a new one: only when everything they were made from is the same.
using System.Security.Cryptography;
using System.Text;

namespace Gate.Contracts;

internal static class EvidenceKey
{
    /// <summary>What the gate itself keeps in a repository. The findings are judged again from it each time, so it cannot make a test result stale.</summary>
    private static readonly IReadOnlyList<string> Own = [C1ChangeRecord.Directory, C6Hardening.ConflictDirectory, ".gate/", "gate.lock"];

    public static string Of(string kind, IEnumerable<string> parts) =>
        $"{kind}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', parts))))}".ToLowerInvariant();

    /// <summary>The lines of `git ls-tree -r -z`, without the gate's own files. Each names a file and the hash of its content.</summary>
    public static string Sources(string listing) =>
        string.Join('\0', listing.Split('\0').Where(line => !Own.Any(own => line[(line.IndexOf('\t') + 1)..].StartsWith(own))));
}
