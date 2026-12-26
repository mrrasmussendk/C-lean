using System.Text.RegularExpressions;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// Works out from a project's files how its tests run, so that a new repository needs no hand-written command. It
/// answers only for a runner it recognizes; a wrong command would be worse than none.
/// </summary>
internal sealed record TestDetection(string Root, IReadOnlyList<string> Tree)
{
    private const string Python = "python3 -m pytest -q --junitxml=\"$GATE_JUNIT\" $GATE_TEST_FILES";
    private const string NodeReport = "--test --test-reporter=junit --test-reporter-destination=\"$GATE_JUNIT\"";

    public TestSetup For(string language) => language switch
    {
        "python" => ForPython(),
        "javascript" or "typescript" => ForNode(language),
        "csharp" => ForCSharp(),
        _ => new TestSetup("") { Hint = "it must write JUnit XML to $GATE_JUNIT" },
    };

    private TestSetup ForPython()
    {
        var tests = Tree.Where(path => Regex.IsMatch(Path.GetFileName(path), @"^(test_.*|.*_test)\.py$")).ToList();
        if (tests.Count == 0)
        {
            return new TestSetup("") { Hint = "no test was found; add one and run `c-lean init` again" };
        }

        return UsesPytest(tests) ? Pytest() : new TestSetup($"{SourcePath()}gate-python unittest{Start(tests)}") { Machine = Installed("") };
    }

    private bool UsesPytest(IReadOnlyList<string> tests) =>
        Tree.Contains("pytest.ini") || Tree.Any(path => Path.GetFileName(path) == "conftest.py")
        || new[] { "pyproject.toml", "setup.cfg", "tox.ini" }.Concat(Requirements()).Any(file => Text(file).Contains("pytest"))
        || !tests.Any(path => Text(path).Contains("unittest"));

    private TestSetup Pytest() =>
        Tree.Contains("uv.lock")
            ? new TestSetup($".venv/bin/{Python}") { Setup = "uv sync --quiet", Machine = "python3 -m pip install uv" }
            : new TestSetup(SourcePath() + Python) { Machine = Installed(" pytest") };

    /// <summary>An editable install points at the working tree. The path makes a checkout test its own sources.</summary>
    private string SourcePath() => Tree.Any(path => path.StartsWith("src/") && path.EndsWith(".py")) ? "PYTHONPATH=src " : "";

    /// <summary>unittest finds tests from the top only through packages, so a plain directory of tests is named.</summary>
    private string Start(IReadOnlyList<string> tests)
    {
        var tops = tests.Select(path => path.Contains('/') ? path.Split('/')[0] : "").Distinct().ToList();
        return tops is [{ Length: > 0 } top] && !Tree.Contains($"{top}/__init__.py") ? $" --start {top}" : "";
    }

    private string Installed(string runner)
    {
        var project = Text("pyproject.toml");
        var extra = Regex.Match(project, @"^(dev|tests?)\s*=\s*\[", RegexOptions.Multiline);
        var itself = project.Contains("[build-system]") ? extra.Success && project.Contains("[project.optional-dependencies]") ? $" \".[{extra.Groups[1].Value}]\"" : " ." : "";
        var packages = string.Concat(Requirements().Select(file => $" -r {file}")) + itself + runner;
        return packages.Length == 0 ? "" : $"python3 -m pip install{packages}";
    }

    private IEnumerable<string> Requirements() => Tree.Where(path => Regex.IsMatch(path, @"^requirements[\w-]*\.txt$"));

    private TestSetup ForNode(string language)
    {
        var package = PackageJson.Read(Text("package.json"));
        var command = package.Dependencies.Contains("vitest") ? "npx vitest run --reporter=junit --outputFile=\"$GATE_JUNIT\" $GATE_TEST_FILES"
            : package.Dependencies.Contains("jest") && package.Dependencies.Contains("jest-junit") ? "JEST_JUNIT_OUTPUT_FILE=\"$GATE_JUNIT\" npx jest --reporters=jest-junit $GATE_TEST_FILES"
            : package.Dependencies.Contains("mocha") ? "npx mocha --reporter xunit --reporter-option output=\"$GATE_JUNIT\" $GATE_TEST_FILES"
            : NodeRunner(package.TestScript, language);
        return new TestSetup(command)
        {
            Setup = NodeInstall(package),
            Hint = package.Dependencies.Contains("jest") ? "jest needs a reporter: run `npm install --save-dev jest-junit`, then `c-lean init` again"
                : "vitest, jest, mocha or `node --test` was not found in package.json; the command must write JUnit XML to $GATE_JUNIT",
        };
    }

    /// <summary>The project's own `node --test` script with a report added, or plain `node --test` where test files import node:test.</summary>
    private string NodeRunner(string script, string language)
    {
        if (Regex.IsMatch(script, @"^node\s[^&|;]*--test(\s|$)"))
        {
            return Regex.Replace(script, @"--test(?=\s|$)", NodeReport.Replace("$", "$$")) + (script.TrimEnd().EndsWith("--test") ? " $GATE_TEST_FILES" : "");
        }

        var own = LanguageFiles.BuiltIn[language];
        return Tree.Any(path => own.Any(path.EndsWith) && Text(path).Contains("node:test")) ? $"node {NodeReport} $GATE_TEST_FILES" : "";
    }

    private string NodeInstall(NodePackage package) =>
        Tree.Contains("pnpm-lock.yaml") ? "pnpm install --frozen-lockfile"
        : Tree.Contains("yarn.lock") ? "yarn install"
        : Tree.Contains("package-lock.json") ? "npm ci"
        : package.Dependencies.Count > 0 ? "npm install"
        : "";

    private TestSetup ForCSharp()
    {
        var projects = Tree.Where(path => path.EndsWith(".csproj") && Text(path).Contains("Microsoft.NET.Test.Sdk")).ToList();
        return projects is [var project]
            ? new TestSetup($"dotnet test \"{project}\" ${{GATE_BUILT:+--no-build}} --logger \"trx;LogFileName=$GATE_JUNIT\"") { Setup = $"dotnet restore \"{project}\"" }
            : new TestSetup("") { Hint = $"{projects.Count} test projects were found, and one command must write one report to $GATE_JUNIT" };
    }

    private string Text(string path) => Files.Read(Path.Combine(Root, path));
}
