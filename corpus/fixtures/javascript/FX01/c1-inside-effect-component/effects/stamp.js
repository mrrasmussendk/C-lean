export function stamp(label) {
  const now = Date.now();
  return `${label}@${now}`;
}
