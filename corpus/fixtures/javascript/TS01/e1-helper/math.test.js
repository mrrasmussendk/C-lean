import { expect, it } from "vitest";
import { add, parse } from "./math";

function expectSum(a, b, sum) {
  expect(add(a, b)).toBe(sum);
}

it("adds", () => {
  expectSum(1, 2, parse("3"));
});
