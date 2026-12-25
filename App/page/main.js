import { connect } from './core.js'; // wasm.js, or in the download native.js
import { Drawings } from './draw.js';
import { Shell, isField } from './shell.js';
import { Keys } from './keys.js';
import * as files from './files.js';

const canvas = document.getElementById('drawings'), over = document.getElementById('over'), root = document.getElementById('shell');
const loading = window.bitSorterLoading || { progress() {}, done() {}, failed() {} };

function fail(e) {
  console.error(e);
  loading.failed(String(e && e.message || e));
}

async function bytes(url) {
  const r = await fetch(url);
  if (!r.ok) throw new Error(`${url}: ${r.status}`);
  return new Uint8Array(await r.arrayBuffer());
}

const modifiers = (e) => (e.shiftKey ? 1 : 0) | (e.ctrlKey ? 2 : 0) | (e.altKey ? 4 : 0) | (e.metaKey ? 8 : 0);
const inCode = (e) => e instanceof Element && !!e.closest('#bitsorter-code');

function code(what, text, a, b, c, d, e) {
  const box = window.BitSorterCode;
  if (!box) return;
  switch (what) {
    case 'place': box.place(canvas, a, b, c, d, e); break;
    case 'show': box.show(!!a); break;
    case 'goTo': box.goTo(a, b); break;
    case 'blur': box.blur(); break;
    case 'setReadOnly': box.setReadOnly(!!a); break;
    default: box[what](text);
  }
}

async function start() {
  const faces = Promise.all(['IBMPlexSans-Regular', 'IBMPlexSans-Bold', 'IBMPlexMono-Regular'].map((face) => bytes(`fonts/${face}.ttf`)));
  const [[regular, bold, mono], core] = await Promise.all([faces, connect((p) => loading.progress(p), faces)]);
  const heap = core.heap;
  let app = null;
  const drawings = new Drawings(canvas, over, heap);
  const shell = new Shell(root, heap, (...a) => app && app.Typed(...a));

  app = await core.join({
    log: (level, text) => console[level > 1 ? 'error' : level ? 'warn' : 'log'](text),
    open: (url) => window.open(url, '_blank', 'noopener'),
    scale: (unit) => shell.scale(unit / devicePixelRatio),
    stopped: fail,
    copy: (text) => navigator.clipboard?.writeText(text).catch(() => {}),
    shell: (changes) => shell.shell(changes),
    measure: (ids, places, count) => shell.measure(ids, places, count),
    fieldScroll: (id) => shell.fieldScroll(id),
    pick: (x, y) => shell.pick(x / devicePixelRatio, y / devicePixelRatio),
    mesh: (...a) => drawings.mesh(...a),
    text: (...a) => drawings.text(...a),
    texture: (...a) => drawings.texture(...a),
    drop: (id) => drawings.drop(id),
    draw: (items, count) => drawings.draw(items, count),
    picture: (...a) => drawings.picture(...a),
    code,
    codeText: () => window.BitSorterCode?.getText() ?? '',
    codeTake: (what) => (window.BitSorterCode?.[what]() ? 1 : 0),
    hearSaves: files.hearSaves, savedElsewhere: files.savedElsewhere, keep: files.keep, tellSave: files.tellSave, saveTrouble: files.saveTrouble,
    reload: () => location.reload(),
    download: files.download, pickFiles: files.pickFiles, takeFiles: files.takeFiles, filesWait: files.filesWait,
  });

  // The faces under the numbers the view gives them, which it does in this order.
  await Promise.all([regular, bold, mono].map(async (face, i) => document.fonts.add(await new FontFace('bs' + (i + 1), face).load())));

  let sized = '';
  const size = () => {
    const w = Math.max(1, Math.round(innerWidth * devicePixelRatio)), h = Math.max(1, Math.round(innerHeight * devicePixelRatio));
    if (sized === w + 'x' + h + '@' + devicePixelRatio) return null;
    sized = w + 'x' + h + '@' + devicePixelRatio;
    canvas.width = w;
    canvas.height = h;
    return [w, h, devicePixelRatio];
  };
  const start = size();
  app.Resize(...start); // before the view is made, which measures its words as it goes
  const numbers = await app.Start(...start, regular, bold, mono);
  if (numbers !== '1,2,3') throw new Error('The faces are numbered ' + numbers);

  listen(app, new Keys(root, app));
  window.bitSorter = { app, shell, drawings, frames: 0, worst: 0, spent: 0 };
  let first = true, busy = false;
  const frame = async (now) => {
    requestAnimationFrame(frame);
    if (busy) return; // a program still at the last one
    const to = size();
    if (to) app.Resize(...to);
    const began = performance.now(), drawn = app.Frame(now / 1000);
    if (drawn) { busy = true; await drawn; busy = false; }
    const took = performance.now() - began, s = window.bitSorter;
    s.frames++;
    s.spent += took;
    s.worst = Math.max(s.worst, took);
    if (first) { first = false; loading.done(); }
  };
  requestAnimationFrame(frame);
}

