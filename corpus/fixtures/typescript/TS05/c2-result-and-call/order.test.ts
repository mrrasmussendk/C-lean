import { expect, it, vi } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  const send = vi.fn();
  expect(notify(send, "hi")).toBe("HI");
  expect(send).toHaveBeenCalledWith("hi");
});
