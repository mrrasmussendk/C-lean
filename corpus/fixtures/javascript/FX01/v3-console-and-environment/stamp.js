export function home() {
  console.log("reading the environment");
  const home = process.env.HOME;
  return home ?? "";
}
