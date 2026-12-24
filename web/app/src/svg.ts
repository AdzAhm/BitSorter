import type { Pair } from "./engine";

type Attributes = Record<string, string | number | undefined>;

export function svg<K extends keyof SVGElementTagNameMap>(name: K, attributes: Attributes = {}, ...children: (Node | string)[]): SVGElementTagNameMap[K] {
  const element = document.createElementNS("http://www.w3.org/2000/svg", name);
  for (const [key, value] of Object.entries(attributes)) if (value !== undefined) element.setAttribute(key, String(value));
  element.append(...children);
  return element;
}

export const line = (points: Pair[]) => points.map(([x, y], i) => `${i ? "L" : "M"}${x} ${y}`).join("");

/** How a value is drawn: thick, thin, dashed or a bus, so that no two are told apart by colour alone. */
export function look(text: string, bits = 1): string {
  if (/^x+$/i.test(text)) return "x";
  if (/^z+$/i.test(text)) return "z";
  return bits > 1 ? "bus" : text === "1" ? "one" : "zero";
}
