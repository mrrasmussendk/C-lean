export function label(done) {
  const ready = true;
  return done === ready ? "done" : "3 retries left";
}
