import { expect, it } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  expect(notify(() => undefined, "https://example.org/a")).toBe("HTTPS://EXAMPLE.ORG/A");
});
