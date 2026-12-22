export class Index {
  find(table, key, limit) {
    return `${table}/${key}/${limit}`;
  }
}

export class Catalog {
  #index = new Index();

  lookup(table, key, limit) {
    return this.#index.find(table, key, limit);
  }
}
