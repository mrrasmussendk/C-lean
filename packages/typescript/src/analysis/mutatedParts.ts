/** The conditions, calls and return values that a mutant replaces as a whole, where no operator need be involved. */
import * as ts from "typescript";
import { isLogCall } from "./logging";
import { awaited } from "./syntax";

/** What takes the place of the whole expression, by mutator. */
export const PART_REPLACEMENTS: ReadonlyMap<string, string> = new Map([
  ["ConditionalExpression", "false"],
  ["CallStatement", "undefined"],
  ["ReturnValue", "undefined"],
]);

/** Values that are empty already, or a truth value, which has a mutant of its own. */
const EMPTY = /^(undefined|null|true|false|void 0)$/;

/** One machine sees only one answer to a question about the platform. */
const PLATFORM = /\bprocess\.(platform|versions?|arch)\b/;

/** The mutator that replaces this expression because of where it stands; empty when none does. */
export function partMutator(node: ts.Node): string {
  if (isCondition(node)) return EMPTY.test(node.getText()) || PLATFORM.test(node.getText()) ? "" : "ConditionalExpression";
  if (ts.isExpressionStatement(node.parent)) return isRemovableCall(node.parent) ? "CallStatement" : "";
  return isReturned(node) && !EMPTY.test(node.getText()) ? "ReturnValue" : "";
}

/** Whether the expression is a log call that stands as a statement. */
export function logs(node: ts.Node): boolean {
  if (!ts.isExpressionStatement(node.parent)) return false;
  const call = awaited(node.parent.expression);
  return ts.isCallExpression(call) && isLogCall(call);
}

function isCondition(node: ts.Node): boolean {
  const holder = node.parent;
  if (ts.isIfStatement(holder) || ts.isWhileStatement(holder)) return holder.expression === node;
  return ts.isConditionalExpression(holder) && holder.condition === node;
}

/** `super(...)` has to run before the object can be used at all. */
function isRemovableCall(statement: ts.ExpressionStatement): boolean {
  const call = awaited(statement.expression);
  return ts.isCallExpression(call) && call.expression.kind !== ts.SyntaxKind.SuperKeyword;
}

/** After `return`, or the body of an arrow function that has a name. A callback's body is left alone. */
function isReturned(node: ts.Node): boolean {
  const holder = node.parent;
  if (ts.isReturnStatement(holder)) return true;
  return ts.isArrowFunction(holder) && holder.body === node && !ts.isBlock(node)
    && (ts.isVariableDeclaration(holder.parent) || ts.isPropertyDeclaration(holder.parent));
}
