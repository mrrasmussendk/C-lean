export function read(path) {
  try {
    return load(path);
  } finally {
    release(path);
  }
}
