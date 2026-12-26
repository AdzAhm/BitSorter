// The keyboard round the shell: Tab and Shift+Tab go from one button or field to the next, and Enter or Space presses the one it is
// on. The page's own to do, since where things stand and what covers them is the page's to say; a press is told to the view as a
// mouse's in the middle of the button. The drawings' own buttons (TIDY, GATES, CODE, the padlock) are not elements: not reached.
export class Keys {
  constructor(root, app) {
    this.root = root;
    this.app = app;
    this.trail = [];       // where Tab has been, the last at its end: a menu closed goes back to the button that opened it
    this.swallowed = null; // the key a button took, whose release is its too
  }

  on() {
    const now = document.activeElement?.closest?.('.b, .i');
    return now && this.root.contains(now) ? now : null;
  }

  // Seen, and not under a page or a popup: what stands in its middle is it. One scrolled out of its list counts, and is scrolled to.
  reached(e) {
    if (!e.isConnected || !e.checkVisibility({ visibilityProperty: true }) || getComputedStyle(e).pointerEvents === 'none') return false;
    const list = e.closest('.s'), r = e.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) return false;
    if (list) {
      const w = list.getBoundingClientRect(), x = w.x + w.width / 2, y = w.y + w.height / 2;
      if (r.bottom > w.bottom || r.top < w.top) return list.contains(document.elementFromPoint(x, y));
    }
    const under = document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2);
    return !!under && under.closest('.b, .i') === e;
  }

  // Left to right, top to bottom, as they are read, and not as they were made: the panels by where they stand, a row of controls by
  // its places. In anything else the two are the same.
  before(a, b) {
    let c = a;
    while (!c.contains(b)) c = c.parentNode;
    const branch = (e) => { while (e.parentNode !== c) e = e.parentNode; return e.getBoundingClientRect(); };
    if (c.parentNode.classList.contains('root')) {
      const one = branch(a), two = branch(b);
      return one.top - two.top || one.left - two.left;
    }
    if (['header', 'controls', 'timeline'].includes(c.dataset.name)) return a.getBoundingClientRect().left - b.getBoundingClientRect().left;
    return a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1;
  }

  go(e) {
    if (e.closest('.s')) e.scrollIntoView({ block: 'nearest' });
    this.trail = [...this.trail.filter((t) => t !== e), e].slice(-20);
    if (e._field) this.press(e);
    else e.focus({ preventScroll: true });
  }

  // Moves the focus on, or says there is nowhere further to go: the browser has the key then, and its own controls.
  tab(back, let_go) {
    const from = this.on(), all = [...this.root.querySelectorAll('.b, .i')], here = all.filter((e) => this.reached(e)).sort((a, b) => (a === b ? 0 : this.before(a, b)));
    if (!here.length) return false;
    let to;
    if (here.includes(from)) to = here[here.indexOf(from) + (back ? -1 : 1)];
    else {
      const last = this.trail.findLast((e) => this.reached(e));
      to = last || here[back ? here.length - 1 : 0];
    }
    // Under a popup the header is out of reach: round the popup again, since the browser's own controls are not what is next.
    if (!to && !this.reached(all[0])) to = here[back ? here.length - 1 : 0];
    if (to === from) return true;
    if (from?._field) let_go();
    if (!to) {
      this.leave(); // from its start again, should the browser hand it back
      return false;
    }
    this.go(to);
    return true;
  }

  press(e) {
    if (!e) return;
    const r = e.getBoundingClientRect(), x = (r.x + r.width / 2) * devicePixelRatio, y = (r.y + r.height / 2) * devicePixelRatio;
    this.app.Moved(x, y, 0);
    this.app.Pressed(x, y, 0, 1, 0);
    this.app.Released(x, y, 0, 0);
  }

  // Whether the key was the shell's own, and nothing of the view's.
  down(e, let_go) {
    if (e.code === 'Tab' && !e.ctrlKey && !e.altKey && !e.metaKey) {
      if (this.tab(e.shiftKey, let_go)) e.preventDefault();
      return true;
    }
    if (!['Enter', 'NumpadEnter', 'Space'].includes(e.code) || e.ctrlKey || e.altKey || e.metaKey) return false;
    const now = this.on();
    if (!now || now._field || !this.reached(now)) return false;
    e.preventDefault();
    this.swallowed = e.code;
    if (!e.repeat) this.press(now);
    return true;
  }

  up(e) {
    if (e.code === 'Tab') return true;
    if (e.code !== this.swallowed) return false;
    this.swallowed = null;
    return true;
  }

  // The mouse again: no button has the keyboard, so Space plays and Enter types as they did.
  leave() {
    const now = this.on();
    if (now && !now._field) now.blur();
    this.trail = [];
  }
}
