/** Extracts dependencies between modules, functions and types in the analyzed project. */
import * as ts from "typescript";
import type { Project, SourceUnit } from "../model/project";
import { exportedDeclarations } from "./commonjs";
import { JAVASCRIPT } from "../model/ruleTable";
import { ancestors, descendants, isFunctionNode } from "./syntax";
import { isPropertyTest } from "./tests";
import { declarationsAt } from "./types";
import { isPublic } from "./visibility";

export interface GraphNode {
  id: string;
  kind: string;
  component: string;
  file: string;
  line: number;
  test: boolean;
  public: boolean;
  effect: boolean;
  /** Present, and true, on a property-based test function. */
  property?: boolean;
}

export interface GraphEdge {
  from: string;
  to: string;
  kind: string;
}

export interface Graph {
  nodes: GraphNode[];
  edges: GraphEdge[];
}

interface Index {
  checker: ts.TypeChecker;
  functions: ReadonlyMap<ts.Node, string>;
  types: ReadonlyMap<ts.Node, string>;
}

interface Reference {
  kind: string;
  targets: readonly ts.Node[];
}

export function graphOf(project: Project): Graph {
  const index: Index = {
    checker: project.checker,
    functions: new Map(project.files.flatMap((unit) => unit.functions.map((fn) => [fn.node, fn.id] as const))),
    types: new Map(project.files.flatMap((unit) => unit.types.map((type) => [type.node, type.id] as const))),
  };
  const declarations = project.files.flatMap((unit) => nodesOf(unit, project.checker));
  const modules = moduleNodes(project.files, declarations);
  const edges = [
    ...importEdges(project, modules),
    ...project.files.flatMap((unit) => referencesIn(unit.source).flatMap((node) => edgesAt(node, index))),
  ];
  const distinct = new Map(edges.filter((edge) => edge.from !== edge.to).map(
    (edge) => [JSON.stringify([edge.from, edge.to, edge.kind]), edge]));
  return {
    nodes: [...declarations, ...modules.values()].sort((left, right) => compare(left.id, right.id)),
    edges: [...distinct.values()].sort((left, right) =>
      compare(left.from, right.from) || compare(left.to, right.to) || compare(left.kind, right.kind)),
  };
}

/** JSDoc annotations live outside the normal syntax traversal. Include their type references. */
function referencesIn(source: ts.SourceFile): ts.Node[] {
  const nodes = descendants(source);
  if (!JAVASCRIPT) return nodes;
  const types = nodes.flatMap((node) => {
    const typed = ts.isParameter(node) || ts.isVariableDeclaration(node) || ts.isPropertyDeclaration(node);
    const type = isFunctionNode(node) ? ts.getJSDocReturnType(node) : typed && ts.getJSDocType(node);
    return type ? [type, ...descendants(type)] : [];
  });
  return [...nodes, ...types];
}

/** A dotted file name can share an ID with a declaration. Preserve declaration IDs in that case. */
function moduleNodes(files: readonly SourceUnit[], declarations: GraphNode[]): Map<ts.SourceFile, GraphNode> {
  const taken = new Set(declarations.map((node) => node.id));
  const modules = new Map<ts.SourceFile, GraphNode>();
  for (const file of files) {
    let id = file.moduleId;
    for (let count = 1; taken.has(id);) id = `${file.moduleId}#${++count}`;
    taken.add(id);
    modules.set(file.source, {
      id, kind: "module", component: file.component, file: file.path, line: 1, test: file.test,
      public: true, effect: false,
    });
  }
  return modules;
}

/** Both endpoints must be analyzed sources. This also excludes generated files, dependencies and declarations. */
function importEdges(project: Project, modules: ReadonlyMap<ts.SourceFile, GraphNode>): GraphEdge[] {
  return [...modules].flatMap(([source, node]) =>
    (project.compiler.imports.get(source) ?? []).flatMap((target) => {
      const imported = modules.get(target);
      return imported ? [{ from: node.id, to: imported.id, kind: "import" }] : [];
    }));
}

function compare(left: string, right: string): number {
  if (left === right) return 0;
  return left < right ? -1 : 1;
}

function nodesOf(unit: SourceUnit, checker: ts.TypeChecker): GraphNode[] {
  const exposed = exportedDeclarations(unit.source, checker);
  const visible = (node: ts.Node) => isPublic(node) || exposed.has(node);
  const shared = { component: unit.component, file: unit.path, test: unit.test };
  return [
    ...unit.types.map(
      (type) =>
        ({ ...shared, id: type.id, kind: type.kind, line: type.line, public: visible(type.node), effect: false })),
    ...unit.functions.map((fn) => ({
      ...shared,
      id: fn.id,
      kind: "function",
      line: fn.line,
      public: visible(fn.node),
      effect: fn.effects.length > 0,
      effectsComplete: false,
      ...(unit.test && isPropertyTest(fn.node) ? { property: true } : {}),
    })),
  ];
}

/** The edges a node gives rise to, from the nearest enclosing function or type. */
function edgesAt(node: ts.Node, index: Index): GraphEdge[] {
  const reference = callAt(node, index) ?? referenceAt(node, index);
  if (!reference) return [];
  const from = ancestors(node).flatMap((ancestor) => idOf(ancestor, index))[0];
  const to = reference.targets.flatMap((target) => idOf(target, index))[0];
  return from && to ? [{ from, to, kind: reference.kind }] : [];
}

function idOf(node: ts.Node, index: Index): string[] {
  const id = index.functions.get(node) ?? index.types.get(node);
  return id ? [id] : [];
}

/** A call targets the called function, or the abstraction that declares the called member without a body. */
function callAt(node: ts.Node, index: Index): Reference | undefined {
  if (!ts.isCallExpression(node)) return undefined;
  const declaration = index.checker.getResolvedSignature(node)?.declaration;
  return declaration ? { kind: "call", targets: [declaration, declaration.parent] } : undefined;
}

/** construct, inherit and type_reference edges target the types a name resolves to. */
function referenceAt(node: ts.Node, index: Index): Reference | undefined {
  const named = nameAt(node);
  if (!named) return undefined;
  const targets = declarationsAt(index.checker, named.name).filter((declaration) => index.types.has(declaration));
  return { kind: named.kind, targets };
}

interface Named {
  kind: string;
  name: ts.Node;
}

function nameAt(node: ts.Node): Named | undefined {
  if (ts.isNewExpression(node)) return { kind: "construct", name: node.expression };
  if (ts.isExpressionWithTypeArguments(node)) return { kind: "inherit", name: node.expression };
  if (ts.isTypeReferenceNode(node)) return { kind: "type_reference", name: node.typeName };
  if (ts.isTypeQueryNode(node)) return { kind: "type_reference", name: node.exprName };
  return ts.isIdentifier(node) && isValueUse(node) ? { kind: "type_reference", name: node } : undefined;
}

/** A name used as a value, such as an enum in `Colour.Red`, and not already covered by another edge kind. */
function isValueUse(node: ts.Identifier): boolean {
  const user = node.parent;
  if (ts.isNewExpression(user) || ts.isExpressionWithTypeArguments(user)) return false;
  if (ts.isTypeReferenceNode(user) || ts.isTypeQueryNode(user) || ts.isQualifiedName(user)) return false;
  return !(ts.isPropertyAccessExpression(user) && user.name === node);
}
