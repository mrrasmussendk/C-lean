// TS06: A test must not depend on the real clock, unseeded randomness, a remote host or a file it writes at a fixed path
import { causes } from "../analysis/repeatability";
import { onSymbol, testFiles } from "../analysis/report";
import { isTestBody } from "../analysis/tests";
import type { Finding } from "../model/finding";
import type { Project } from "../model/project";

const ADVICE = "Use a fixed time, a seeded generator, a local replacement for the host, or a temporary directory";

export function TS06(project: Project): Finding[] {
  return testFiles(project).flatMap((unit) =>
    unit.functions
      .filter((fn) => isTestBody(fn.node))
      .map((test) => ({ test, found: causes(unit, test.node) }))
      .filter((measured) => measured.found.length > 0)
      .map(({ test, found }) =>
        onSymbol("TS06", test, `test ${test.name} depends on ${found.join(", ")}. ${ADVICE}`)));
}
