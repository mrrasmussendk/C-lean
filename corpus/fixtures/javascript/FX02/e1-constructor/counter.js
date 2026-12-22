export class Counter {
  #count;

  constructor(start) {
    this.#count = start;
  }

  current() {
    return this.#count;
  }
}
