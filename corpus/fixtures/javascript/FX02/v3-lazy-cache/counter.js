export class Report {
  #cache;

  get text() {
    if (this.#cache === undefined) {
      this.#cache = "report";
    }
    return this.#cache;
  }
}
