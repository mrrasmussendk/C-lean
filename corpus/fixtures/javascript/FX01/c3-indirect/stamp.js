import { now } from "./effects/clock";

export function stamp(label) {
  return `${label}@${now()}`;
}
