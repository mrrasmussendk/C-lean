/** Static and literal module references, including those that produce no call or type edge. */
import * as ts from "typescript";
import { bare, descendants } from "./syntax";

export function specifiers(source: ts.SourceFile, checker: ts.TypeChecker): ts.StringLiteralLike[] {
  return descendants(source).flatMap((node) => {
    const reference = moduleReference(node, checker);
    return reference && ts.isStringLiteralLike(reference) ? [reference] : [];
  });
}

function moduleReference(node: ts.Node, checker: ts.TypeChecker): ts.Node | undefined {
  if (ts.isImportDeclaration(node) || ts.isExportDeclaration(node)) return node.moduleSpecifier;
  if (ts.isExternalModuleReference(node)) return node.expression;
  if (ts.isImportTypeNode(node) && ts.isLiteralTypeNode(node.argument)) return node.argument.literal;
  if (!ts.isCallExpression(node) || node.arguments.length === 0) return undefined;
  const callee = bare(node.expression);
  const loads = callee.kind === ts.SyntaxKind.ImportKeyword || isRequire(callee, checker);
  return loads ? bare(node.arguments[0]) : undefined;
}

/** Local bindings shadow the CommonJS loader. Its type may be declared by ambient Node definitions. */
function isRequire(callee: ts.Expression, checker: ts.TypeChecker): boolean {
  if (!ts.isIdentifier(callee) || callee.text !== "require") return false;
  const declarations = checker.getSymbolAtLocation(callee)?.declarations ?? [];
  return declarations.every((declaration) => declaration.getSourceFile().isDeclarationFile
    || (ts.getCombinedModifierFlags(declaration) & ts.ModifierFlags.Ambient) !== 0);
}
