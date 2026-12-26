import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const pick = Math.random;
  expect([typeof pick, total(2, 3)]).toEqual(["function", 6]);
});
