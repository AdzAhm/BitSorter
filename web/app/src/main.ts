import { Circuit } from "./circuit";
import { type Action, type Brief, type Changed, Engine, type Grade, type Scene, type Waves } from "./engine";
import { look } from "./svg";
import { icon } from "./symbols";
import { WaveChart } from "./waves";

const EXERCISE = "half-adder";
const SAVED = `bitsorter.web.${EXERCISE}`;
const find = <T extends Element = HTMLElement>(selector: string) => document.querySelector(selector) as T;

const gate: Record<string, string> = { and: "And", or: "Or", xor: "Xor", nand: "Nand", nor: "Nor", xnor: "Xnor", not: "Not", buf: "Buffer", buffer: "Buffer" };

/** The browser may keep nothing -- a private window, storage turned off -- and the page works without it. */
const storage = {
  read() { try { return localStorage.getItem(SAVED); } catch { return null; } },
  write(text: string) { try { localStorage.setItem(SAVED, text); } catch { /* The circuit lasts until the page closes. */ } },
};

async function start() {
  const [engine, exercise] = await Promise.all([Engine.load(), fetch(`exercises/${EXERCISE}.json`).then((r) => {
    if (!r.ok) throw new Error(`The exercise could not be read (${r.status}).`);
    return r.text();
  })]);
  const refused = engine.open(exercise, storage.read());
  if (refused) throw new Error(refused);
  find("#loading").remove();
  find("#app").hidden = false;
  new Page(engine);
}

class Page {
  private readonly brief: Brief;
  private readonly circuit = new Circuit(find<SVGSVGElement>("#circuit"));
  private readonly chart = new WaveChart(find<SVGSVGElement>("#waves"), (time) => { this.stop(); this.seek(time); });
  private scene!: Scene;
  private waves!: Waves;
  private order: number[] = [];
  private hand: string | null = null;
  private time = 0;
  private playing = false;
  private busy = false;
  private last = 0;
  private panning: PointerEvent | null = null;
  private taking = false;
  private saysUntil = 0;
  private readonly rows: { row: HTMLTableRowElement; outputs: HTMLElement[] }[] = [];

  constructor(private readonly engine: Engine) {
    this.brief = engine.brief();
    find("#title").textContent = this.brief.title;
    find("#goal").textContent = this.brief.goal;
    find("#hint p").textContent = this.brief.hint[0].toUpperCase() + this.brief.hint.slice(1);
    this.buildSteps();
    this.listen();
    this.follow({ changed: 7, busy: false, says: null });
    this.circuit.fit();
    requestAnimationFrame((now) => this.frame(now));
  }

  // The truth table: the test's steps, each a button to its moment in the run.
  private buildSteps() {
    const { inputs, outputs, steps } = this.brief;
    const table = find<HTMLTableElement>("#steps");
    const head = table.createTHead().insertRow();
    const heading = (text: string, name = "") => {
      const cell = document.createElement("th");
      cell.scope = "col";
      cell.textContent = text;
      cell.className = name;
      head.append(cell);
    };
    inputs.forEach((name) => heading(name));
    outputs.forEach((name, i) => heading(name, i ? "" : "first"));
    const body = table.createTBody();
    for (const step of steps) {
      const row = body.insertRow();
      row.tabIndex = 0;
      row.setAttribute("aria-label", `${inputs.map((n, i) => `${n} ${step.in[i]}`).join(", ")}: ${outputs.map((n, i) => `${n} should be ${step.out[i]}`).join(", ")}`);
      const go = () => { this.stop(); this.seek(step.at); };
      row.addEventListener("click", go);
      row.addEventListener("keydown", (event) => {
        if (event.key !== "Enter" && event.key !== " ") return;
        event.preventDefault();
        event.stopPropagation();
        go();
      });
      step.in.forEach((text) => { row.insertCell().textContent = text; });
      const cells = step.out.map((text, i) => {
        const cell = row.insertCell();
        cell.textContent = text;
        if (!i) cell.className = "first";
        return cell;
      });
      this.rows.push({ row, outputs: cells });
    }
  }

