import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const now = new Date(5);
  expect(total(now.getTime(), 1)).toBe(5);
});
