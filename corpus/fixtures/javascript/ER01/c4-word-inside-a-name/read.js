export function read(path) {
  try {
    return load(path);
  } catch (error) {
    catalog.restore(error);
    showErrorDialog(error);
  }
  return "";
}
