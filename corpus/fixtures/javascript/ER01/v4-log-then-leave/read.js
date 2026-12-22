export function warmOne(path) {
  try {
    load(path);
  } catch (failure) {
    console.error(failure);
    return;
  }
}
