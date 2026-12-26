import { expect, it, vi } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  const send = vi.fn();
  notify(send, "hi");
  expect(send).toHaveBeenCalledTimes(1);
  expect(send).toHaveBeenCalledWith("hi");
});
