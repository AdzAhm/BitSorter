// The page as a student uses it, in Chromium: node App/Tests/page.mjs [url] [folder for pictures]. Needs App/dist served there.
// With the download's program in place of the url, each test starts one of its own, its save in a folder made for it.
import { spawn } from 'node:child_process';
import { mkdtempSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
const require = createRequire(process.env.PLAYWRIGHT_FROM || '/opt/node22/lib/node_modules/');
const { chromium } = require('playwright');
const url = process.argv[2] || 'http://localhost:8102/', pictures = process.argv[3];
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
let failed = 0;
const program = !/^http/.test(url);
const begin = (folder) => new Promise((yes) => spawn(url, ['--no-window', '--folder', folder]).stdout.once('data', (d) => yes(String(d).trim())));

async function open(size, scale = 1) {
  const context = await browser.newContext({ viewport: { width: size[0], height: size[1] }, deviceScaleFactor: scale, acceptDownloads: true, hasTouch: size[0] < size[1] });
  const p = await context.newPage();
  p.wrong = [];
  p.folder = program && mkdtempSync(join(tmpdir(), 'bitsorter-'));
  p.url = program ? await begin(p.folder) : url;
  p.on('pageerror', (e) => p.wrong.push(String(e)));
  p.on('console', (m) => { if (m.type() === 'error' && !/favicon|\/link/.test(m.text())) p.wrong.push(m.text().slice(0, 500)); });
  await ready(p);
  return p;
}
async function ready(p) {
  await p.goto(p.url);
  await p.waitForFunction(() => window.bitSorter?.frames > 5 && !document.getElementById('bs-loading'), null, { timeout: 60000 });
}
// Every word of the shell on screen, with the middle of where it stands.
const words = (p) => p.evaluate(() => [...document.querySelectorAll('#shell .x')].filter((x) => x.textContent && x.checkVisibility({ visibilityProperty: true })).map((x) => {
  const r = x.closest('.t').getBoundingClientRect();
  return { text: x.textContent, x: r.x + r.width / 2, y: r.y + r.height / 2 };
}));
const find = async (p, text) => (await words(p)).find((w) => (text instanceof RegExp ? text.test(w.text) : w.text === text));
const sees = async (p, text, ms = 10000) => {
  for (const end = Date.now() + ms; Date.now() < end; await p.waitForTimeout(50)) if (await find(p, text)) return true;
  return false;
};
// The view answers a key or a press a frame or two after it: counted in frames, since a computer short of time draws a few a second.
// A page loaded again meanwhile has no mark, and is not waited for.
const answered = async (p, frames = 3) => {
  await p.evaluate(() => { window.bitSorter.mark = window.bitSorter.frames; });
  await p.waitForFunction((n) => { const s = window.bitSorter; return s && (s.mark === undefined || s.frames > s.mark + n); }, frames);
};
// Where a word is, once it has stood for a frame: a menu's is on screen a frame before a press on it counts.
const place = async (p, text) => {
  if (!(await sees(p, text))) throw new Error(`nothing says ${text}`);
  await answered(p, 1);
  const w = await find(p, text);
  if (!w) throw new Error(`${text} went`);
  return w;
};
const press = async (p, text, how) => {
  const w = await place(p, text);
  await p.mouse.click(w.x, w.y, { delay: 40, ...how });
  await p.waitForTimeout(200);
  await answered(p);
};
// Typed once there is a field to type into, as a student does.
const typeIn = async (p, text) => {
  await p.waitForFunction(() => /^(INPUT|TEXTAREA)$/.test(document.activeElement.tagName), null, { timeout: 15000 });
  await p.keyboard.type(text);
};
const check = (name, right, more = '') => { if (!right) failed++; console.log(right ? 'ok  ' : 'FAIL', name, right ? '' : more); };
const picture = (p, name) => pictures && p.screenshot({ path: `${pictures}/${name}.png` });
async function test(name, run, size = [1667, 1041], scale) {
  const p = await open(size, scale);
  try { await run(p); } catch (e) { check(name, false, String(e).slice(0, 300)); await picture(p, 'failed-' + name.replace(/\W+/g, '-')); }
  check(name + ': nothing went wrong', p.wrong.length === 0, p.wrong[0]);
  await p.context().close();
}

// The PIPELINE tab: the program's instructions a row each, a cycle gone to by its column, and the tab gone with the processor.
async function pipeline(p, name = 'pipeline') {
  await press(p, 'PIPELINE');
  check(name + ' shows the program', await sees(p, 'addi s0, zero, 0') && await sees(p, /^57 cycles, /, 15000), JSON.stringify(await find(p, /cycles, /)));
  const head = await find(p, '8');
  await p.mouse.click(head.x, head.y + 40, { delay: 40 });
  check(name + ' goes to a cycle and says what happens in it', await sees(p, /^Cycle 8: blt at 014 goes to 00c/), JSON.stringify(await find(p, /^Cycle/)));
  await picture(p, name);
}

const only = process.env.ONLY;

const tests = {
  // A save the Unity version made (unity-save.json), in the database it keeps, beside another game's on the same site.
  async 'a save from the Unity version is brought over'(p) {
    if (program) return;
    const bases = () => p.evaluate(async () => (await indexedDB.databases()).map((d) => d.name));
    check('no database of Unity\'s is made where there was none', !(await bases()).includes('/idbfs'));
    await p.goto(new URL('style.css', p.url).href);
    await p.evaluate(async (save) => {
      const over = (r) => new Promise((yes, no) => { r.onsuccess = () => yes(r.result); r.onerror = r.onblocked = no; });
      await over(indexedDB.deleteDatabase('BitSorter'));
      const r = indexedDB.open('/idbfs', 21);
      r.onupgradeneeded = () => r.result.createObjectStore('FILE_DATA');
      const base = await over(r), t = base.transaction('FILE_DATA', 'readwrite'), put = (name, contents, day) => t.objectStore('FILE_DATA').put({ timestamp: new Date(2026, 11, day), mode: 33206, contents }, name);
      const text = (x) => new TextEncoder().encode(x);
      const prefs = [...text('UnityPrf'), 0, 0, 1, 0, 0, 0, 16, 0, 4, ...text('name'), 3, ...text('abc'), 14, ...text('bitsorter.look'), 0xfe, 4, 0, 0, 0];
      put('/idbfs/aa/progress.json', text(save), 2);
      put('/idbfs/aa/PlayerPrefs', new Uint8Array(prefs), 2);
      put('/idbfs/bb/progress.json', text('{"level":3}'), 20);
      await new Promise((yes) => { t.oncomplete = yes; });
      base.close();
    }, readFileSync(new URL('unity-save.json', import.meta.url), 'utf8'));
    await ready(p);
    check('its circuit is open', await sees(p, 'LAB2'));
    await press(p, 'SETTINGS');
    await picture(p, 'from-unity');
    const kept = () => p.evaluate(() => new Promise((yes) => { const r = indexedDB.open('BitSorter'); r.onsuccess = () => { const q = r.result.transaction('files').objectStore('files').get('settings.txt'); q.onsuccess = () => { r.result.close(); yes(q.result); }; }; }));
    check('and its style is on', /^bitsorter\.look=4$/m.test(await kept()), await kept());
    await ready(p);
    check('and both are there the next time', await sees(p, 'LAB2') && (await bases()).includes('/idbfs'));
  },
  // The page's own Content-Security-Policy: a picture, a request and a script from elsewhere, as an opened file might get it to ask for.
  async 'nothing outside is reached'(p) {
    const asked = [];
    await p.context().route('http://elsewhere.test/**', (r) => { asked.push(r.request().url()); return r.fulfill({ status: 200, headers: { 'access-control-allow-origin': '*' }, body: '' }); });
    const refused = await p.evaluate(async () => {
      const said = [];
      document.addEventListener('securitypolicyviolation', (e) => said.push(e.effectiveDirective));
      const e = document.createElement('div');
      e.style.cssText = 'position:absolute;width:9px;height:9px;background:url(http://elsewhere.test/picture)';
      document.getElementById('shell').append(e);
      await fetch('http://elsewhere.test/request').catch(() => {});
      for (const how of [{ src: 'http://elsewhere.test/script.js' }, { textContent: 'window.ranAnyway = true' }]) document.head.append(Object.assign(document.createElement('script'), how));
      await new Promise((r) => setTimeout(r, 500));
      e.remove();
      return { said: said.sort().join(' '), ran: !!window.ranAnyway };
    });
    check('nothing outside is asked for', asked.length === 0, asked.join(' '));
    check('and the page\'s policy is what refused it', refused.said === 'connect-src img-src script-src-elem script-src-elem' && !refused.ran, JSON.stringify(refused));
    p.wrong = p.wrong.filter((w) => !/Content Security Policy/.test(w));
  },
  async 'a circuit is kept'(p) {
    // The card on the start page: the chip in the header says MY CIRCUIT too, and steps to the next sample.
    const card = (await words(p)).find((w) => w.text === 'MY CIRCUIT' && w.y > 200);
    await p.mouse.click(card.x, card.y, { delay: 40 });
    await p.waitForTimeout(400);
    await press(p, 'NOT');
    await p.mouse.click(700, 400, { delay: 40 });
    await p.keyboard.press('Escape');
    check('a part placed', await sees(p, /^NOT g1/), JSON.stringify((await words(p)).slice(10, 20)));
    await p.waitForTimeout(1500);
    await ready(p); // A circuit opened is fitted to its window, so the part now stands in the middle of it.
    check('it is there after loading the page again', await sees(p, 'NOTHING SELECTED') && !(await find(p, 'SAMPLES')));
    await p.mouse.click(826, 464, { delay: 40 });
    check('and can be selected', await sees(p, /^NOT g1/));
    await p.waitForTimeout(900); // Past the double-click's own time, so the click above is not the first of it.
    await p.mouse.dblclick(826, 464, { delay: 50 });
    check('a double-click puts the keyboard in a field', await p.waitForFunction(() => document.activeElement.tagName === 'INPUT', null, { timeout: 8000 }).then(() => true, () => false));
    await p.keyboard.press('Control+A');
    await p.keyboard.type('inv1');
    await picture(p, 'field');
    await p.keyboard.press('Enter');
    check('a name typed and entered', await sees(p, /^NOT inv1/));
    await p.waitForTimeout(300);
    await p.mouse.click(826, 464, { button: 'right' });
    check('a right-click opens the menu', await sees(p, /COPY/));
    await picture(p, 'menu');
    await p.keyboard.press('Escape');
    await p.keyboard.press('Control+z');
    await p.waitForTimeout(300);
    await p.mouse.click(826, 464, { delay: 40 });
    check('Ctrl+Z takes the name back', await sees(p, /^NOT g1/));
  },
  // The header's name of what is open lists the samples; it stepped to the next, away from the circuit whose name was clicked.
  async 'the name of what is open'(p) {
    await press(p, 'NEW CIRCUIT');
    await typeIn(p, 'mine');
    await p.keyboard.press('Enter');
    check('a new circuit says how to begin', await sees(p, /^Nothing here yet/));
    await picture(p, 'new-circuit');
    await press(p, 'MINE');
    check('its name opens a list, the circuit still open', await sees(p, 'OPEN ANOTHER CIRCUIT') && await sees(p, /^Nothing here yet/));
    await picture(p, 'open-list');
    await press(p, 'SAMPLE: COUNTER');
    check('a sample chosen from it opens', await sees(p, /^A three-bit counter/) && !(await find(p, 'OPEN ANOTHER CIRCUIT')) && !(await find(p, /^Nothing here yet/)));
    const says = (await find(p, /^A three-bit counter/)).text;
    check('and is described in full', !says.endsWith('...'), says);
  },
  async 'a button under the pointer'(p) {
    await press(p, 'REFERENCE');
    await p.keyboard.press('Space');
    const seen = async (text) => { const w = await find(p, text); await p.mouse.move(w.x, w.y); await p.waitForTimeout(200); return p.evaluate(([x, y]) => getComputedStyle(document.elementFromPoint(x, y).closest('.t') || document.body).backgroundImage, [w.x, w.y]); };
    await place(p, 'PLAY');
    check('shows it', /gradient/.test(await seen('PLAY')));
    check('and a word that is no button does not', !/gradient/.test(await seen('RUN TO')));
    await picture(p, 'hover');
  },
  async 'the keyboard alone'(p) {
    const on = () => p.evaluate(() => { const e = document.activeElement.closest('.b, .i'); return e ? e._field ? e._field.getAttribute('aria-label') : e.getAttribute('aria-label') || e._line.textContent : ''; });
    const to = async (text, back, most = 90) => { for (let i = 0; i < most; i++) { await p.keyboard.press(back ? 'Shift+Tab' : 'Tab'); await p.waitForTimeout(30); if ((await on()) === text) return true; } return false; };
    await p.keyboard.press('Tab');
    check('Tab goes to the first button', await on() === 'HOME', await on());
    await p.keyboard.press('Tab');
    check('and to the next', await on() === 'FILE', await on());
    await p.keyboard.press('Shift+Tab');
    check('Shift+Tab back', await on() === 'HOME', await on());
    await picture(p, 'focus');
    check('to a sample on the page', await to('REFERENCE'), await on());
    await p.keyboard.press('Enter');
    check('Enter opens it', await sees(p, 'NOTHING SELECTED') && await p.waitForFunction(() => ![...document.querySelectorAll('.x')].some((x) => x.textContent === 'SAMPLES' && x.checkVisibility())).then(() => true, () => false));
    check('to PAUSE', await to('PAUSE'), await on());
    await p.keyboard.press('Space');
    await answered(p);
    check('Space presses it, and does not play as well', await on() === 'PLAY', await on());
    check('to a field', await to('run to'), await on());
    await answered(p);
    await p.keyboard.type('5');
    await p.keyboard.press('Tab');
    await answered(p);
    check('and out of it, the keyboard the button\'s', await p.evaluate(() => document.activeElement.classList.contains('b')), await on());
    await p.keyboard.press('e');
    check('and the workbench has its keys back', await sees(p, /VCD/));
    await p.keyboard.press('Escape');
    await answered(p);
    check('to FILE', await to('FILE', true), await on());
    await p.keyboard.press('Enter');
    await sees(p, /^EXPORT PROJECT/);
    await answered(p);
    await p.keyboard.press('Tab');
    const item = await on();
    check('in its menu', item !== 'HOME' && item !== 'EXERCISES' && item !== 'FILE', item);
    for (let i = 0; i < 30; i++) await p.keyboard.press('Tab');
    check('and round it, never behind it', !['HOME', 'EXERCISES', 'FILE', ''].includes(await on()), await on());
    await p.keyboard.press('Escape');
    for (const end = Date.now() + 5000; Date.now() < end && await find(p, /^EXPORT PROJECT/); await p.waitForTimeout(50));
    await answered(p);
    await p.keyboard.press('Tab');
    check('and with it closed, back to FILE', await on() === 'FILE', await on());
    const bare = await p.evaluate(() => [...document.querySelectorAll('.b')].filter((b) => b.getAttribute('role') !== 'button' || !(b.getAttribute('aria-label') || b._line.textContent)).length);
    check('every button is one to a screen reader, and has a name', bare === 0, bare);
    await p.evaluate(() => [...document.querySelectorAll('.b')].find((b) => b._line.textContent === 'EXERCISES').click());
    check('a screen reader\'s press opens a page', await sees(p, /^Pick an exercise/));
  },
  // A browser that will not write says so while there is still something to export, and a write that works later ends it.
  async 'a save the browser refuses is said'(p) {
    if (program) return;
    const card = (await words(p)).find((w) => w.text === 'MY CIRCUIT' && w.y > 200);
    await p.mouse.click(card.x, card.y, { delay: 40 });
    await p.waitForTimeout(400);
    check('nothing is said while saving works', !(await find(p, /could not save/i)));
    await p.evaluate(() => {
      window.told = 0;
      const put = IDBObjectStore.prototype.put, tell = Storage.prototype.setItem;
      Storage.prototype.setItem = function (...a) { window.told++; return tell.apply(this, a); };
      IDBObjectStore.prototype.put = function () { throw new DOMException('full', 'QuotaExceededError'); };
      window.allowSaves = () => { IDBObjectStore.prototype.put = put; };
    });
    await press(p, 'NOT');
    await p.mouse.click(700, 400, { delay: 40 });
    await p.keyboard.press('Escape');
    check('a save refused is said', await sees(p, /could not save/i, 4000), JSON.stringify((await words(p)).map((w) => w.text).slice(0, 25)));
    await picture(p, 'save-refused');
    check('and no other tab is told of it', await p.evaluate(() => window.told) === 0);
    await p.evaluate(() => window.allowSaves());
    let still = true;
    for (const end = Date.now() + 9000; still && Date.now() < end; await p.waitForTimeout(100)) still = !!(await find(p, /could not save/i));
    check('it is tried again, and no longer said once written', !still);
    check('and the other tabs are told then', await p.evaluate(() => window.told) === 1);
    await ready(p);
    await p.mouse.click(826, 464, { delay: 40 });
    check('the part is there after loading the page again', await sees(p, /^NOT g1/));
  },
  async 'a browser that keeps nothing is said'(p) {
    if (program) return;
    await p.addInitScript(() => { IDBFactory.prototype.open = () => { throw new DOMException('denied', 'SecurityError'); }; });
    await ready(p);
    const card = (await words(p)).find((w) => w.text === 'MY CIRCUIT' && w.y > 200);
    await p.mouse.click(card.x, card.y, { delay: 40 });
    check('it is said as a circuit is opened', await sees(p, /saves nothing here/i), JSON.stringify((await words(p)).map((w) => w.text).slice(0, 25)));
    await picture(p, 'no-storage');
  },
  // Closed inside the half second an edit waits to be written: the page writes it as it goes.
  async 'an edit is kept as the page is closed'(p) {
    if (program) return;
    const card = (await words(p)).find((w) => w.text === 'MY CIRCUIT' && w.y > 200);
    await p.mouse.click(card.x, card.y, { delay: 40 });
    await p.waitForTimeout(1500);
    const w = await find(p, 'NOT');
    await p.mouse.click(w.x, w.y, { delay: 40 });
    await p.waitForTimeout(200);
    await p.mouse.click(700, 400, { delay: 40 });
    await p.waitForFunction((n) => window.bitSorter.frames > n + 1, await p.evaluate(() => window.bitSorter.frames));
    const next = await p.context().newPage();
    await p.close({ runBeforeUnload: true });
    await ready(Object.assign(next, { url: p.url }));
    await answered(next); // fitted to its window
    await next.mouse.click(826, 464, { delay: 40 });
    check('the part placed as it closed is there', await sees(next, /^NOT g1/), JSON.stringify((await words(next)).map((x) => x.text).slice(0, 12)));
  },
  // A browser drops a write still open when its page goes, so each is asked for and committed in the one step, which the test above
  // meets only on a busy machine: six closes in forty lost the edit (2026-12-25).
  async 'a save is handed over whole at once'(p) {
    if (program) return;
    await p.evaluate(() => {
      window.writes = [];
      const { put } = IDBObjectStore.prototype, { commit } = IDBTransaction.prototype;
      IDBObjectStore.prototype.put = function (...all) { window.writes.push({ name: all[1], of: this.transaction, whole: false }); return put.apply(this, all); };
      IDBTransaction.prototype.commit = function () { for (const w of window.writes) if (w.of === this) w.whole = true; return commit.call(this); };
    });
    const card = (await words(p)).find((w) => w.text === 'MY CIRCUIT' && w.y > 200);
    await p.mouse.click(card.x, card.y, { delay: 40 });
    await p.waitForTimeout(1500);
    await press(p, 'NOT');
    await p.mouse.click(700, 400, { delay: 40 });
    await p.waitForFunction((n) => window.bitSorter.frames > n + 1, await p.evaluate(() => window.bitSorter.frames));
    const writes = await p.evaluate(() => { dispatchEvent(new Event('pagehide')); return window.writes.map(({ name, whole }) => ({ name, whole })); });
    check('the edit is written as the page goes, and committed', writes.some((w) => w.name === 'progress.json') && writes.every((w) => w.whole), JSON.stringify(writes));
  },
  async 'an exercise'(p) {
    await press(p, /^START: 1/);
    await picture(p, 'exercise');
    check('it opens with GOAL and CHECK', await sees(p, 'CHECK') && await sees(p, 'GOAL'));
    await p.waitForTimeout(500);
    await press(p, 'CHECK'); // with the brief still up: one press checks
    await sees(p, /^CHECK: .* failed/, 15000);
    const verdict = await p.evaluate(() => { const x = [...document.querySelectorAll('#shell .x')].find((e) => /^CHECK: .* failed/.test(e.textContent) && e.checkVisibility()); return x && getComputedStyle(x).fontFamily; });
    check('a failed CHECK is said in bold', /bs2/.test(verdict), verdict);
    await picture(p, 'exercise-check');
  },
  // A student's machine code typed into the window, a line that is wrong, a file in its place, and the run.
  async 'a program of the student\'s own'(p) {
    await press(p, 'YOURS');
    check('its window opens on the example', await sees(p, 'YOUR OWN PROGRAM') && await sees(p, '5 instructions'));
    await p.waitForFunction(() => document.activeElement.selectionEnd > 0); // All of it chosen, a frame after the window.
    await p.keyboard.type('00500513\naddi a0, a0, 1');
    check('typed over it, a line that is no machine code is said', await sees(p, /^Line 2: addi/));
    const round = [];
    for (let i = 0; i < 8; i++) {
      await p.keyboard.press('Tab');
      await answered(p);
      round.push(await p.evaluate(() => { const e = document.activeElement; return e.tagName === 'TEXTAREA' ? 'the code' : e._line?.textContent; }));
    }
    check('Tab goes out of the code, round the window and into it again', round.includes('OPEN A FILE...') && round.includes('LOAD AND RUN') && round.indexOf('the code') > 0, round.join());
    const chooser = p.waitForEvent('filechooser');
    await press(p, 'OPEN A FILE...');
    await (await chooser).setFiles({ name: 'double.hex', mimeType: 'text/plain', buffer: Buffer.from('00500513\n00c000ef\n10a02023\n0000006f\n00a50533\n00008067\n') });
    check('a file takes its place', await sees(p, '6 instructions'));
    await picture(p, 'own-program');
    await press(p, 'LOAD AND RUN');
    check('and runs', await sees(p, 'PROGRAM: YOURS') && await sees(p, /100 = 0000000a/, 15000));
    await picture(p, 'own-program-run');
    await p.waitForTimeout(1500);
    await ready(p);
    check('it is there after loading the page again', await sees(p, 'PROGRAM: YOURS') && await sees(p, 'TRANSCRIPT'));
  },
  // Words a design prints, with the characters that part one change of the page from the next: only ever words.
  async 'a design cannot change the page by what it prints'(p) {
    const asked = [];
    p.on('request', (r) => asked.push(r.url()));
    const says = '%cN900001%ct%cplanted%cS900001%cposition:fixed;left:200px;top:200px;width:600px;height:80px;background:url(planted.png)%cT900001%cPLANTED%cR900001%c';
    const codes = [...says.matchAll(/%c/g)].map((_, i) => ([0, 3, 5, 7, 8].includes(i) ? 30 : 31)).join(', ');
    const chooser = p.waitForEvent('filechooser');
    await press(p, 'IMPORT A PROJECT');
    await (await chooser).setFiles({ name: 't.sv', mimeType: 'text/plain', buffer: Buffer.from(`module t; initial begin $display("${says}", ${codes}); #1 $finish; end endmodule\n`) });
    check('it opens', await sees(p, /^imported t/, 15000));
    await press(p, 'TRANSCRIPT');
    check('its line is in the transcript', await sees(p, /N900001/, 15000));
    check('and nothing of its own is on the page', !(await find(p, 'PLANTED')) && !(await p.$('[data-name=planted]')) && !asked.some((u) => u.includes('planted')));
  },
  async 'styles, the counter and settings'(p) {
    await press(p, 'REFERENCE');
    await p.keyboard.press('Space');
    await press(p, 'SETTINGS');
    await press(p, /^FPS COUNTER/);
    await press(p, 'SCHEMATIC LIGHT');
    await p.waitForTimeout(1500);
    check('settings back in the new style', await sees(p, 'SCHEMATIC LIGHT'));
    await p.keyboard.press('Escape');
    await p.waitForTimeout(900);
    await picture(p, 'light');
    // The cover of a change of style is on the same canvas, and goes when it goes: waited for, never counted in seconds.
    const over = () => p.evaluate(() => { const c = document.getElementById('over'), d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data; let n = 0; for (let i = 3; i < d.length; i += 4) n += d[i] > 0; return n; });
    let lit = await over();
    for (const end = Date.now() + 15000; !(lit > 20 && lit < 20000) && Date.now() < end; lit = await over()) await p.waitForTimeout(100);
    check('the frame-rate counter is over it', lit > 20 && lit < 20000, lit);
  },
  // An input found where a student looks for it, beside the input.
  async 'an input set beside the circuit'(p) {
    await press(p, 'NEW CIRCUIT');
    await picture(p, 'name-box');
    await press(p, 'CREATE');
    await press(p, 'INPUT');
    await p.mouse.click(700, 400, { delay: 40 });
    await p.keyboard.press('Escape');
    await p.mouse.click(700, 400, { delay: 40 });
    check('an input says when its value holds', await sees(p, 'VALUE FOR THE WHOLE RUN'), JSON.stringify((await words(p)).map((w) => w.text)));
    await picture(p, 'input-0');
    const one = (await words(p)).filter((w) => w.text === '1' && w.x > 1200).sort((a, b) => a.y - b.y)[0];
    await p.mouse.click(one.x, one.y, { delay: 40 });
    await p.waitForTimeout(500);
    await picture(p, 'input-1');
    await press(p, 'INPUTS');
    await press(p, 'ALL COMBINATIONS');
    await p.waitForTimeout(500);
    check('ALL COMBINATIONS needs nothing chosen', !(await find(p, /Choose the inputs/)));
    await picture(p, 'all-combinations');
  },
  // Everything in one file, brought back after it is gone from here.
  async 'a backup'(p) {
    await press(p, 'NEW CIRCUIT');
    await typeIn(p, 'mine');
    await press(p, 'CREATE');
    await press(p, 'NOT');
    await p.mouse.click(700, 400, { delay: 40 });
    await p.keyboard.press('Escape');
    await press(p, 'FILE');
    const item = await place(p, 'BACK UP ALL MY WORK');
    await picture(p, 'file-menu');
    const [down] = await Promise.all([p.waitForEvent('download', { timeout: 15000 }), p.mouse.click(item.x, item.y, { delay: 40 })]);
    check('everything is saved as one file', /^BitSorter backup .*\.json$/.test(down.suggestedFilename()), down.suggestedFilename());
    const text = readFileSync(await down.path());
    const bring = async (buffer) => {
      await press(p, 'FILE');
      const at = await place(p, 'BRING BACK A BACKUP');
      const [chooser] = await Promise.all([p.waitForEvent('filechooser', { timeout: 15000 }), p.mouse.click(at.x, at.y, { delay: 40 })]);
      await chooser.setFiles([{ name: 'backup.json', mimeType: 'application/json', buffer }]);
      await p.waitForTimeout(500);
    };
    await bring(Buffer.from('{"some":"other file"}'));
    check('a file that is no backup is refused', await sees(p, /not a BitSorter backup/));
    await press(p, 'FILE');
    await press(p, 'DELETE THIS CIRCUIT');
    await press(p, 'DELETE MINE');
    await bring(text);
    check('it asks what to do with it', await sees(p, /^This backup holds 1 circuit/), JSON.stringify((await words(p)).map((w) => w.text).slice(-8)));
    await picture(p, 'backup-asks');
    await press(p, 'ADD IT TO WHAT IS HERE');
    check('and says what came', await sees(p, /^added 1 circuit/));
    await picture(p, 'backup-added');
    await bring(text);
    await press(p, 'REPLACE WHAT IS HERE');
    await p.waitForTimeout(2500);
    check('or opens afresh on what it holds', await sees(p, 'MINE', 8000), JSON.stringify((await words(p)).map((w) => w.text).slice(0, 12)));
    await picture(p, 'backup-replaced');
  },
  async 'code and files'(p) {
    await press(p, 'WRITTEN ADDER');
    await press(p, 'CODE', {});
    await p.keyboard.press('e');
    check('E opens the export menu', await sees(p, /VCD/));
    const w = await place(p, /VCD/);
    const [down] = await Promise.all([p.waitForEvent('download', { timeout: 15000 }), p.mouse.click(w.x, w.y, { delay: 40 })]);
    check('a VCD is saved', /\.vcd$/.test(down.suggestedFilename()), down.suggestedFilename());
    await p.keyboard.press('e');
    const png = await place(p, /PNG/);
    const [shot] = await Promise.all([p.waitForEvent('download', { timeout: 15000 }), p.mouse.click(png.x, png.y, { delay: 40 })]);
    if (pictures) await shot.saveAs(`${pictures}/waves.png`);
    check('a PNG is saved', /\.png$/.test(shot.suggestedFilename()));
    await press(p, 'FILE');
    const item = await place(p, "IMPORT A PROJECT'S FILES");
    const [chooser] = await Promise.all([p.waitForEvent('filechooser', { timeout: 15000 }), p.mouse.click(item.x, item.y, { delay: 40 })]);
    await chooser.setFiles([{ name: 'inv.sv', mimeType: 'text/plain', buffer: Buffer.from('module inv(input logic a, output logic y);\n  assign y = ~a;\nendmodule\n') }]);
    await p.waitForTimeout(1500);
    await picture(p, 'imported');
    check('a file is imported', await sees(p, /inv/i));
  },
  // The code editor's own box: typed in, its keys the writer's and never the workbench's, and folded from its margin.
  async 'writing code'(p) {
    await press(p, 'WRITTEN ADDER');
    await p.waitForTimeout(400);
    await p.mouse.click(1357, 203, { delay: 40 }); // CODE, which is drawn, over the circuit
    const code = () => p.evaluate(() => window.BitSorterCode.getText());
    const line = p.locator('.cm-line');
    check('the code is shown to type into', await line.first().waitFor({ timeout: 5000 }).then(() => true, () => false));
    await line.first().click();
    await p.keyboard.press('Control+End');
    await p.keyboard.type('// g kept as typed');
    check('what is typed is the code', /g kept as typed/.test(await code()), await code());
    check('and no key of it the workbench\'s', !(await find(p, 'SAVE AS A PNG')) && !(await find(p, 'START: 1')));
    await p.keyboard.press('Control+z');
    check('Ctrl+Z takes the typing back', !/as typed/.test(await code()), await code());
    await line.nth(1).click();
    await p.keyboard.press('Home');
    const was = (await code()).split('\n')[1];
    await p.keyboard.press('Tab');
    check('Tab indents by four spaces', (await code()).split('\n')[1] === '    ' + was, await code());
    await p.keyboard.press('Shift+Tab');
    await p.keyboard.press('Control+/');
    check('Ctrl+/ comments the line', /^\s*\/\//.test((await code()).split('\n')[1]), await code());
    await p.keyboard.press('Control+/');
    await line.nth(5).click(); // ");", its header's last
    await p.keyboard.press('End');
    await p.keyboard.type('\nlogic typed = 1;');
    await p.keyboard.press('Control+s');
    await p.waitForTimeout(300);
    await p.keyboard.press('Escape');
    await press(p, '+ SIGNAL');
    check('Ctrl+S applies it: the run has the signal typed', await sees(p, /typed/), JSON.stringify((await words(p)).slice(-12)));
    await p.keyboard.press('Escape');
    await p.keyboard.press('Escape');
    await p.waitForTimeout(300);
    await line.first().click();
    const many = await line.count();
    await p.keyboard.press('Control+Alt+BracketLeft');
    await p.waitForTimeout(200);
    check('its blocks fold', await line.count() < many, many);
    await picture(p, 'folded');
    await p.keyboard.press('Control+Alt+BracketRight');
    await p.waitForTimeout(200);
    check('and open again', await line.count() === many);
    await p.keyboard.press('Control+End');
    await p.keyboard.type('\nnonsense');
    check('a fault is marked', await p.locator('.cm-lint-marker-error').first().waitFor({ timeout: 5000 }).then(() => true, () => false));
    await picture(p, 'fault');
    await p.keyboard.press('Escape');
    await p.waitForTimeout(200);
    check('Escape lets the code go', await p.evaluate(() => !document.activeElement.closest('.cm-editor')));
  },
  // Written as a programmer writes it: suggestions, brackets that close themselves, an else under its if, several carets.
  async 'writing code with suggestions'(p) {
    await press(p, 'WRITTEN ADDER');
    await p.waitForTimeout(400);
    await p.mouse.click(1357, 203, { delay: 40 }); // CODE
    const code = () => p.evaluate(() => window.BitSorterCode.getText());
    const list = p.locator('.cm-tooltip-autocomplete'), lit = () => p.locator('.cm-tooltip-autocomplete li[aria-selected]').innerText();
    // The list for this word: the last word's stays, greyed out and taking no key, until it is ready.
    const shown = () => p.locator('.cm-tooltip-autocomplete:not(.cm-tooltip-autocomplete-disabled)').waitFor({ timeout: 5000 }).then(() => p.waitForTimeout(150));
    const line = p.locator('.cm-line');
    await line.first().waitFor({ timeout: 5000 });
    // The code is a box the page lays over everything the view draws: it must leave the window's edge, and the arrows on it, in sight.
    const under = await p.evaluate(() => {
      const box = document.getElementById('bitsorter-code').getBoundingClientRect();
      const arrows = [...document.querySelectorAll('#shell .b')].map((b) => b.getBoundingClientRect()).filter((r) => r.width > 4 && r.width < 20 && r.height > 20 && r.height < 50);
      return { arrows: arrows.length, covered: arrows.filter((r) => r.right > box.left && r.left < box.right && r.bottom > box.top && r.top < box.bottom).length };
    });
    check('the code covers neither side panel\'s arrow', under.arrows === 2 && under.covered === 0, JSON.stringify(under));
    const whole = await code(), tall = await p.evaluate(() => document.getElementById('bitsorter-code').style.height);
    await line.nth(5).click(); // ");", its header's last
    await p.keyboard.press('End');
    await p.keyboard.type('\nlogic tally;\nassign tall');
    await shown(); // so that a list is up as the next word is begun
    await p.keyboard.type('y = ');
    await p.keyboard.type('c');
    await shown();
    check('a name of the code is suggested, with what it is', /^c(in|out|arry)?[\s\S]*logic/.test(await lit()), await lit());
    await picture(p, 'suggested');
    await p.keyboard.press('Escape');
    check('Escape shuts the suggestions and no more', !(await list.count()) && await p.evaluate(() => window.BitSorterCode.focused()));
    await p.keyboard.press('Backspace');
    await p.keyboard.type('1;\nalways_c');
    await shown();
    await p.keyboard.press('Tab');
    check('Tab writes the block', /\n {4}always_comb begin\n {8}\n {4}end/.test(await code()), await code());
    await p.keyboard.press('Control+z');
    check('and one Ctrl+Z takes it out', !/always_comb begin\n {8}\n {4}end/.test(await code()), await code());
    await line.first().click();
    await p.keyboard.press('Control+a');
    await p.keyboard.type('module m(\ninput logic a, b,\noutput logic y\n);\nalways_comb\nif (a)\ny = b;\nelse\ny = 0;\nendmodule');
    check('a module typed straight through is laid out right', (await code()) === 'module m(\n    input logic a, b,\n    output logic y\n);\n    always_comb\n        if (a)\n            y = b;\n        else\n            y = 0;\nendmodule', await code());
    await p.locator('.cm-line').nth(6).click();
    await p.keyboard.press('Home');
    for (let i = 0; i < 2; i++) await p.keyboard.press('Control+d');
    await p.keyboard.type('q');
    check('Ctrl+D writes in both places', (await code()).match(/\bq\b/g)?.length === 2, await code());
    // From the block's own code, which has no fault, once the box has its whole height back: with a fault listed already it
    // may stay as it is.
    await p.keyboard.press('Control+a');
    await p.keyboard.insertText(whole);
    await p.waitForFunction((h) => document.getElementById('bitsorter-code').style.height === h, tall, { timeout: 5000 });
    await answered(p);
    // The faults listed under the code take room from it: the line being typed stays in sight, looked at as soon as the
    // box is made shorter, since a frame later it had come back and only flickered.
    await p.evaluate(() => {
      const api = window.BitSorterCode, lay = api.place;
      window.laid = [];
      api.place = (...where) => {
        lay(...where);
        const caret = document.querySelector('.cm-cursor-primary')?.getBoundingClientRect(), room = document.querySelector('.cm-scroller').getBoundingClientRect();
        window.laid.push({ caret: caret && [caret.top, caret.bottom], room: [room.top, room.bottom], in: !!caret && caret.top >= room.top && caret.bottom <= room.bottom + 1 });
      };
    });
    await p.keyboard.press('Control+End');
    await p.keyboard.type('\n'.repeat(30) + 'nonsense');
    await p.waitForFunction(() => window.laid.length > 0, undefined, { timeout: 5000 });
    await answered(p);
    const laid = await p.evaluate(() => window.laid);
    check('the line typed stays in sight as its fault is listed', laid.every((l) => l.in), JSON.stringify(laid));
  },
  async 'a processor'(p) {
    await press(p, 'PIPELINED RISC-V');
    check('it opens', await sees(p, /^PROGRAM: SUM/, 20000));
    await press(p, 'DESIGN');
    await picture(p, 'processor');
    await pipeline(p);
  },
};
// Every word and field of the shell that shows past the window's right edge, in the dock's tab as it is.
const cutOff = (p) => p.evaluate(() => [...document.querySelectorAll('#shell .x, #shell input')].filter((x) => (x.textContent || x.tagName === 'INPUT') && x.checkVisibility({ visibilityProperty: true })).map((x) => {
  const r = (x.closest('.t') || x.parentElement).getBoundingClientRect();
  return { text: x.textContent || x.placeholder || 'a field', left: r.left, right: r.right, wide: r.width };
}).filter((w) => w.wide >= 1 && (w.right > innerWidth + 1 || w.left < -1)));
// Upright, a tablet's or a phone's: the whole start page inside its sides, words that read, and the rest of it a swipe away.
const upright = { 'phone': [390, 844], 'tablet': [768, 1024] };
// A window nearer square, a 16 by 10 laptop's or an old monitor's: the dock is narrower than its tools beside wide tabs.
const squarer = { '1440 by 900': [1440, 900], '1280 by 800': [1280, 800], '1024 by 768': [1024, 768] };
const sizes = { 'laptop-1280': [[1280, 585], 1], 'laptop-1366': [[1366, 657], 1], 'laptop-1536': [[1536, 730], 1.25], 'sharp': [[1440, 790], 2] };
const jobs = Object.entries(tests).filter(([n]) => !only || n.includes(only)).map(([n, run]) => () => test(n, run));
for (const [n, size] of Object.entries(upright)) if (!only || 'upright'.includes(only)) jobs.push(() => test(n + ' upright', async (p) => {
  check(n + ' upright says the workbench needs more room', await sees(p, /^The workbench needs a wider screen/));
  const out = await p.evaluate(() => [...[...document.querySelectorAll('#shell .s')].find((s) => /START HERE/.test(s.textContent)).querySelectorAll('.x')].filter((x) => {
    const r = x.getBoundingClientRect();
    return x.textContent && r.left < -1 || r.right > innerWidth + 1;
  }).map((x) => x.textContent));
  check(n + ' upright has every word inside its sides', out.length === 0, out.join(' | '));
  const last = await find(p, 'ISA'), swipe = await p.context().newCDPSession(p);
  await picture(p, n + '-upright');
  for (let y = 700; y >= 200; y -= 20) await swipe.send('Input.dispatchTouchEvent', { type: y === 700 ? 'touchStart' : 'touchMove', touchPoints: [{ x: size[0] / 2, y }] });
  await swipe.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await p.waitForTimeout(300);
  if (last.y > size[1]) check(n + ' upright is swiped down', (await find(p, 'ISA')).y < last.y - 300);
  await p.mouse.click(...Object.values(await find(p, 'COUNTER')).slice(1), { delay: 40 });
  check(n + ' upright opens what is pressed', await sees(p, 'SAMPLE: COUNTER') && await sees(p, 'RESTART'));
}, size));
if (!only) jobs.push(...Object.entries(sizes).map(([n, [size, scale]]) => () => test(n, async (p) => {
  await picture(p, n + '-home');
  await press(p, 'REFERENCE');
  await p.keyboard.press('Space');
  await p.waitForTimeout(500);
  await picture(p, n);
  check(n + ' shows the workbench, its room the circuit\'s', await sees(p, 'RESTART') && !(await find(p, 'NOTHING SELECTED')));
  for (let i = 0; i < 50 && await find(p, 'SAMPLES'); i++) await p.waitForTimeout(100); // the start page goes a frame after the workbench comes
  // A laptop's window: words that read, and every one of them, and every button, inside the window.
  const out = await p.evaluate(() => [...document.querySelectorAll('#shell .x')].filter((x) => x.textContent && x.checkVisibility({ visibilityProperty: true })).map((x) => {
    const r = x.closest('.t').getBoundingClientRect(), q = x.getBoundingClientRect();
    return { text: x.textContent, size: parseFloat(getComputedStyle(x).fontSize) * (q.width / x.offsetWidth || 1), left: r.left, right: r.right, bottom: r.bottom };
  }));
  const least = out.reduce((a, b) => (b.size < a.size ? b : a)), cut = out.filter((w) => w.left < 0 || w.right > size[0] - 8 || w.bottom > size[1] + 1);
  check(n + ': the smallest word is 9.5 pixels or more', least.size >= 9.5, JSON.stringify(least));
  check(n + ': nothing runs out of the window', cut.length === 0, JSON.stringify(cut.slice(0, 3)));
  await p.keyboard.press('?');
  await p.waitForTimeout(300);
  await sees(p, 'KEYS AND GESTURES');
  const map = await find(p, 'KEYS AND GESTURES');
  check(n + ': the keyboard map opens in it', map && map.y > 0 && map.y < 80, JSON.stringify(map));
  await p.keyboard.press('Escape');
  await press(p, 'HOME');
  await press(p, 'PIPELINED RISC-V');
  await pipeline(p, n + '-pipeline');
}, size, scale)));
if (!only || 'squarer'.includes(only)) jobs.push(...Object.entries(squarer).map(([n, size]) => () => test(n, async (p) => {
  await press(p, 'REFERENCE');
  await p.keyboard.press('Space');
  for (const with_ of ['', ' with a processor']) {
    if (with_) {
      await press(p, 'HOME');
      await press(p, 'PIPELINED RISC-V');
      await sees(p, /^PROGRAM: SUM/, 20000);
    }
    for (const tab of ['WAVES', 'INPUTS', /^TRANSCRIPT/, 'TIMING', 'CODE']) {
      const at = (await words(p)).filter((w) => (tab instanceof RegExp ? tab.test(w.text) : w.text === tab)).sort((a, b) => b.y - a.y)[0];
      await p.mouse.click(at.x, at.y, { delay: 40 });
      await p.waitForTimeout(400);
      const cut = await cutOff(p);
      check(`${n}: nothing of ${at.text}'s tools runs out of the window${with_}`, cut.length === 0, JSON.stringify(cut));
      await picture(p, `${n} ${at.text}${with_}`.replace(/\W+/g, '-'));
    }
  }
}, size)));
// Three pages at a time: with no graphics card, more starve one another, and a click lands on a frame not yet drawn.
await Promise.all([0, 1, 2].map(async () => { while (jobs.length) await jobs.shift()(); }));
await browser.close();
console.log(failed ? `${failed} failed` : 'all passed');
process.exit(failed ? 1 : 0);
