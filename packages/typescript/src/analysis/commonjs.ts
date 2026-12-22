/** CommonJS assignments that expose functions and classes to callers outside the file. */
import * as ts from "typescript";
import { JAVASCRIPT } from "../model/ruleTable";
import { dotted } from "./syntax";

/** The property of exports being assigned, or "default" for module.exports itself. */
function exportName(node: ts.Node): string | undefined {
  if (!JAVASCRIPT || !ts.isBinaryExpression(node) || node.operatorToken.kind !== ts.SyntaxKind.EqualsToken) {
    return undefined;
  }
  const left = node.left;
  if (!ts.isPropertyAccessExpression(left)) return undefined;
  if (dotted(left) === "module.exports") return "default";
  const object = left.expression;
  const exports = ts.isIdentifier(object) && object.text === "exports";
  return exports || dotted(object) === "module.exports" ? left.name.text : undefined;
}

export function assignedName(node: ts.Node): string | undefined {
  const parent = node.parent;
  if (ts.isBinaryExpression(parent) && parent.right === node) return exportName(parent);
  if (!ts.isPropertyAssignment(parent) || !ts.isObjectLiteralExpression(parent.parent)) return undefined;
  return exportName(parent.parent.parent) === "default" ? parent.name.getText() : undefined;
}

/** Follow aliases and shorthand properties in module.exports = { add } back to their definitions. */
export function exportedDeclarations(source: ts.SourceFile, checker: ts.TypeChecker): ReadonlySet<ts.Node> {
  const targets = new Set<ts.Node>();
  if (!JAVASCRIPT) return targets;
  for (const statement of source.statements) {
    if (!ts.isExpressionStatement(statement) || !ts.isBinaryExpression(statement.expression)) continue;
    const name = exportName(statement.expression);
    if (!name) continue;
    const value = statement.expression.right;
    const type = checker.getTypeAtLocation(value);
    const members = name === "default" && ts.isObjectLiteralExpression(value) ? type.getProperties() : [];
    const types = [type, ...members.map((member) => checker.getTypeOfSymbolAtLocation(member, value))];
    for (const declaration of types.flatMap((item) => item.symbol?.declarations ?? [])) targets.add(declaration);
  }
  return targets;
}
