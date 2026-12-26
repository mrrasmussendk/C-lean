import { expect, it, vi } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  const send = vi.fn();
  notify(send, "hi");
  expect(send).toHaveBeenCalledWith("hi");
});
