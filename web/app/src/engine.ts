// The C# simulator, loaded as WebAssembly, and what it answers with. Workbench.cs is the other side of every call here.

export type Pair = [number, number];
export type Box = [x: number, y: number, width: number, height: number];

export interface Changed {
  /** A bit each: 1 the scene, 2 the run, 4 the overlay. */
  changed: number;
  busy: boolean;
  says: string | null;
}

export interface Pin { name: string; x: number; y: number; leadX: number; leadY: number; wired: boolean }
export interface Part { symbol: string; name: string; delay: string | null; matrix: number[]; box: Box; pins: Pin[] }
export interface Port { name: string; output: boolean; wired: boolean; box: Box; pin: Pair; lead: Pair }
export interface Net { name: string; width: number; branches: Pair[][]; junctions: Pair[] }
export interface CatalogEntry { key: string; label: string; kind: string; left?: number }

export interface Scene {
  cell: number;
  /** Where the board's own origin is on the drawing, which moves as the drawing grows. */
  origin: Pair;
  size: Pair;
  canUndo: boolean;
  canRedo: boolean;
  parts: Part[];
  ports: Port[];
  nets: Net[];
  catalog: CatalogEntry[];
}

export interface Overlay {
  hand: string | null;
  selected: boolean;
  drafting: boolean;
  refused: boolean;
  boxes: Box[];
  ghosts: Box[];
  wires: Pair[][];
  ghostWires: Pair[][];
  ends: Pair[];
  handles: Pair[];
  guides: [Pair, Pair][];
  marquee?: Box;
  inHand?: Box;
  draft?: Pair[];
  draftEnd?: Pair;
  pinLit?: Pair;
}

export interface WaveRow { label: string; bits: number; values: [from: number, to: number, text: string][] }
export interface Waves { end: number; unit: string; rows: WaveRow[] }
export interface Marker { at: Pair; text: string; alpha: number; swallowed: boolean }
export interface Moment { time: number; nets: string[]; rows: string[]; markers: Marker[] }

export interface Step { from: number; at: number; in: string[]; out: string[] }
export interface Brief { title: string; chapter: string; goal: string; hint: string; inputs: string[]; outputs: string[]; steps: Step[] }

export interface Failure { port: string; time: number; got: string; wanted: string }
export interface Grade { solved: boolean; checks: number; gates: number; settle?: number; unit: string; problems: string[]; failures: Failure[] }

interface Exports {
  Open(exercise: string, saved: string | null): string | null;
  Save(): string;
  Pointer(kind: number, x: number, y: number, windowX: number, windowY: number, button: number, buttons: number,
    shift: boolean, ctrl: boolean, alt: boolean, zoom: number, seconds: number): string;
  Take(key: string | null): string;
  Do(action: string): string;
  Tick(time: number): string;
  Scene(): string;
  Overlay(): string;
  Waves(): string;
  At(time: number, speed: number): string;
  Brief(): string;
  Check(): string;
}

export type Action = "undo" | "redo" | "delete" | "turn" | "tidy" | "all" | "escape";

export class Engine {
  private constructor(private readonly calls: Exports) {}

  static async load(): Promise<Engine> {
    // Beside the page, not bundled into it: the runtime fetches the rest of itself from where it lies.
    const address = new URL("./_framework/dotnet.js", document.baseURI).href;
    const { dotnet } = await import(address);
    const runtime = await dotnet.create();
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    return new Engine(exports.BitSorter.Web.Workbench);
  }

  /** Null, or why the exercise cannot be opened. */
  open(exercise: string, saved: string | null) { return this.calls.Open(exercise, saved); }
  save() { return this.calls.Save(); }

  pointer(kind: number, board: Pair, event: PointerEvent, zoom: number): Changed {
    return JSON.parse(this.calls.Pointer(kind, board[0], board[1], event.clientX, event.clientY, Math.max(0, POINTER_BUTTON[event.button] ?? 0),
      event.buttons, event.shiftKey, event.ctrlKey || event.metaKey, event.altKey, zoom, event.timeStamp / 1000));
  }

  take(key: string | null): Changed { return JSON.parse(this.calls.Take(key)); }
  do(action: Action): Changed { return JSON.parse(this.calls.Do(action)); }
  tick(time: number): Changed { return JSON.parse(this.calls.Tick(time)); }
  scene(): Scene { return JSON.parse(this.calls.Scene()); }
  overlay(): Overlay { return JSON.parse(this.calls.Overlay()); }
  waves(): Waves { return JSON.parse(this.calls.Waves()); }
  at(time: number, speed: number): Moment { return JSON.parse(this.calls.At(time, speed)); }
  brief(): Brief { return JSON.parse(this.calls.Brief()); }
  check(): Grade { return JSON.parse(this.calls.Check()); }
}

/** A browser counts the middle button 1 and the right 2; the simulator's gestures count them the other way round. */
const POINTER_BUTTON: Record<number, number> = { 0: 0, 1: 2, 2: 1 };
