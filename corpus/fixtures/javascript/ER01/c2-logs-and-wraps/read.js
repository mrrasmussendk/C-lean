export function read(path) {
  try {
    return load(path);
  } catch (error) {
    logger.warn("load failed");
    throw new Error(`cannot read ${path}`, { cause: error });
  }

}