  private listen() {
    const stage = this.circuit.element;
    const send = (kind: number, event: PointerEvent) => this.follow(this.engine.pointer(kind, this.circuit.toBoard(event), event, this.circuit.zoom));

    stage.addEventListener("pointerdown", (event) => {
      stage.setPointerCapture(event.pointerId);
      if (event.button === 1) {
        this.panning = event;
        event.preventDefault();
        return;
      }
      send(0, event);
    });
    stage.addEventListener("pointermove", (event) => {
      if (this.panning) {
        this.circuit.moveBy(event.clientX - this.panning.clientX, event.clientY - this.panning.clientY);
        this.panning = event;
        return;
      }
      send(1, event);
    });
    const up = (event: PointerEvent) => {
      if (this.panning) this.panning = null;
      else send(2, event);
    };
    stage.addEventListener("pointerup", up);
    stage.addEventListener("pointercancel", () => { this.panning = null; this.act("escape"); });
    stage.addEventListener("pointerleave", (event) => { if (!event.buttons) send(3, event); });
    stage.addEventListener("contextmenu", (event) => event.preventDefault());
    stage.addEventListener("wheel", (event) => {
      event.preventDefault();
      this.circuit.zoomAt(event, Math.exp(-event.deltaY * (event.deltaMode ? 0.05 : 0.0015)));
    }, { passive: false });

    // A part can be dragged out of the strip as well as clicked and then placed.
    addEventListener("pointermove", (event) => {
      if (this.taking && event.target !== stage && document.elementFromPoint(event.clientX, event.clientY) === stage) send(1, event);
    });
    addEventListener("pointerup", (event) => {
      if (!this.taking) return;
      this.taking = false;
      const over = document.elementFromPoint(event.clientX, event.clientY);
      if (over && stage.contains(over)) send(0, event);
    });

    for (const action of ["undo", "redo", "turn", "delete"] as const) find(`#${action}`).addEventListener("click", () => this.act(action));
    find("#fit").addEventListener("click", () => this.circuit.fit());
    find("#check").addEventListener("click", () => this.check());
    find("#play").addEventListener("click", () => this.toggle());

    addEventListener("keydown", (event) => {
      if (event.target instanceof Element && event.target.closest("select, input, textarea")) return;
      const key = event.key.toLowerCase();
      if (event.ctrlKey || event.metaKey) {
        const action = key === "z" ? (event.shiftKey ? "redo" : "undo") : key === "y" ? "redo" : key === "a" ? "all" : null;
        if (!action) return;
        this.act(action);
      } else if (key === "delete" || key === "backspace") this.act("delete");
      else if (key === "escape") this.act("escape");
      else if (key === "r") this.act("turn");
      else if (key === "f") this.circuit.fit();
      else if (key === " " && !(event.target instanceof Element && event.target.closest("button, summary"))) this.toggle();
      else return;
      event.preventDefault();
    });
  }

  private act(action: Action) { this.follow(this.engine.do(action)); }

  /** Draws again what an answer of the simulator's says has changed. */
  private follow(answer: Changed) {
    this.busy = answer.busy;
    if (answer.changed & 1) {
      this.scene = this.engine.scene();
      this.circuit.draw(this.scene);
      this.drawParts();
      find<HTMLButtonElement>("#undo").disabled = !this.scene.canUndo;
      find<HTMLButtonElement>("#redo").disabled = !this.scene.canRedo;
      this.clearVerdict();
      storage.write(this.engine.save());
    }
    if (answer.changed & 2) {
      this.waves = this.engine.waves();
      // The rows as the truth table has its columns; `order` finds each in the simulator's own order.
      const names = [...this.brief.inputs, ...this.brief.outputs];
      const place = (label: string) => names.includes(label) ? names.indexOf(label) : names.length;
      this.order = this.waves.rows.map((_, i) => i).sort((a, b) => place(this.waves.rows[a].label) - place(this.waves.rows[b].label));
      this.waves.rows = this.order.map((i) => this.waves.rows[i]);
      this.chart.set(this.waves, this.brief.steps);
      this.seek(this.time);
    }
    if (answer.changed & 4) {
      const overlay = this.engine.overlay();
      this.circuit.overlay(overlay);
      this.circuit.element.classList.toggle("placing", overlay.hand !== null);
      find<HTMLButtonElement>("#turn").disabled = find<HTMLButtonElement>("#delete").disabled = !overlay.selected;
      if (overlay.hand !== this.hand) {
        this.hand = overlay.hand;
        this.drawParts();
      }
      this.guide(overlay.drafting);
    }
    if (answer.says) {
      this.saysUntil = performance.now() + 6000;
      find("#says").textContent = answer.says;
      find("#says").className = "warning";
    }
  }

  /** The one line over the circuit: what to do next, until there is a circuit to speak for itself. */
  private guide(drafting: boolean) {
    if (performance.now() < this.saysUntil) return;
    const says = find("#says");
    says.className = "";
    const unwired = this.scene.parts.some((p) => p.pins.some((pin) => !pin.wired)) || this.scene.ports.some((p) => !p.wired);
    says.textContent = this.hand ? "Click on the circuit to place it. Press Esc to put it back."
      : drafting ? "Click a pin or a wire to finish. Click empty space to bend the wire."
      : !this.scene.parts.length ? "Pick a gate above, then click here to place it."
      : unwired ? "Drag from one pin to another to wire them." : "";
  }

  private drawParts() {
    const wide = this.scene.nets.some((net) => net.width > 1);
    const entries = this.scene.catalog.filter((e) => e.left !== undefined || (wide && (e.kind === "Splitter" || e.kind === "Joiner")));
    const buttons = entries.map((entry) => {
      const button = document.createElement("button");
      button.dataset.part = entry.key;
      button.disabled = entry.left === 0;
      button.setAttribute("aria-pressed", String(this.hand === entry.key));
      const symbol = gate[entry.label.toLowerCase()];
      if (symbol) button.append(icon(symbol));
      const left = document.createElement("span");
      left.className = "left";
      left.textContent = entry.left === undefined ? "" : entry.left === 0 ? "used" : `${entry.left} left`;
      button.append(entry.label, left);
      button.addEventListener("pointerdown", (event) => {
        if (event.button !== 0) return;
        button.releasePointerCapture(event.pointerId);
        this.taking = true;
      });
      const take = () => this.follow(this.engine.take(this.hand === entry.key ? null : entry.key));
      button.addEventListener("pointerdown", (event) => { if (event.button === 0) take(); });
      button.addEventListener("click", (event) => { if (event.detail === 0) take(); });   // from the keyboard
      return button;
    });
    find("#parts").replaceChildren(...buttons);
  }

