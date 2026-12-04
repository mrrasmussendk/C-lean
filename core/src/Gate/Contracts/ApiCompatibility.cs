using Gate.Model;

namespace Gate.Contracts;

/// <summary>Inputs may widen and outputs may narrow. Behavioral claims outside the declared model remain unproved.</summary>
internal static class ApiCompatibility
{
    public static IReadOnlyList<Finding> Check(CheckInput input) =>
        Compare(input.Api).Select(problem => Blocking.At("API.compatibility", new Location(".gate/api.json", 0), problem)).ToList();

    public static IReadOnlyList<string> Compare(ApiRevision revision) =>
        revision.Base.SelectMany(before => Changes(before, revision.Head.FirstOrDefault(after => after.Id == before.Id))).ToList();

    private static IEnumerable<string> Changes(ApiOperation before, ApiOperation? after)
    {
        if (after is null)
        {
            return [$"{before.Id}: the published operation was removed. Restore it or publish a distinct version."];
        }

        var parameters = before.Parameters.SelectMany((parameter, index) => ParameterChanges(before.Id, parameter, after.Parameters.ElementAtOrDefault(index)));
        var added = after.Parameters.Skip(before.Parameters.Count).Where(parameter => parameter.Required)
            .Select(parameter => $"{before.Id}: new parameter {parameter.Name} is required; existing callers omit it.");
        var result = !after.Result.SubsetOf(before.Result) ? new[] { $"{before.Id}: result domain widened or changed type, weakening the previous postcondition." } : [];
        return parameters.Concat(added).Concat(result);
    }

    private static IEnumerable<string> ParameterChanges(string operation, ApiParameter before, ApiParameter? after)
    {
        if (after is null || before.Name != after.Name)
        {
            return [$"{operation}: parameter {before.Name} was removed, renamed or reordered."];
        }

        return (!before.Required && after.Required || !before.Domain.SubsetOf(after.Domain))
            ? [$"{operation}: parameter {before.Name} has a stronger precondition (requiredness or accepted values)."]
            : [];
    }
}
