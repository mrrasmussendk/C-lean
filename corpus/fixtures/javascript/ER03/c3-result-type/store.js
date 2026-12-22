import { writeFileSync } from "node:fs";

/** @typedef {{saved: boolean, reason: string}} SaveResult */

export function save(path, text) {
  if (text.length === 0) {
    return { saved: false, reason: "nothing to save" };
  }
  writeFileSync(path, text);
  return { saved: true, reason: "" };
}
