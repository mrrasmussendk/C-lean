class Relic {
  constructor(chance, runs) {
    this.chance = chance;
    this.runs = runs;
  }
}

const RELICS = [
  ["intact", new Relic(0.26, 20)],
  ["wrecked", new Relic(0.14, 3)],
];

export function runs() {
  return RELICS.length;
}
