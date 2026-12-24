import type { Moment, Overlay, Pair, Scene } from "./engine";
import { line, look, svg } from "./svg";
import { bodyOf } from "./symbols";

const CORNER = 8;   // StageRoute.CornerRadius: how far before a corner its curve begins

/** Where the branches of a net part. The simulator gives a dot only where a wire was started on another wire. */
function forks(branches: Pair[][]): Pair[] {
  const found: Pair[] = [];
  branches.forEach((one, i) => branches.slice(i + 1).forEach((other) => {
    if (Math.hypot(one[0][0] - other[0][0], one[0][1] - other[0][1]) > 0.5) return;
    let at = one[0], along: Pair | null = null, a = 1, b = 1;
    const to = (p: Pair): [Pair, number] => {
      const length = Math.hypot(p[0] - at[0], p[1] - at[1]);
      return [[(p[0] - at[0]) / length, (p[1] - at[1]) / length], length];
    };
    while (a < one.length && b < other.length) {
      const [d, m] = to(one[a]), [e, n] = to(other[b]);
      if (m < 0.01) { a++; continue; }
      if (n < 0.01) { b++; continue; }
      if (d[0] * e[0] + d[1] * e[1] < 0.9999) {
        if (along) found.push([at[0] + along[0] * CORNER, at[1] + along[1] * CORNER]);
        return;
      }
      along = d;
      at = m <= n ? one[a++] : other[b++];
    }
  }));
  return found;
}

/** The circuit drawn, and the view of it: where it is on the page and how large. */
export class Circuit {
  zoom = 1;
  private pan: Pair = [0, 0];
  private scene!: Scene;
  private readonly world = svg("g");
  private readonly under = svg("g", { class: "overlay" });
  private readonly drawing = svg("g");
  private readonly changes = svg("g", { class: "changes" });
  private readonly over = svg("g", { class: "overlay" });
  private readonly dots = svg("circle", { class: "dot", r: 1.1 });
  private readonly grid = svg("pattern", { id: "grid", patternUnits: "userSpaceOnUse" }, this.dots);
  private netElements: SVGElement[][] = [];
  private readonly portValues = new Map<string, SVGTextElement>();

  constructor(readonly element: SVGSVGElement) {
    this.world.append(this.under, this.drawing, this.changes, this.over);
    element.append(svg("defs", {}, this.grid), svg("rect", { width: "100%", height: "100%", fill: "url(#grid)" }), this.world);
  }

  /** Where a point of the window is on the board, in cells. */
  toBoard(event: { clientX: number; clientY: number }): Pair {
    const box = this.element.getBoundingClientRect();
    const scale = this.zoom * this.scene.cell;
    return [(event.clientX - box.left - this.pan[0]) / scale, -(event.clientY - box.top - this.pan[1]) / scale];
  }

  moveBy(x: number, y: number) {
    this.pan = [this.pan[0] + x, this.pan[1] + y];
    this.place();
  }

  zoomAt(event: { clientX: number; clientY: number }, by: number) {
    const box = this.element.getBoundingClientRect();
    const zoom = Math.min(3, Math.max(0.3, this.zoom * by));
    const x = event.clientX - box.left, y = event.clientY - box.top, ratio = zoom / this.zoom;
    this.pan = [x - (x - this.pan[0]) * ratio, y - (y - this.pan[1]) * ratio];
    this.zoom = zoom;
    this.place();
  }

  fit() {
    const { width, height } = this.element.getBoundingClientRect();
    const [w, h] = this.scene.size;
    // Room at both sides for the ports' values, which stand outside the drawing.
    this.zoom = Math.min(1.5, Math.max(0.3, Math.min((width - 120) / w, (height - 32) / h)));
    this.pan = [(width - w * this.zoom) / 2 + this.scene.origin[0] * this.zoom, (height - h * this.zoom) / 2 + this.scene.origin[1] * this.zoom];
    this.place();
  }

  private place() {
    const [x, y] = this.scene.origin;
    this.world.setAttribute("transform", `translate(${this.pan[0]} ${this.pan[1]}) scale(${this.zoom}) translate(${-x} ${-y})`);
    const step = this.scene.cell * this.zoom / 2;
    for (const [name, value] of Object.entries({ x: this.pan[0] - step / 2, y: this.pan[1] - step / 2, width: step, height: step })) this.grid.setAttribute(name, String(value));
    this.dots.setAttribute("cx", String(step / 2));
    this.dots.setAttribute("cy", String(step / 2));
  }

