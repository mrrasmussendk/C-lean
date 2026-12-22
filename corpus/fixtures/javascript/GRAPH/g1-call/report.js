import { now } from "./effects/clock";

export function stamp(/** @type {string} */ label) {
  return `${label}@${now()}`;
}
