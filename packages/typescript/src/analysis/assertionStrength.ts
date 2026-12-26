/** How much an assertion shows: nothing about a value, only that a double was called, or something real. */
import * as ts from "typescript";
import { awaited, bare, descendants } from "./syntax";

const EXPECT = "expect";
const NEGATION = "not";
const EQUALITIES: ReadonlySet<string> =
  new Set(["toBe", "toEqual", "toStrictEqual", "equal", "strictEqual", "deepEqual", "deepStrictEqual"]);
const PRESENCE: ReadonlySet<string> = new Set(["toBeDefined"]);
const ABSENCE: ReadonlySet<string> = new Set(["toBeNull", "toBeUndefined", "toBeNil"]);
const TRUTHS: ReadonlySet<string> = new Set(["toBeTruthy", "toBeFalsy"]);
/** A search or a lookup by key: whether something is found is the result itself. */
const LOOKUP = /^(find|search|match|exec|query|get|lookup|select|closest)([A-Z]|$)/;
const EQUAL_OPERATORS: ReadonlySet<ts.SyntaxKind> =
  new Set([ts.SyntaxKind.EqualsEqualsToken, ts.SyntaxKind.EqualsEqualsEqualsToken]);
const INTERACTION = /^(toHaveBeen(Last|Nth)?Called|toBeCalled|toHaveBeenCalled|lastCalled|nthCalled|toHaveReturned)/;
const CONSTANTS: ReadonlySet<ts.SyntaxKind> = new Set([
  ts.SyntaxKind.TrueKeyword, ts.SyntaxKind.FalseKeyword, ts.SyntaxKind.NullKeyword,
  ts.SyntaxKind.NumericLiteral, ts.SyntaxKind.StringLiteral, ts.SyntaxKind.NoSubstitutionTemplateLiteral,
]);

interface Matcher {
  name: string;
  negated: boolean;
  expected: readonly ts.Expression[];
}

/** What follows `expect(value)`: its matcher, or nothing when the value is never checked. */
function matcherOf(assertion: ts.CallExpression): Matcher | undefined {
  const names: string[] = [];
  let node: ts.Node = assertion;
  while (ts.isPropertyAccessExpression(node.parent) && node.parent.expression === node) {
    node = node.parent;
    names.push((node as ts.PropertyAccessExpression).name.text);
  }
  const call = node.parent;
  const name = names.at(-1);
  if (name === undefined || !ts.isCallExpression(call) || call.expression !== node) return undefined;
  return { name, negated: names.includes(NEGATION), expected: call.arguments };
}

function isExpect(assertion: ts.CallExpression): boolean {
  return ts.isIdentifier(assertion.expression) && assertion.expression.text === EXPECT;
}

/** Holds for almost any code: constants, a value against itself, a value that is merely there, or no matcher. */
export function isVacuous(assertion: ts.CallExpression): boolean {
  return isExpect(assertion) ? isVacuousExpect(assertion) : isVacuousAssert(assertion);
}

function isVacuousExpect(assertion: ts.CallExpression): boolean {
  const [actual] = assertion.arguments;
  if (!actual) return false;
  const matcher = matcherOf(assertion);
  if (!matcher) return !usesChain(assertion);
  const { name, negated, expected } = matcher;
  if (negated ? ABSENCE.has(name) : PRESENCE.has(name)) return !isLookup(actual);
  if (TRUTHS.has(name)) return isConstant(actual);
  return !negated && EQUALITIES.has(name) && expected.length > 0 && saysNothing(actual, expected[0]);
}

/** Chai checks by reading a property: `expect(open).to.be.true`. */
function usesChain(assertion: ts.CallExpression): boolean {
  return ts.isPropertyAccessExpression(assertion.parent);
}

function isVacuousAssert(assertion: ts.CallExpression): boolean {
  const [actual, expected] = assertion.arguments;
  if (!actual) return false;
  const callee = assertion.expression;
  const name = ts.isPropertyAccessExpression(callee) ? callee.name.text : callee.getText();
  if (EQUALITIES.has(name)) return expected !== undefined && saysNothing(actual, expected);
  const condition = bare(actual);
  const compares = ts.isBinaryExpression(condition) && EQUAL_OPERATORS.has(condition.operatorToken.kind);
  return isConstant(actual) && !ts.isPropertyAccessExpression(callee)
    || name === "ok" && isConstant(actual)
    || compares && saysNothing(condition.left, condition.right);
}

/** Two constants, or one value twice. Calling a function twice is a check that it is repeatable, so it counts. */
function saysNothing(actual: ts.Expression, expected: ts.Expression): boolean {
  if (isConstant(actual) && isConstant(expected)) return true;
  const calls = [actual, ...descendants(actual)].some((node) => ts.isCallExpression(node) || ts.isNewExpression(node));
  return !calls && bare(actual).getText() === bare(expected).getText();
}

function isLookup(actual: ts.Expression): boolean {
  const call = awaited(actual);
  if (!ts.isCallExpression(call) || call.arguments.length === 0) return false;
  const callee = call.expression;
  return LOOKUP.test(ts.isPropertyAccessExpression(callee) ? callee.name.text : callee.getText());
}

function isConstant(expression: ts.Expression): boolean {
  const value = awaited(expression);
  if (ts.isPrefixUnaryExpression(value)) return isConstant(value.operand);
  return CONSTANTS.has(value.kind);
}

/** A check of the calls a double received: `expect(load).toHaveBeenCalledWith(1)`. */
export function isInteraction(assertion: ts.CallExpression): boolean {
  const [actual] = assertion.arguments;
  if (!isExpect(assertion) || !actual) return false;
  const matcher = matcherOf(assertion);
  return matcher !== undefined && INTERACTION.test(matcher.name) || readsCallRecord(actual);
}

/** `load.mock.calls` and what is read from it. */
function readsCallRecord(actual: ts.Expression): boolean {
  return [actual, ...descendants(actual)].some((node) =>
    ts.isPropertyAccessExpression(node) && node.name.text === "calls"
      && ts.isPropertyAccessExpression(node.expression) && node.expression.name.text === "mock");
}
