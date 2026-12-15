#!/usr/bin/env node
// Check local dependencies that have no corresponding call, construct or type use.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const tool = fileURLToPath(new URL("../bin/gate-typescript", import.meta.url));
const root = mkdtempSync(join(tmpdir(), "gate-modules-"));
const out = join(root, ".gate/out");

function write(file, text) {
  const path = join(root, file);
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, text);
  return path;
}

try {
  const config = write("gate.yaml", 'paths: {tests: ["**/*.test.ts"], excluded: [legacy]}\n');
  const architecture = write("architecture.yaml",
    'components: [{name: store, paths: ["db/**"]}, {name: app, paths: ["**"]}]\n');
  write("tsconfig.json", JSON.stringify({ compilerOptions: {
    strict: true, module: "ESNext", moduleResolution: "bundler", paths: { "@db/*": ["./db/*"] },
  } }));
  write("package.json", '{"name":"shop"}');
  write("db/package.json", '{"name":"storage"}');
  write("db/index.ts", 'export * from "./rows";');
  write("db/rows.ts", 'export const table = "rows"; export const require = (name: string) => name;');
  write("db/types.ts", "export interface Row {}");
  write("db/setup.ts", "const installed = true;");
  write("db/ignored.ts", "// @generated\nexport const data = true;");
  write("legacy/old.ts", "export const data = true;");
  write("node_modules/external/index.ts", "export const data = true;");
  write("app.ts", `
    import { table, require } from "./db";
    require("./app.test");
    import type { Row } from "@db/types";
    import "./db/setup.js";
    import "./db/setup";
    import "./app";
    import "external";
    import "node:path";
    import "./db/ignored";
    import "./legacy/old";
    import "./missing";
  `);
  write("app.test.ts", `
    declare const require: (name: string) => unknown;
    import row = require("./db/rows");
    type Entry = import("./db/types").Row;
    const loading = import("./db/setup");
    const tables = require("./db");
    function nested(require: (name: string) => unknown) { return require("./app"); }
  `);

  execFileSync(tool, ["analyze", "--root", root, "--out", out, "--config", config,
    "--architecture", architecture, "--today", "2026-01-01"], { stdio: "inherit" });
  const graph = JSON.parse(readFileSync(join(out, "graph.json"), "utf8"));
  const modules = graph.nodes.filter((node) => node.kind === "module");
  assert.deepEqual(modules.map(({ id, component, test }) => [id, component, test]), [
    ["typescript:shop:app", "app", false],
    ["typescript:shop:app.test", "app", true],
    ...["index", "rows", "setup", "types"].map((name) => [`typescript:storage:db/${name}`, "store", false]),
  ]);
  const edges = graph.edges.filter((edge) => edge.kind === "import");
  const targets = (from, names) => names.map((name) => ({ from, to: `typescript:storage:db/${name}`, kind: "import" }));
  assert.deepEqual(edges, [
    ...targets("typescript:shop:app", ["index", "setup", "types"]),
    ...targets("typescript:shop:app.test", ["index", "rows", "setup", "types"]),
    ...targets("typescript:storage:db/index", ["rows"]),
  ]);
  console.log(`modules check: ${modules.length} local modules, ${edges.length} import edges`);
} finally {
  rmSync(root, { force: true, recursive: true });
}
