export class Engine {
  run() {
    return 1;
  }
}

export class Car {
  engine = new Engine();

  getEngine() {
    return this.engine;
  }
}

export class Garage {
  car = new Car();

  getCar() {
    return this.car;
  }
}

export class Street {
  garage = new Garage();

  getGarage() {
    return this.garage;
  }
}

export function start(/** @type {Street} */ street) {
  return street.garage.getCar().engine.run();
}
