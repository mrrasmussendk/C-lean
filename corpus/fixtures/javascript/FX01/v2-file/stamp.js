import { readFileSync } from "node:fs";

export function load(path) {
  const text = readFileSync(path, "utf8");
  return text.trim();
}
