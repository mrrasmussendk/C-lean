import { readFileSync } from "node:fs";

export function print(text) {
  console.log(text);
}

export function readBytes(path) {
  return readFileSync(path);
}
