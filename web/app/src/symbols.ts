import type { Part } from "./engine";
import { svg } from "./svg";

// Each symbol is drawn in the part's own cells, y up, as the textbook draws it; the part's matrix turns and places it.

const AND = (h: number) => `M-.5 ${h}H0A.5 ${h} 0 0 0 0 ${-h}H-.5Z`;
const shield = (h: number) => `M-.5 ${h}Q0 ${h} .5 0Q0 ${-h} -.5 ${-h}Q-.2 0 -.5 ${h}Z`;
const TRIANGLE = "M-.5 .32L.25 0L-.5 -.32Z";

export function body(symbol: string, inputs: number, box: number[]): SVGElement[] {
  const h = Math.max(0.5, (inputs - 1) / 4 + 0.25);
  const outline = (d: string) => svg("path", { d, class: "body" });
  const bubble = (x: number) => svg("circle", { cx: x + 0.09, cy: 0, r: 0.09, class: "body" });
  switch (symbol) {
    case "And": return [outline(AND(h))];
    case "Nand": return [outline(AND(h)), bubble(0.5)];
    case "Or": return [outline(shield(h))];
    case "Nor": return [outline(shield(h)), bubble(0.5)];
    case "Xor": return [outline(shield(h)), svg("path", { d: `M-.66 ${h}Q-.36 0 -.66 ${-h}`, class: "body open" })];
    case "Xnor": return [outline(shield(h)), svg("path", { d: `M-.66 ${h}Q-.36 0 -.66 ${-h}`, class: "body open" }), bubble(0.5)];
    case "Not": return [outline(TRIANGLE), bubble(0.25)];
    case "Buffer": return [outline(TRIANGLE)];
    case "Lamp": return [svg("circle", { cx: 0, cy: 0, r: 0.3, class: "body" })];
    default: return [svg("rect", { x: box[0] + 0.5, y: box[1], width: box[2] - box[0] - 1, height: box[3] - box[1], rx: 0.1, class: "body" })];
  }
}

export const bodyOf = (part: Part) => body(part.symbol, part.pins.length - 1, part.box);

/** A gate small enough for a button. */
export function icon(kind: string): SVGElement {
  const inputs = kind === "Not" || kind === "Buffer" ? 1 : 2;
  const leads = inputs === 1 ? "M-.9 0H-.5" : "M-.9 .25H-.4M-.9 -.25H-.4";
  return svg("svg", { viewBox: "-1 -.62 2 1.24", class: "icon", "aria-hidden": "true" },
    svg("g", { transform: "scale(1 -1)" }, svg("path", { d: leads + "M.5 0H.9", class: "body open" }), ...body(kind, inputs, [-1, -0.5, 1, 0.5])));
}
