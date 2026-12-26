import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const path = join(mkdtempSync(join(tmpdir(), "t-")), "out.txt");
  writeFileSync(path, "x");
  expect(total(2, 3)).toBe(6);
});
