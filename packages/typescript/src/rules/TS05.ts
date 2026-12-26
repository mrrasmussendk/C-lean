// TS05: A test must not assert only on the calls its test doubles received
import { onSymbol } from "../analysis/report";
import { isInteraction } from "../analysis/assertionStrength";
import { testBodies } from "../analysis/testBodies";
import type { Finding } from "../model/finding";
import type { Project } from "../model/project";

const ADVICE = "Also assert on what the code under test returned or changed, unless the call itself is the behaviour";

export function TS05(project: Project): Finding[] {
  return testBodies(project)
    .filter((body) => body.assertions.length > 0 && !body.helped && body.assertions.every(isInteraction))
    .map((body) =>
      onSymbol("TS05", body.test,
        `test ${body.test.name} makes ${body.assertions.length} assertions, all on the calls its doubles received. ${ADVICE}`));
}
