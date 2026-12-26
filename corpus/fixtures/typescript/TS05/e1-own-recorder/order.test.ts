import { expect, it } from "vitest";
import { notify } from "./order";

it("handles an order", () => {
  const sent: string[] = [];
  notify((text) => sent.push(text), "hi");
  expect(sent).toEqual(["hi"]);
});
