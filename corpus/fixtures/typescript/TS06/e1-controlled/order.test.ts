import { expect, it, vi } from "vitest";
import { total } from "./order";

it("handles an order", () => {
  vi.useFakeTimers();
  const now = Date.now();
  expect(total(now, 1)).toBe(now);
});
