import { expect, it } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  expect(String(total(2, 3)).match(/6/)).not.toBeNull();
});
