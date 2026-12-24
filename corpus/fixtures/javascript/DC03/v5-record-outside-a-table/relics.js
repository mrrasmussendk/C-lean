class Relic {
  constructor(chance, runs) {
    this.chance = chance;
    this.runs = runs;
  }
}

const INTACT = new Relic(
  0.26,
  20,
);

export function runs() {
  return INTACT.runs;
}
