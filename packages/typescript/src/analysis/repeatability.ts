/** What makes a test give another result on another day or machine: time, chance, remote hosts and fixed paths. */
import * as ts from "typescript";
import type { FunctionNode, SourceUnit } from "../model/project";
import { descendants, dotted } from "./syntax";

const FAKE_CLOCK = /\b(useFakeTimers|setSystemTime|install\s*\(\s*\{\s*now)\b|["'](mockdate|timekeeper)["']/;
const FAKE_NETWORK = /["'](nock|msw|msw\/node|fetch-mock|undici)["']|stubGlobal\(\s*["']fetch["']|\bfetch\s*=|spyOn\([^)]*["']fetch["']/;
const FAKE_CHANCE = /spyOn\(\s*Math\s*,\s*["']random["']/;
const REMOTE = /^https?:\/\/(?!localhost|127\.|\[::1\]|0\.0\.0\.0)/;
const REQUESTS = /^(fetch|(axios|got)(\.(get|post|put|patch|delete|head|request))?|https?\.(get|request))$/;
const FILE_WRITES: ReadonlySet<string> =
  new Set(["writeFile", "writeFileSync", "appendFile", "appendFileSync", "createWriteStream"]);
const CLOCK = "clock";
const CHANCE = "Math.random";
const SLEEP = "setTimeout";

/** The APIs, in source order and without repeats, that keep the test from being repeatable. */
export function causes(unit: SourceUnit, test: FunctionNode): string[] {
  const text = unit.source.text;
  const inside = (node: ts.Node): boolean => node.pos >= test.pos && node.end <= test.end;
  const nodes = descendants(test);
  const calls = nodes.filter(ts.isCallExpression);
  const clock = unit.effects.filter((use) => use.group === CLOCK && inside(use.node)).map((use) => use.api);
  const sleeps = calls.filter((call) => call.expression.getText() === SLEEP).map(() => SLEEP);
  const chance = calls.filter((call) => dotted(call.expression) === CHANCE).map(() => CHANCE);
  return [...new Set([
    ...FAKE_CLOCK.test(text) ? [] : [...clock, ...sleeps],
    ...FAKE_CHANCE.test(text) ? [] : chance,
    ...FAKE_NETWORK.test(text) ? [] : calls.flatMap(remote),
    ...calls.flatMap(fixedWrite),
  ])];
}

function firstText(call: ts.CallExpression): string | undefined {
  const [first] = call.arguments;
  return first && ts.isStringLiteralLike(first) ? first.text : undefined;
}

function remote(call: ts.CallExpression): string[] {
  const address = firstText(call);
  const requests = REQUESTS.test(call.expression.getText());
  return address !== undefined && requests && REMOTE.test(address) ? [`${call.expression.getText()}("${address}")`] : [];
}

function fixedWrite(call: ts.CallExpression): string[] {
  const path = firstText(call);
  const callee = call.expression;
  const name = ts.isPropertyAccessExpression(callee) ? callee.name.text : callee.getText();
  return path !== undefined && FILE_WRITES.has(name) ? [`${name}("${path}")`] : [];
}
