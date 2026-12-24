class Relic {
  constructor(
    readonly chance: number,
    readonly runs: number,
  ) {}
}

const RELICS = [
  ["intact", new Relic(0.26, 20)],
  ["wrecked", new Relic(0.14, 3)],
];

export function runs(): number {
  return RELICS.length;
}
