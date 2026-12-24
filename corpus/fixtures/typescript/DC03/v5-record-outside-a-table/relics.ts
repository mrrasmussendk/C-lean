class Relic {
  constructor(
    readonly chance: number,
    readonly runs: number,
  ) {}
}

const INTACT = new Relic(
  0.26,
  20,
);

export function runs(): number {
  return INTACT.runs;
}
