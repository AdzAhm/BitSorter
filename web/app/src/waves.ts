import type { Step, Waves } from "./engine";
import { look, svg } from "./svg";

const LABELS = 104, RIGHT = 20, ROW = 30, AXIS = 22;

/** The run drawn as waves, with the moment shown marked across them. */
export class WaveChart {
  private data: Waves = { end: 1, unit: "ns", rows: [] };
  private steps: Step[] = [];
  private failed = new Set<string>();
  private readonly plot = svg("g");
  private readonly cursor = svg("line", { class: "cursor", y1: 0 });
  private readonly grip = svg("path", { class: "grip", d: "M-6 0H6V6L0 12L-6 6Z" });
  private readonly values: SVGTextElement[] = [];
  private time = 0;
  private now: string[] = [];

  constructor(readonly element: SVGSVGElement, seek: (time: number) => void) {
    element.append(this.plot, this.cursor, this.grip);
    new ResizeObserver(() => this.draw()).observe(element);
    const drag = (event: PointerEvent) => {
      const { left } = element.getBoundingClientRect();
      seek((event.clientX - left - LABELS) / this.width * this.data.end);
    };
    element.addEventListener("pointerdown", (event) => {
      element.setPointerCapture(event.pointerId);
      drag(event);
    });
    element.addEventListener("pointermove", (event) => { if (element.hasPointerCapture(event.pointerId)) drag(event); });
    element.addEventListener("keydown", (event) => {
      const by = { ArrowRight: 1, ArrowLeft: -1, PageDown: 5, PageUp: -5 }[event.key];
      if (by !== undefined) seek(this.time + by);
      else if (event.key === "Home") seek(0);
      else if (event.key === "End") seek(this.data.end);
      else return;
      event.preventDefault();
    });
  }

  private get width() { return Math.max(100, this.element.clientWidth - LABELS - RIGHT); }
  private x(time: number) { return LABELS + time / this.data.end * this.width; }

  set(data: Waves, steps: Step[]) {
    this.data = data;
    this.steps = steps;
    this.element.setAttribute("aria-valuemin", "0");
    this.element.setAttribute("aria-valuemax", String(data.end));
    this.draw();
  }

  /** Which checks failed, each the output's name and the moment it was looked at. */
  mark(failed: Set<string>) {
    this.failed = failed;
    this.draw();
  }

  private draw() {
    const { rows, end } = this.data;
    const bottom = rows.length * ROW;
    this.element.style.height = `${bottom + AXIS}px`;
    this.values.length = 0;

    const ticks: SVGElement[] = [];
    const step = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000].find((s) => s / end * this.width >= 56) ?? end;
    for (let t = 0; t <= end; t += step) ticks.push(svg("text", { x: this.x(t), y: bottom + 16, class: "tick" }, String(t)));
    const bands = this.steps.map((s) => svg("line", { x1: this.x(s.from), x2: this.x(s.from), y1: 0, y2: bottom, class: "step" }));

    const lines = rows.flatMap((row, i) => {
      const top = i * ROW + 6, low = (i + 1) * ROW - 6, middle = (top + low) / 2;
      const level = (text: string) => ({ one: top, zero: low, bus: middle, x: middle, z: middle })[look(text, row.bits)]!;
      const value = svg("text", { x: LABELS - 14, y: middle + 5, class: "now" });
      this.values.push(value);
      const drawn: SVGElement[] = [svg("text", { x: 14, y: middle + 5, class: "label" }, row.label), value];
      for (const s of this.steps)
        if (this.failed.has(`${row.label}@${s.at}`)) {
          const next = this.steps.find((n) => n.from > s.from)?.from ?? end;
          drawn.push(svg("rect", { x: this.x(s.from), y: i * ROW + 2, width: this.x(next) - this.x(s.from), height: ROW - 4, class: "failed" }));
        }
      row.values.forEach(([from, to, text], n) => {
        const kind = look(text, row.bits), y = level(text);
        const before = n > 0 ? level(row.values[n - 1][2]) : y;
        if (before !== y) drawn.push(svg("line", { x1: this.x(from), x2: this.x(from), y1: before, y2: y, class: "wave", "data-value": kind }));
        drawn.push(svg("line", { x1: this.x(from), x2: this.x(to), y1: y, y2: y, class: "wave", "data-value": kind }));
        if (kind !== "one" && kind !== "zero" && this.x(to) - this.x(from) > 24) drawn.push(svg("text", { x: this.x(from) + 8, y: middle - 4, class: "wave-text", "data-value": kind }, text));
      });
      return drawn;
    });
    this.plot.replaceChildren(...bands, ...ticks, ...lines);
    this.cursor.setAttribute("y2", String(bottom));
    this.show(this.time, this.now);
  }

  show(time: number, rows: string[]) {
    this.time = time;
    this.now = rows;
    const x = this.x(time);
    this.cursor.setAttribute("x1", String(x));
    this.cursor.setAttribute("x2", String(x));
    this.grip.setAttribute("transform", `translate(${x} 0)`);
    this.element.setAttribute("aria-valuenow", String(Math.round(time * 10) / 10));
    this.element.setAttribute("aria-valuetext", `${Math.round(time * 10) / 10} ${this.data.unit}`);
    rows.forEach((text, i) => {
      const value = this.values[i];
      if (!value) return;
      value.textContent = text;
      value.dataset.value = look(text, this.data.rows[i].bits);
    });
  }
}
