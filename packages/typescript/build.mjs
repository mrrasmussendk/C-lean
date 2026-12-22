import { build } from "esbuild";

for (const language of ["typescript", "javascript"]) {
  await build({
    entryPoints: ["src/effects/cli.ts"],
    outfile: `dist/gate-${language}.js`,
    bundle: true,
    platform: "node",
    target: "node22",
    external: ["typescript", "yaml"],
    define: { GATE_JAVASCRIPT: String(language === "javascript") },
  });
}
