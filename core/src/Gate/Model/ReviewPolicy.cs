namespace Gate.Model;

/// <summary>Reviewers allowed to confirm a change on the exact GitHub pull request head.</summary>
internal sealed record ReviewPolicy(string Repository, IReadOnlySet<string> Reviewers, int Required);

internal sealed record PullRequest(string Repository, string Author, string Head, string Base, string State);

internal sealed record Review(string Login, string State, string Commit);