  // The run

  private seek(time: number) {
    this.time = Math.min(this.waves.end, Math.max(0, time));
    const moment = this.engine.at(this.time, this.speed);
    const values = this.order.map((i) => moment.rows[i]);
    this.circuit.show(moment, new Map(this.waves.rows.map((row, i) => [row.label, values[i]])));
    this.chart.show(this.time, values);
    find("#time").textContent = `${this.time.toFixed(1)} of ${this.waves.end} ${this.waves.unit}`;
    const { steps } = this.brief;
    const now = steps.findLastIndex((step) => step.from <= this.time);
    this.rows.forEach(({ row }, i) => {
      if (i === now) row.setAttribute("aria-current", "step");
      else row.removeAttribute("aria-current");
    });
  }

  private get speed() { return Number(find<HTMLSelectElement>("#speed").value); }

  private toggle() {
    if (this.playing) return this.stop();
    if (this.time >= this.waves.end) this.seek(0);
    this.playing = true;
    this.last = performance.now();
    find("#play").textContent = "Pause";
  }

  private stop() {
    this.playing = false;
    find("#play").textContent = "Run";
  }

  private frame(now: number) {
    if (this.busy) this.follow(this.engine.tick(this.time));
    if (this.saysUntil && now > this.saysUntil) {
      this.saysUntil = 0;
      this.guide(false);
    }
    if (this.playing) {
      this.seek(this.time + (now - this.last) / 1000 * this.speed);
      this.last = now;
      if (this.time >= this.waves.end) this.stop();
    }
    requestAnimationFrame((next) => this.frame(next));
  }

  // Check

  private check() {
    this.stop();
    const grade = this.engine.check();
    const failed = new Map(grade.failures.map((f) => [`${f.port}@${f.time}`, f]));
    this.chart.mark(new Set(failed.keys()));
    this.brief.steps.forEach((step, i) => {
      this.rows[i].outputs.forEach((cell, o) => {
        const failure = failed.get(`${this.brief.outputs[o]}@${step.at}`);
        cell.classList.toggle("wrong", !!failure);
        cell.classList.toggle("right", !failure && grade.checks > 0);
        cell.textContent = step.out[o];
        if (failure) {
          const got = document.createElement("span");
          got.textContent = ` got ${failure.got}`;
          cell.append(got);
        }
      });
    });
    find("#verdict").className = grade.solved ? "solved" : "unsolved";
    find("#verdict").replaceChildren(...this.verdict(grade));
    if (grade.failures.length) this.seek(grade.failures[0].time);
  }

  private verdict(grade: Grade): Node[] {
    const paragraph = (text: string, strong = false) => {
      const p = document.createElement("p");
      if (strong) p.className = "strong";
      p.textContent = text;
      return p;
    };
    if (grade.solved)
      return [paragraph("Solved", true), paragraph(`${grade.gates} ${grade.gates === 1 ? "gate" : "gates"}.` + (grade.settle !== undefined ? ` The outputs settle ${grade.settle} ${grade.unit} after an input changes.` : ""))];
    if (!grade.failures.length)
      return [paragraph("Not solved yet", true), ...(grade.problems.length ? grade.problems : ["The test could not reach any of its checks."]).map((p) => paragraph(p))];

    const first = grade.failures[0];
    const step = this.brief.steps.find((s) => s.at === first.time);
    const when = step ? "When " + this.brief.inputs.map((name, i) => `${name} is ${step.in[i]}`).join(" and ") + ", " : "";
    const wired = this.scene.ports.find((p) => p.name === first.port)?.wired;
    const why = !wired ? "nothing is wired to it yet" : look(first.got) === "z" ? "nothing drives it" : look(first.got) === "x" ? "its value is unknown" : `it is ${first.got}`;
    return [
      paragraph(`${grade.failures.length} of ${grade.checks} checks failed`, true),
      paragraph(`${when}${first.port} should be ${first.wanted}, but ${why}.`),
    ];
  }

  private clearVerdict() {
    find("#verdict").className = "";
    find("#verdict").replaceChildren();
    this.chart.mark(new Set());
    this.brief.steps.forEach((step, i) => this.rows[i].outputs.forEach((cell, o) => {
      cell.classList.remove("wrong", "right");
      cell.textContent = step.out[o];
    }));
  }
}

start().catch((error: unknown) => {
  const loading = document.querySelector("#loading");
  if (loading) loading.textContent = `BitSorter could not start. Reload the page to try again. ${error instanceof Error ? error.message : ""}`;
  console.error(error);
});
