import { MemoryStore } from "./boundary/store";

export class Service {
  open() {
    return new MemoryStore();
  }
}
