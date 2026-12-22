export class Cart {
  #items = [];

  total() {
    return this.#items.length - this.#discount();
  }

  #discount() {
    return 0;
  }
}
