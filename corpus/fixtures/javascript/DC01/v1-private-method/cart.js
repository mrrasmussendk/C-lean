export class Cart {
  #items = [];

  total() {
    return this.#items.length;
  }

  #discount() {
    return 0;
  }
}
