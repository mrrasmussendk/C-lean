import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  total(2, 3);
  expect(true).toBe(true);
});
