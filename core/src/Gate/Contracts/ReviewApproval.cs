using Gate.Model;

namespace Gate.Contracts;

/// <summary>Only a review of this exact revision counts. Comments alone never grant or revoke approval.</summary>
internal static class ReviewApproval
{
    public static IReadOnlySet<string> Approved(ReviewPolicy policy, PullRequest pull, IReadOnlyList<Review> reviews) =>
        reviews.Where(review => policy.Reviewers.Contains(review.Login) && !review.Login.Equals(pull.Author, StringComparison.OrdinalIgnoreCase))
            .Where(review => review.State is not ("COMMENTED" or "PENDING"))
            .GroupBy(review => review.Login, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Last())
            .Where(review => review.State == "APPROVED" && review.Commit == pull.Head)
            .Select(review => review.Login)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
