export class Box {
           volume;

  constructor(width, height, depth, scale, margin, padding) {
    this.volume = width * height * depth * scale + margin + padding;
  }
}
