export function read(path) {
  try {
    return load(path);
  } catch (error) {
    throw error;
  }

}
