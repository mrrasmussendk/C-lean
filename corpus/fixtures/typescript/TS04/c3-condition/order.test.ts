import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  expect(total(2, 3)).toBeGreaterThan(5);
});