function listen(app, keys) {
  const at = (e) => [e.clientX * devicePixelRatio, e.clientY * devicePixelRatio];
  let held = 0;
  addEventListener('pointermove', (e) => { if (held || !inCode(e.target)) app.Moved(...at(e), modifiers(e)); }, true);
  addEventListener('pointerdown', (e) => {
    if (inCode(e.target)) return;
    if (inCode(document.activeElement)) document.activeElement.blur();
    const field = isField(e.target);
    if (!field) { try { document.documentElement.setPointerCapture(e.pointerId); } catch { /* gone already */ } }
  }, true);
  addEventListener('mousedown', (e) => {
    if (inCode(e.target)) return;
    // The keyboard is the view's to give, so a press moves it nowhere by itself; in a field it also puts the caret.
    if (!isField(e.target)) e.preventDefault();
    keys.leave();
    held |= 1 << e.button;
    app.Pressed(...at(e), e.button === 1 ? 2 : e.button === 2 ? 1 : e.button, e.detail || 1, modifiers(e));
  }, true);
  addEventListener('mouseup', (e) => {
    if (!(held & (1 << e.button))) return;
    held &= ~(1 << e.button);
    app.Released(...at(e), e.button === 1 ? 2 : e.button === 2 ? 1 : e.button, modifiers(e));
  }, true);
  addEventListener('pointercancel', () => { held = 0; app.Cancelled(); });
  addEventListener('contextmenu', (e) => { if (!inCode(e.target) && !isField(e.target)) e.preventDefault(); });

  // A wheel's click is one notch whatever the browser calls it; a trackpad's small moves are added up to one.
  let across = 0, down = 0, lastWheel = 0;
  addEventListener('wheel', (e) => {
    if (inCode(e.target) || e.target.tagName === 'TEXTAREA') return;
    for (let s = e.target; s && s !== document; s = s.parentNode)
      if (s.classList?.contains('s') && s.scrollHeight > s.clientHeight + 1) return;
    e.preventDefault();
    const unit = e.deltaMode === 1 ? 33 : e.deltaMode === 2 ? 400 : 1;
    if (e.timeStamp - lastWheel > 300) across = down = 0;
    lastWheel = e.timeStamp;
    let dx = e.deltaX * unit, dy = e.deltaY * unit;
    if (Math.sign(dy) !== Math.sign(down)) down = 0;
    if (Math.sign(dx) !== Math.sign(across)) across = 0;
    across += dx;
    down += dy;
    const NOTCH = 50, nx = Math.abs(across) >= NOTCH ? Math.sign(across) : 0, ny = Math.abs(down) >= NOTCH ? Math.sign(down) : 0;
    if (!nx && !ny) return;
    if (nx) across = 0;
    if (ny) down = 0;
    app.Wheeled(...at(e), nx, -ny, modifiers(e));
  }, { passive: false, capture: true });

  const NAMES = {
    ArrowLeft: 'LeftArrow', ArrowRight: 'RightArrow', ArrowUp: 'UpArrow', ArrowDown: 'DownArrow', BracketLeft: 'LeftBracket', BracketRight: 'RightBracket',
    Equal: 'Equals', Equals: 'Equals', ShiftLeft: 'LeftShift', ShiftRight: 'RightShift', ControlLeft: 'LeftCtrl', ControlRight: 'RightCtrl', AltLeft: 'LeftAlt', AltRight: 'RightAlt',
    MetaLeft: 'LeftMeta', MetaRight: 'RightMeta', NumpadDecimal: 'NumpadPeriod', NumpadSubtract: 'NumpadMinus', NumpadAdd: 'NumpadPlus',
    NumpadEqual: 'NumpadEquals',
  };
  const named = (code) => NAMES[code] || (code.startsWith('Key') ? code.slice(3) : code);
  // The browser's own that a student still wants: load again, full screen, its tools, a new or closed tab, its zoom.
  const browsers = (e) => ['F5', 'F11', 'F12'].includes(e.code) || ((e.ctrlKey || e.metaKey) && (['KeyR', 'KeyT', 'KeyW', 'KeyN', 'KeyL', 'Equal', 'Minus', 'Digit0', 'NumpadAdd', 'NumpadSubtract', 'Numpad0'].includes(e.code) || (e.shiftKey && ['KeyI', 'KeyJ', 'KeyC'].includes(e.code))));
  addEventListener('keydown', (e) => {
    if (inCode(document.activeElement) || browsers(e)) return;
    const on = document.activeElement, field = isField(on), enter = e.code === 'Enter' || e.code === 'NumpadEnter';
    if (keys.down(e, () => { app.KeyPressed('Tab', true, 0); app.KeyPressed('Tab', false, 0); })) return; // a field is let go by its Tab
    // Enter is a new line where there are many, and the view's anywhere else -- there too with Ctrl.
    if (!field || e.code === 'Tab' || (enter && (on.tagName === 'INPUT' || e.ctrlKey || e.metaKey))) e.preventDefault();
    if (!e.repeat || field) app.KeyPressed(named(e.code), true, modifiers(e));
  }, true);
  addEventListener('keyup', (e) => keys.up(e) || app.KeyPressed(named(e.code), false, modifiers(e)), true);
  const lost = () => { held = 0; app.Lost(); };
  addEventListener('blur', lost);
  // Closed or put behind another tab, the page may get no more frames: what waits to be saved is saved now.
  addEventListener('pagehide', lost);
  document.addEventListener('visibilitychange', () => { if (document.hidden) lost(); });
  // A screen reader presses a button, or goes into a field, with no mouse and no key.
  addEventListener('click', (e) => { if (e.detail === 0 && !inCode(e.target)) keys.press(e.target.closest?.('.b')); }, true);
}

canvas.addEventListener('webglcontextlost', () => location.reload());
start().catch(fail);
