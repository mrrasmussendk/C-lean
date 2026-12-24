namespace Gate.Model;

/// <summary>A filed conflict: the rule and the file it is about, both empty when it concerns the task as a whole.</summary>
internal sealed record Conflict(string Rule, string File)
{
    public bool Covers(Finding finding) => Rule.Length > 0 && finding.Rule == Rule && finding.Where.File == File;
}
