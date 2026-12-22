export class Query {
  #parts = [];

  withTable(/** @type {string} */ name) {
    this.#parts = [...this.#parts, name];
    return this;
  }

  withFilter(/** @type {string} */ filter) {
    this.#parts = [...this.#parts, filter];
    return this;
  }

  withOrder(/** @type {string} */ order) {
    this.#parts = [...this.#parts, order];
    return this;
  }

  build() {
    return this.#parts.join(" ");
  }
}

export function query(/** @type {Query} */ builder) {
  return builder.withTable("orders").withFilter("open").withOrder("date").build();
}
