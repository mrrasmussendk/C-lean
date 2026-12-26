namespace Gate.Cli;

/// <summary>The workflow and review ownership that an initialized project can require on its protected branch.</summary>
internal static class GitHubTemplates
{
    /// <summary>The workflow with the adapters it installs, and what the tests need on a new machine.</summary>
    public static string WorkflowFor(IEnumerable<string> languages, IEnumerable<string> machine) =>
        Workflow.Replace("{languages}", string.Join(",", languages.DefaultIfEmpty("none")))
            .Replace("{machine}", string.Concat(machine.Where(command => command.Length > 0).Distinct().Select(command => $"      # What the tests need.\n      - run: {command}\n")));

    private const string Workflow = """
        name: gate
        on:
          pull_request:
          pull_request_review:
            types: [submitted, edited, dismissed]
        permissions:
          contents: read
          pull-requests: read
        jobs:
          gate:
            runs-on: ubuntu-latest
            steps:
              - uses: actions/checkout@v4
                with:
                  ref: ${{ github.event.pull_request.head.sha }}
                  fetch-depth: 0
                  persist-credentials: false
              # Installs the gate and puts it on the PATH. Pin a tag instead of main once there is one.
              - uses: mrrasmussendk/C-lean@main
                with:
                  languages: "{languages}"
        {machine}      # Hooks give fast feedback only. This job is the gate: exit codes 1, 2 and 3 all fail it.
              - run: c-lean doctor
              - run: c-lean check --base "$CLEAN_BASE"
                env:
                  CLEAN_BASE: ${{ github.event.pull_request.base.sha }}
                  CLEAN_PR_NUMBER: ${{ github.event.pull_request.number }}
                  CLEAN_GITHUB_TOKEN: ${{ github.token }}

        """;

    public const string Owners = """
        # Protected paths of the gate. Name a human owner for each so the implementer cannot merge an edit.
        # /gate.yaml          <owner>
        # /.c-leanignore      <owner>
        # /architecture.yaml  <owner>
        # /gate.lock          <owner>
        # /.gate/             <owner>
        # /changes/           <owner>
        # /.github/           <owner>

        """;
}
