export function read(path) {
  try {
    return load(path);
  } catch (error) {
    console.error(error);
    logger.warn("load failed");
  }
  return "";
}
