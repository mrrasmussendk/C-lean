import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const count = Math.random();
  expect(total(1, count)).toBe(count);
});
