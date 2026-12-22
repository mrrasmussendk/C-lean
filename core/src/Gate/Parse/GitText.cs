using System.Text.RegularExpressions;
using Gate.Model;

namespace Gate.Parse;

/// <summary>Output of `git log` and `git diff`, as requested by Collect/GitChange.</summary>
internal static class GitText
{
    public const string CommitMark = "\u0001";
    public const string FieldMark = "\u0002";

    private const int RenameFields = 3;
    private const int FirstCoAuthor = 2;
    private const string HunkPattern = @"^@@ -\S+ \+(?<start>\d+)(?:,(?<count>\d+))? @@";
    private const string FilePrefix = "+++ b/";

    public static IReadOnlyList<Commit> Commits(string log) =>
        log.Split(CommitMark, StringSplitOptions.RemoveEmptyEntries).Select(Commit).ToList();

    /// <summary>Git emits NUL-separated metadata, old path and new path, then a second NUL and the patch.</summary>
    public static IReadOnlyList<FileMove> Moves(string diff)
    {
        if (diff.Split("\0\0") is not [var raw, var patch])
        {
            return [];
        }

        var edits = Lines(patch).ToLookup(line => line.Path);
        var moves = new List<FileMove>();
        foreach (var row in raw.Split('\0').Chunk(RenameFields))
        {
            if (row is not [var metadata, var from, var to]
                || metadata.Split(' ') is not [var oldMode, var newMode, var previous, var current, var status])
            {
                return [];
            }

            // Only equal blobs can lose every range. Edited moves require a matching filename and actual hunks.
            if (oldMode is ":100644" or ":100755" && oldMode == ":" + newMode && status.StartsWith('R')
                && Path.GetExtension(from) == Path.GetExtension(to)
                && (previous == current || (Path.GetFileName(from) == Path.GetFileName(to) && edits.Contains(to))))
            {
                moves.Add(new FileMove(from, to, edits[to].ToList()));
            }
        }

        return moves;
    }

    /// <summary>
    /// The lines the head has that the base has not. A file's name is read from its header only: the lines between
    /// `diff --git` and the first hunk. A changed line can look like a header (`+++ b/other`), and must not be taken for one.
    /// </summary>
    public static IReadOnlyList<LineRange> Lines(string diff)
    {
        var ranges = new List<LineRange>();
        var path = "";
        var header = false;
        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith(FileMark))
            {
                path = "";
                header = true;
            }
            else if (header && HeaderPath(line) is { Length: > 0 } name)
            {
                path = name;
            }
            else if (line.StartsWith("@@ ") && Regex.Match(line, HunkPattern) is { Success: true } match)
            {
                header = false;
                var range = Range(path, match);
                if (path.Length > 0 && range.End >= range.Start)
                {
                    ranges.Add(range);
                }
            }
        }

        return ranges;
    }

    /// <summary>The path a `+++` header line names, plain or quoted; empty for any other line and for /dev/null.</summary>
    private static string HeaderPath(string line) =>
        line.StartsWith(FilePrefix) ? line[FilePrefix.Length..].TrimEnd('\t', '\r')
        : line.StartsWith(QuotedPrefix) ? Regex.Unescape(line[QuotedPrefix.Length..].TrimEnd('\t', '\r', '"'))
        : "";

    private const string FileMark = "diff --git ";

    /// <summary>How git writes the header of a file whose name holds a quote, a tab or a backslash: quoted, with escapes.</summary>
    private const string QuotedPrefix = "+++ \"b/";

    private static Commit Commit(string entry)
    {
        var lines = entry.Split(['\n', '\0'], StringSplitOptions.RemoveEmptyEntries);
        var fields = lines[0].Split(FieldMark);
        return new Commit(fields[0], fields[1], lines.Skip(1).ToList())
        {
            CoAuthors = fields.Skip(FirstCoAuthor).Where(person => person.Length > 0).ToList(),
        };
    }

    private static LineRange Range(string path, Match match)
    {
        var start = int.Parse(match.Groups["start"].Value);
        var count = match.Groups["count"].Success ? int.Parse(match.Groups["count"].Value) : 1;
        return new LineRange(path, start, start + count - 1);
    }
}
