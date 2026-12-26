import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const now = Date.now();
  expect(total(now, 1)).toBe(now);
});
