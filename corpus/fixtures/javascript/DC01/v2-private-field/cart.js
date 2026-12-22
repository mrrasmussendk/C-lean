export class Cart {
  #items = [];
  #coupon = "";

  total() {
    return this.#items.length;
  }
}
