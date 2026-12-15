using System.Text.Json;
using System.Text.RegularExpressions;
using Gate.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

internal static class ReviewText
{
    private const string Account = "^[a-zA-Z0-9][a-zA-Z0-9-]*\\z";
    private const string Repository = "^[a-zA-Z0-9][a-zA-Z0-9-]*/[a-zA-Z0-9_.-]+\\z";

    public static ReviewPolicy? Policy(YamlMappingNode root)
    {
        if (!root.Children.TryGetValue("approvals", out var node))
        {
            return null;
        }

        if (node is not YamlMappingNode map || map.Children.Keys.Any(key => key is not YamlScalarNode { Value: "repository" or "reviewers" or "required" }))
        {
            throw Invalid(node, "use a mapping with repository, reviewers and required");
        }

        var repository = Yaml.Text(map, "repository");
        if (!Regex.IsMatch(repository, Repository) || repository.Split('/')[1] is "." or "..")
        {
            throw Invalid(node, "set repository to the GitHub owner/name");
        }

        var reviewers = Reviewers(map, Yaml.Texts(root, "implementers"));
        var required = map.Children.ContainsKey("required") ? Yaml.Number(map, "required") : 1;
        return required > 0 && required <= reviewers.Count
            ? new ReviewPolicy(repository, reviewers, required)
            : throw Invalid(node, "required must be between 1 and the number of distinct reviewers");
    }

    private static IReadOnlySet<string> Reviewers(YamlMappingNode map, IReadOnlyList<string> implementers)
    {
        if (!map.Children.TryGetValue("reviewers", out var node) || node is not YamlSequenceNode list)
        {
            throw Invalid(map, "reviewers must be a list of GitHub logins");
        }

        var reviewers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in list.Children)
        {
            if (item is not YamlScalarNode { Value: { } login } || !Regex.IsMatch(login, Account)
                || implementers.Contains(login, StringComparer.OrdinalIgnoreCase) || !reviewers.Add(login))
            {
                throw Invalid(item, "use distinct GitHub logins and exclude implementers");
            }
        }

        return reviewers;
    }

    private static YamlException Invalid(YamlNode node, string reason) =>
        new(node.Start, node.End, $"approvals: {reason}");

    public static string Login(JsonElement user) =>
        Json.Text(user, "type") == "User" ? Json.Text(user, "login") : "";

    public static PullRequest Pull(JsonElement response)
    {
        var target = Json.Object(response, "base");
        return new PullRequest(Json.Text(Json.Object(target, "repo"), "full_name"), Json.Text(Json.Object(response, "user"), "login"),
            Json.Text(Json.Object(response, "head"), "sha"), Json.Text(target, "sha"), Json.Text(response, "state"));
    }

    /// <summary>GitHub returns reviews chronologically. Later decisions supersede earlier ones, including dismissals.</summary>
    public static IReadOnlyList<Review> Reviews(JsonElement pages)
    {
        if (pages.ValueKind != JsonValueKind.Array || pages.EnumerateArray().Any(page => page.ValueKind != JsonValueKind.Array))
        {
            throw new JsonException("expected paginated pull request reviews");
        }

        return pages.EnumerateArray().SelectMany(page => page.EnumerateArray())
            .Select(item => new Review(Login(Json.Object(item, "user")), Json.Text(item, "state"), Json.Text(item, "commit_id")))
            .ToList();
    }
}
