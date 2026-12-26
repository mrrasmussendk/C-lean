import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  setTimeout(() => total(2, 3), 5);
  expect(total(2, 3)).toBe(6);
});
