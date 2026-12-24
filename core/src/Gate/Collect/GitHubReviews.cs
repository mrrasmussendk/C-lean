using System.Text.Json;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

internal sealed class ReviewDenied(string message) : Exception(message);

/// <summary>Use the target branch's policy and live GitHub evidence before running any repository check commands.</summary>
internal static class GitHubReviews
{
    private const int TimeoutSeconds = 30;
    private const string Token = "CLEAN_GITHUB_TOKEN";

    public static string Approver(string root, ReviewPolicy policy)
    {
        var login = ReviewText.Login(Api(root, ["user"]));
        return policy.Reviewers.Contains(login) ? login
            : throw new ReviewDenied("Sign in to gh as a human listed in approvals.reviewers before approving the proposal.");
    }

    public static string? Require(string root, string baseRef, ChangeSet change, Config config)
    {
        var target = GitChange.Git(root, ["rev-parse", "--verify", $"{baseRef}^{{commit}}"]).Trim();
        var policy = TargetPolicy(root, target) ?? config.Approvals;
        if (policy is null)
        {
            return null;
        }

        var records = InputReader.Records(root, change, ("", ""));
        if (records.Count != 1 || records[0].Approval is not { } approval || !policy.Reviewers.Contains(approval.Approver))
        {
            throw new ReviewDenied("The change needs one record approved by a member of approvals.reviewers on the target branch.");
        }

        var head = GitChange.Git(root, ["rev-parse", "HEAD"]).Trim();
        CleanTree(root);
        var pullPath = PullPath(policy);
        var pull = ReviewText.Pull(Api(root, [pullPath]));
        if (pull.State != "open" || pull.Author.Length == 0 || !pull.Repository.Equals(policy.Repository, StringComparison.OrdinalIgnoreCase)
            || pull.Head != head || pull.Base != target)
        {
            throw new ReviewDenied("The open GitHub pull request must match approvals.repository, HEAD and the target commit. Fetch its latest revisions.");
        }

        var approved = ReviewApproval.Approved(policy, pull, Reviews(root, pullPath));
        if (!approved.Contains(approval.Approver) || approved.Count < policy.Required)
        {
            throw new ReviewDenied($"PR {pullPath} needs {policy.Required} distinct eligible reviews of {head}, including {approval.Approver}. The PR author cannot approve.");
        }

        Surroundings.PrintError($"C1.review: {head} approved on GitHub by {string.Join(", ", approved.Order())}.");
        return head;
    }

    /// <summary>A native adapter or project command must not replace the reviewed sources or record during collection.</summary>
    public static void CheckRevision(string root, string? head)
    {
        if (head is null)
        {
            return;
        }

        if (GitChange.Git(root, ["rev-parse", "HEAD"]).Trim() != head
            || GitChange.Git(root, ["status", "--porcelain", "--untracked-files=no"]).Length > 0)
        {
            throw new ReviewDenied("Tracked content changed while checking the reviewed commit. Restore a clean checkout and run again.");
        }
    }

    private static IReadOnlyList<Review> Reviews(string root, string pullPath)
    {
        var pages = Api(root, ["--paginate", "--slurp", $"{pullPath}/reviews?per_page=100"]);
        try
        {
            return ReviewText.Reviews(pages);
        }
        catch (JsonException)
        {
            throw new GateFailure("GitHub returned invalid review pages. Use a gh version with --paginate --slurp support.");
        }
    }

    private static ReviewPolicy? TargetPolicy(string root, string target)
    {
        if (GitChange.Git(root, ["ls-tree", "--name-only", target, "--", Layout.Config]).Length == 0)
        {
            return null;
        }

        var text = GitChange.Git(root, ["show", $"{target}:{Layout.Config}"]);
        try
        {
            return ReviewText.Policy(Yaml.Root(text));
        }
        catch (YamlDotNet.Core.YamlException invalid)
        {
            throw new GateFailure($"{target}:{Layout.Config}:{Malformed.Syntax(invalid)}");
        }
    }

    private static string PullPath(ReviewPolicy policy) =>
        int.TryParse(Surroundings.Variable("CLEAN_PR_NUMBER"), out var number) && number > 0
            ? $"repos/{policy.Repository}/pulls/{number}"
            : throw new GateFailure("Set CLEAN_PR_NUMBER to the open GitHub pull request number for verified approvals.");

    private static void CleanTree(string root)
    {
        var status = GitChange.Git(root, ["status", "--porcelain", "--untracked-files=all"]);
        if (status.Length > 0)
        {
            throw new ReviewDenied("GitHub reviews cover committed content only. Run the gate in a clean checkout of the pull request head.");
        }
    }

    private static JsonElement Api(string root, IReadOnlyList<string> args)
    {
        var token = Surroundings.Variable(Token);
        var variables = new Dictionary<string, string> { ["GH_PROMPT_DISABLED"] = "1" };
        if (token.Length > 0)
        {
            variables["GH_TOKEN"] = token;
        }

        var result = Processes.Run(new ProcessCall("gh", ["api", "--hostname", "github.com", .. args], root)
            { TimeoutSeconds = TimeoutSeconds, Variables = variables });
        if (result.ExitCode != 0)
        {
            throw new GateFailure($"GitHub approval check failed (gh exit {result.ExitCode}). Check gh authentication and pull request read access.");
        }

        try
        {
            using var document = JsonDocument.Parse(result.Output);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new GateFailure("GitHub approval check received invalid JSON from gh.");
        }
    }
}
