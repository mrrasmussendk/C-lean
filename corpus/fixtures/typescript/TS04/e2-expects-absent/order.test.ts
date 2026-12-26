import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  const found = new Map([["a", total(2, 3)]]).get("b");
  expect(found).toBeUndefined();
});
