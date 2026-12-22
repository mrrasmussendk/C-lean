export class Shape {
  constructor(width, height) { this.width = width; this.height = height; }
}

export class Square extends Shape {
  constructor(width, height) {
    super(width, height);
  }
}
