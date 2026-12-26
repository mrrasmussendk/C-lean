// TS04: A test must not assert only on constants, on a value compared with itself, or on a value merely being present
import { onSymbol } from "../analysis/report";
import { isVacuous } from "../analysis/assertionStrength";
import { testBodies } from "../analysis/testBodies";
import type { Finding } from "../model/finding";
import type { Project } from "../model/project";

const ADVICE = "Assert on the exact value or effect the code under test should produce";

export function TS04(project: Project): Finding[] {
  return testBodies(project)
    .filter((body) => body.assertions.length > 0 && !body.helped && body.assertions.every(isVacuous))
    .map((body) =>
      onSymbol("TS04", body.test,
        `test ${body.test.name} makes ${body.assertions.length} assertions, and all hold for almost any code. ${ADVICE}`));
}
