export class Counter {
  #count = 0;

  advance() {
    this.#count += 1;
  }

  current() {
    return this.#count;
  }
}
