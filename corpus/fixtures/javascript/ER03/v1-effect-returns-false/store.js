import { writeFileSync } from "node:fs";

export function save(path, text) {
  if (text.length === 0) {
    return false;
  }
  writeFileSync(path, text);
  return true;
}
