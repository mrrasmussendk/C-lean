export function read(path) {
  try {
    return load(path);
  } catch (error) {
    // nothing to do here
  }
  return "";
}