  draw(scene: Scene) {
    this.scene = scene;
    this.portValues.clear();
    this.netElements = scene.nets.map((net) => [
      ...net.branches.map((branch) => svg("path", { d: line(branch), class: "wire" })),
      ...[...net.junctions, ...forks(net.branches)].filter(([x, y], i, all) => all.findIndex((p) => Math.hypot(p[0] - x, p[1] - y) < CORNER) === i).map(([cx, cy]) => svg("circle", { cx, cy, r: 4, class: "junction" })),
    ]);

    const leads: SVGElement[] = [];   // under the wires, which run over them to the part
    const parts = scene.parts.map((part) => {
      const [a, b, c, d, e, f] = part.matrix;
      const at = (x: number, y: number): Pair => [a * x + c * y + e, b * x + d * y + f];
      leads.push(...part.pins.map((pin) => svg("path", { d: line([at(pin.x, pin.y), at(pin.leadX, pin.leadY)]), class: "lead", "data-of": part.symbol.toUpperCase() })));
      const pins = part.pins.filter((pin) => !pin.wired).map((pin) => {
        const [cx, cy] = at(pin.x, pin.y);
        return svg("circle", { cx, cy, r: 4.5, class: "pin" });
      });
      const small = part.symbol === "Not" || part.symbol === "Buffer";
      const [x, y] = at(0, 0);
      return svg("g", { class: "part" },
        svg("g", { transform: `matrix(${part.matrix.join(" ")})` }, ...bodyOf(part)),
        svg("text", { x: small ? x : x - 1, y: small ? y - 24 : y + 5, class: "gate" }, part.symbol.toUpperCase()),
        svg("text", { x, y: y + (part.box[3] - part.box[1]) * scene.cell / 2 + 16, class: "delay" }, part.delay ?? ""),
        ...pins);
    });

    const ports = scene.ports.map((port) => {
      const [x, y, width, height] = port.box;
      const middle = y + height / 2;
      const value = svg("text", { x: port.output ? x + width + 12 : x - 12, y: middle + 8, class: "value " + (port.output ? "out" : "in") });
      this.portValues.set(port.name, value);
      leads.push(svg("path", { d: line([port.pin, port.lead]), class: "lead", "data-of": port.name }));
      return svg("g", { class: "port" },
        svg("rect", { x, y, width, height, rx: 4, class: "body" }),
        svg("text", { x: x + width / 2, y: middle + 5, class: "gate" }, port.name),
        ...(port.wired ? [] : [svg("circle", { cx: port.pin[0], cy: port.pin[1], r: 4.5, class: "pin" })]),
        value);
    });

    this.drawing.replaceChildren(...leads, ...this.netElements.flat(), ...parts, ...ports);
    this.changes.replaceChildren();
    this.place();
  }

  /** The values at a moment, and the changes on their way along the wires. */
  show(moment: Moment, rows: Map<string, string>) {
    this.netElements.forEach((elements, i) => {
      const kind = look(moment.nets[i], this.scene.nets[i].width);
      for (const element of elements) element.dataset.value = kind;
    });
    for (const [name, element] of this.portValues) {
      const text = rows.get(name) ?? "";
      element.textContent = text;
      element.dataset.value = look(text);
    }
    this.changes.replaceChildren(...moment.markers.map(({ at: [x, y], text, alpha, swallowed }) =>
      svg("g", { opacity: alpha, transform: `translate(${x} ${y})`, "data-value": look(text), class: swallowed ? "swallowed" : "" },
        svg("circle", { r: 11 }), svg("text", { y: 5 }, text))));
  }

  overlay(o: Overlay) {
    const box = ([x, y, width, height]: number[], name: string) => svg("rect", { x, y, width, height, rx: 5, class: name });
    const wire = (points: Pair[], name: string) => svg("path", { d: line(points), class: name });
    this.under.replaceChildren(...o.boxes.map((b) => box(b, "selected")), ...o.wires.map((w) => wire(w, "selected-wire")));
    this.over.replaceChildren(
      ...o.guides.map((g) => wire(g, "guide")),
      ...o.ghosts.map((g) => box(g, "ghost")),
      ...o.ghostWires.map((w) => wire(w, "ghost-wire")),
      ...o.handles.map(([x, y]) => svg("rect", { x: x - 4, y: y - 4, width: 8, height: 8, class: "handle" })),
      ...o.ends.map(([cx, cy]) => svg("circle", { cx, cy, r: 8, class: "end" })),
      ...(o.marquee ? [box(o.marquee, "marquee")] : []),
      ...(o.inHand ? [box(o.inHand, "ghost")] : []),
      ...(o.draft ? [wire(o.draft, o.refused ? "draft refused" : "draft")] : []),
      ...[o.pinLit, o.draftEnd].filter((p) => p !== undefined).map(([cx, cy]) => svg("circle", { cx, cy, r: 7, class: o.refused ? "lit refused" : "lit" })),
    );
  }
}
