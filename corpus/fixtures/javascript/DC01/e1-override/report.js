export class Report {
  render() {
    return `<p>${this.body()}</p>`;
  }

  body() { throw new Error("Override body"); }
}

class Summary extends Report {
  body() {
    return "summary";
  }
}

export function summary() {
  return new Summary();
}
