// The page's copy of the shell: each frame the view says what changed, a line a change, and asks where things came out.
// The logo, which is the page's own drawing (index.html, by App/logo/make.mjs): what the view calls these shows it. Never on a
// sheet of its own, as a line is drawn: Chromium left the strip round the header's undrawn over the start page in a picture of it.
const LOGO = { 'logo mark': ['#bs-b', '0 0 128 128'], 'logo name': ['#bs-wm', '0 0 4078 732'] };
const SVG = 'http://www.w3.org/2000/svg';
const END = '\u001e', BAR = '\u001f';

const called = (name) => (name || 'button').replace(/^Workbench /, '');
/** A field to type in: one line, or many. */
export const isField = (e) => !!e && (e.tagName === 'INPUT' || e.tagName === 'TEXTAREA');

export class Shell {
  constructor(root, heap, typed) {
    this.root = root;
    root.setAttribute('role', 'application'); // its keys are BitSorter's, not a screen reader's
    root.setAttribute('aria-label', 'BitSorter');
    this.heap = heap;
    this.typed = typed;
    this.unnamed = [];
    this.byId = new Map();
    this.focused = 0;
    this.unit = 1;     // a unit of the interface in the page's pixels
    this.quiet = false;
    document.addEventListener('selectionchange', () => this.chosen(document.activeElement));
  }

  scale(unit) {
    this.unit = unit;
    document.documentElement.style.fontSize = unit * 100 + 'px';
    document.documentElement.style.setProperty('--dot', 1 / devicePixelRatio + 'px');
    for (const e of this.byId.values()) if (e._paint) this.repaint(e);
  }

  make(id, sort, name) {
    const e = document.createElement('div');
    e.className = 'v';
    e._id = id;
    e._first = 0;       // the page's own children before the shell's
    if (name) e.dataset.name = name;
    if (name === 'key') e.setAttribute('aria-hidden', 'true'); // a cap beside a button is not part of what it is called
    if (sort === 't' || sort === 'b') {
      e.classList.add('t');
      e._words = document.createElement('div');
      e._words.className = 'w';
      e._line = document.createElement('div');
      e._line.className = 'x';
      e._words.append(e._line);
      e.append(e._words);
      e._first = 1;
      if (sort === 'b') {
        e.classList.add('b');
        e.setAttribute('role', 'button');
        e.tabIndex = -1; // Tab goes round them by keys.js
        this.call(e);
      }
    } else if (sort === 'i' || sort === 'm') {
      e.classList.add('i');
      const f = (e._field = document.createElement(sort === 'm' ? 'textarea' : 'input'));
      if (sort === 'i') f.type = 'text';
      f.spellcheck = false;
      f.autocomplete = 'off';
      f.setAttribute('autocapitalize', 'off');
      f._id = id;
      this.unnamed.push(f);
      f.tabIndex = -1;
      f.addEventListener('input', () => this.tell(f, true));
      f.addEventListener('select', () => this.chosen(f));
      e.append(f);
      e._first = 1;
    } else if (sort === 's') e.classList.add('s');
    if (LOGO[name]) {
      const s = document.createElementNS(SVG, 'svg'), use = document.createElementNS(SVG, 'use');
      use.setAttribute('href', LOGO[name][0]);
      s.setAttribute('viewBox', LOGO[name][1]);
      s.style.cssText = 'display:block;width:100%;height:100%;fill:currentColor';
      s.append(use);
      e.append(s);
      e._first = 1;
    }
    this.byId.set(id, e);
    return e;
  }

  // A button is called by its words; one with none, or a sign alone, by its name: "slower" for -, "fold parts" for an arrow.
  call(e) {
    if (/[\p{L}\p{N}]/u.test(e._line.textContent)) e.removeAttribute('aria-label');
    else e.setAttribute('aria-label', called(e.dataset.name));
  }

  tell(f, changed) {
    const back = f.selectionDirection === 'backward';
    this.typed(f._id, f.value, back ? f.selectionEnd : f.selectionStart, back ? f.selectionStart : f.selectionEnd, changed);
  }

  chosen(f) {
    if (isField(f) && f._id) this.tell(f, false);
  }

