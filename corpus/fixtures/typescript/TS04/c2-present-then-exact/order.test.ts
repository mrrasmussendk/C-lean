import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const result = total(2, 3);
  expect(result).toBeDefined();
  expect(result).toBe(6);
});
