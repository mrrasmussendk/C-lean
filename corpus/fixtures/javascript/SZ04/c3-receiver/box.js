export class Box {
  size = 1;

  volume(           width, height, depth, scale) {
    return this.size * width * height * depth * scale;
  }
}