  shell(changes) {
    let lost = false;
    for (let from = 0; from < changes.length; ) {
      const end = changes.indexOf(END, from), what = changes[from];
      const bar = changes.indexOf(BAR, from), split = bar >= 0 && bar < end;
      const id = +changes.slice(from + 1, split ? bar : end), rest = split ? changes.slice(bar + 1, end) : '';
      from = end + 1;
      const e = this.byId.get(id);
      switch (what) {
        case 'N': {
          const cut = rest.indexOf(BAR);
          this.make(id, rest.slice(0, cut), rest.slice(cut + 1));
          break;
        }
        case 'R':
          this.pending = id;
          break;
        case 'A': {
          const cut = rest.indexOf(BAR), into = this.byId.get(+rest.slice(0, cut)), index = +rest.slice(cut + 1);
          if (!e || !into) break;
          if (e.parentNode === into && into.children[index + into._first] === e) break;
          if (e.contains(document.activeElement)) lost = true;
          if (e.parentNode) e.remove();
          into.insertBefore(e, into.children[index + into._first] || null);
          if (into._words) into.classList.add('k');
          break;
        }
        case 'D': {
          if (!e) break;
          const was = e.parentNode;
          if (was) e.remove();
          if (was && was._words && was.children.length === was._first) was.classList.remove('k');
          break;
        }
        case 'X': if (e) { e.remove(); this.byId.delete(id); } break;
        case 'S': if (e) e.style.cssText = rest; break;
        case 'T':
          if (!e) break;
          e._line.textContent = rest;
          if (e.classList.contains('b')) this.call(e);
          break;
        case 'V': if (e && e._field.value !== rest) e._field.value = rest; break;
        case 'G': if (e) e._field.style.setProperty('--chosen', rest); break;
        case 'C': {
          if (!e) break;
          const [anchor, focus] = rest.split(BAR).map(Number);
          e._field.setSelectionRange(Math.min(anchor, focus), Math.max(anchor, focus), focus < anchor ? 'backward' : 'forward');
          break;
        }
        case 'F':
          this.focused = id;
          lost = true;
          break;
        case 'P': if (e) { e._paint = rest; this.repaint(e); } break;
      }
      if (this.pending && this.byId.has(this.pending)) {
        const top = this.byId.get(this.pending);
        top.classList.add('root');
        this.root.append(top);
        this.pending = 0;
      }
    }
    // A field is a part of what has its name, known once both are in their places.
    for (const f of this.unnamed) f.setAttribute('aria-label', called(f.closest('[data-name]')?.dataset.name));
    this.unnamed = [];
    if (lost) this.focus();
  }

  focus() {
    const now = document.activeElement, field = this.focused && this.byId.get(this.focused)?._field;
    if (field) {
      if (now !== field) field.focus({ preventScroll: true });
    } else if (isField(now) && now._id) now.blur();
  }

  measure(ids, places, count) {
    const heap = this.heap(), id = new Int32Array(heap.buffer, ids, count), to = new Float64Array(heap.buffer, places, count * 10), u = this.unit;
    for (let i = 0; i < count; i++) {
      const e = this.byId.get(id[i]);
      const at = i * 10;
      if (!e || !e.isConnected) { to.fill(0, at, at + 10); continue; }
      const box = e.getBoundingClientRect(), up = e.parentNode.getBoundingClientRect(), style = getComputedStyle(e);
      to[at] = box.left / u;
      to[at + 1] = box.top / u;
      to[at + 2] = box.width / u;
      to[at + 3] = box.height / u;
      to[at + 4] = (box.left - up.left + e.parentNode.scrollLeft) / u;
      to[at + 5] = (box.top - up.top + e.parentNode.scrollTop) / u;
      to[at + 6] = (parseFloat(style.borderLeftWidth) + parseFloat(style.paddingLeft)) / u;
      to[at + 7] = (parseFloat(style.borderTopWidth) + parseFloat(style.paddingTop)) / u;
      to[at + 8] = (parseFloat(style.borderRightWidth) + parseFloat(style.paddingRight)) / u;
      to[at + 9] = (parseFloat(style.borderBottomWidth) + parseFloat(style.paddingBottom)) / u;
    }
  }

  fieldScroll(id) {
    const f = this.byId.get(id)?._field;
    return f ? f.scrollLeft / this.unit : 0;
  }

  pick(x, y) {
    let e = document.elementFromPoint(x, y);
    while (e && e._id === undefined) e = e.parentNode;
    return e ? e._id || 0 : 0;
  }

  // Lines and shapes an element draws for itself, on a sheet of its own behind its children, a little larger than it is
  // since a stroke along its edge stands half outside.
  repaint(e) {
    const M = 4, ratio = devicePixelRatio;
    let c = e._sheet;
    if (!c) {
      c = e._sheet = document.createElement('canvas');
      c.className = 'p';
      e.insertBefore(c, e.firstChild);
      e._first++;
    }
    const w = e.offsetWidth / this.unit + 2 * M, h = e.offsetHeight / this.unit + 2 * M, k = this.unit * ratio;
    c.width = Math.ceil(w * k);
    c.height = Math.ceil(h * k);
    c.style.cssText = `left:${-M * this.unit}px;top:${-M * this.unit}px;width:${c.width / ratio}px;height:${c.height / ratio}px`;
    const g = c.getContext('2d');
    g.setTransform(k, 0, 0, k, M * k, M * k);
    for (const word of e._paint.split(' ')) {
      if (!word) continue;
      const rest = word.slice(1), n = rest[0] === '#' || !rest ? null : rest.split(',').map(Number);
      switch (word[0]) {
        case 'f': g.fillStyle = rest; break;
        case 's': g.strokeStyle = rest; break;
        case 'w': g.lineWidth = n[0]; break;
        case 'c': g.lineCap = ['butt', 'round'][n[0]]; break;
        case 'j': g.lineJoin = ['miter', 'bevel', 'round'][n[0]]; break;
        case 'B': g.beginPath(); break;
        case 'Z': g.closePath(); break;
        case 'M': g.moveTo(n[0], n[1]); break;
        case 'L': g.lineTo(n[0], n[1]); break;
        case 'C': g.bezierCurveTo(...n); break;
        case 'Q': g.quadraticCurveTo(...n); break;
        case 'T': g.arcTo(...n); break;
        case 'A': g.arc(n[0], n[1], n[2], n[3], n[4], n[5] === 1); break;
        case 'F': g.fill(n[0] ? 'evenodd' : 'nonzero'); break;
        case 'S': g.stroke(); break;
      }
    }
  }
}
