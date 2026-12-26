import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const calls = total(1, 2);
  expect(calls).toBe(2);
});
