export class Counter {
  #count = 0;

  doubled() {
    return this.#count + this.#count;
  }
}
