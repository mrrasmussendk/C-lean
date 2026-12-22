export class Reader {
  failures = 0;

  read(path) {
    try {
      return load(path);
    } catch (error) {
      this.failures += 1;
      return "";
    }
  }
}
