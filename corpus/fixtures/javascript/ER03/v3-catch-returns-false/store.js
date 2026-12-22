import { writeFileSync } from "node:fs";

export function save(path, text) {
  try {
    writeFileSync(path, text);
  } catch (error) {
    return false;
  }
  return true;
}
