export class Counter {
  #step = 1;

  withStep(step) {
    this.#step = step;
    return this;
  }

  current() {
    return this.#step;
  }
}
