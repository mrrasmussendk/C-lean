/** The tests of a project with the assertions each makes, for the rules that judge what the assertions show. */
import * as ts from "typescript";
import type { FunctionUnit, Project, SourceUnit } from "../model/project";
import { declaredName } from "./naming";
import { testFiles } from "./report";
import { descendants } from "./syntax";
import { assertNames, assertionsIn, isTestBody } from "./tests";

export interface TestBody {
  test: FunctionUnit;
  assertions: ts.CallExpression[];
  /** Assertions in functions of the same file that the test calls. */
  helped: boolean;
}

export function testBodies(project: Project): TestBody[] {
  return testFiles(project).flatMap((unit) =>
    unit.functions.filter((fn) => isTestBody(fn.node)).map((test) => bodyOf(unit, test)));
}

function bodyOf(unit: SourceUnit, test: FunctionUnit): TestBody {
  const asserts = assertNames(unit.source);
  const called = new Set(descendants(test.node).filter(ts.isCallExpression).map((call) => call.expression.getText()));
  const helped = unit.functions.some((fn) =>
    called.has(declaredName(fn.node) ?? "") && assertionsIn(fn.node, asserts).length > 0);
  return { test, assertions: assertionsIn(test.node, asserts), helped };
}
