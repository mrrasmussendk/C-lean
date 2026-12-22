export function stamp(label, count) {
  return `${label.trim().toUpperCase()}@${count + 1}`;
}
