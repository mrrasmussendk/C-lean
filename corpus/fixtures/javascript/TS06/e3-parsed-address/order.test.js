import { expect, it } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  const host = new URL("https://example.org/a").host;
  expect(notify(() => undefined, host)).toBe("EXAMPLE.ORG");
});
