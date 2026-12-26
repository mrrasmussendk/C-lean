import { writeFileSync } from "node:fs";
import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  writeFileSync("out.txt", "x");
  expect(total(2, 3)).toBe(6);
});
