// What BitSorter keeps between visits, in this browser's IndexedDB under a file name each, and files in and out.
import { fromUnity } from './unity.js';

const STORE = 'files', KEY = 'BitSorter.save';
let base = null;

function ask(kind, run) {
  return new Promise((yes, no) => {
    const t = base.transaction(STORE, kind), r = run(t.objectStore(STORE));
    t.oncomplete = () => yes(r.result);
    t.onerror = t.onabort = () => no(t.error);
  });
}

/** Every kept file, as [name, text] pairs; none where the browser keeps nothing for this page. */
export async function read() {
  try {
    base = await new Promise((yes, no) => {
      const r = indexedDB.open('BitSorter', 1);
      r.onupgradeneeded = () => r.result.createObjectStore(STORE);
      r.onsuccess = () => yes(r.result);
      r.onerror = () => no(r.error);
      r.onblocked = () => no(new Error('blocked'));
    });
    const names = await ask('readonly', (s) => s.getAllKeys()), texts = await ask('readonly', (s) => s.getAll());
    if (!names.includes('progress.json')) {
      const older = await fromUnity().catch((e) => { console.warn('The Unity version\'s save was not read:', e); return []; });
      for (const [name, text] of older) if (!names.includes(name)) { names.push(name); texts.push(text); keep(name, text); }
    }
    return names.map((n, i) => [n, texts[i]]);
  } catch (e) {
    console.warn('Nothing can be kept between visits here:', e);
    base = null;
    return [];
  }
}

let last = Promise.resolve();
export function keep(name, text) {
  if (base) last = last.then(() => ask('readwrite', (s) => (text === null ? s.delete(name) : s.put(text, name)))).catch((e) => console.error('Not kept:', name, e));
}

const save = { own: '', path: '', elsewhere: false, hearing: false };
export function hearSaves(stamp, path) {
  Object.assign(save, { own: stamp, path, elsewhere: false });
  if (save.hearing) return;
  save.hearing = true;
  addEventListener('storage', (e) => {
    if (e.key !== KEY || !e.newValue) return;
    try {
      const told = JSON.parse(e.newValue);
      if (told.path === save.path && told.stamp !== save.own) save.elsewhere = true;
    } catch { /* not a save told as this page tells one */ }
  });
}
export const savedElsewhere = () => (save.elsewhere ? 1 : 0);
export function tellSave(stamp, path) {
  Object.assign(save, { own: stamp, path });
  last = last.then(() => { try { localStorage.setItem(KEY, JSON.stringify({ path, stamp })); } catch { /* no other tab hears */ } });
}

// A page inside another site may not start a download itself: whoever hosts it there gives window.saveFile.
export function download(name, bytes, mime) {
  if (window.saveFile) { window.saveFile(name, new Blob([bytes], { type: mime })); return; }
  const url = URL.createObjectURL(new Blob([bytes], { type: mime })), link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

let picked = null;
export const filesWait = () => picked !== null;
export function takeFiles() {
  const json = picked;
  picked = null;
  return json;
}

// Held to the import's own limits, which the view hands in: a hidden folder's files are not read, nor one past the largest,
// nor any where there are too many or too much. A file not read goes as its path and size, for the import to say why.
export function pickFiles(folder, maxFiles, maxFileSize, maxTotalSize) {
  const input = document.createElement('input');
  input.type = 'file';
  input.multiple = true;
  input.webkitdirectory = !!folder;
  input.onchange = async () => {
    const path = (f) => f.webkitRelativePath || f.name;
    const files = [...input.files].filter((f) => !path(f).split('/').some((p) => p.startsWith('.') && p !== '.' && p !== '..'));
    const total = files.reduce((sum, f) => sum + (f.size <= maxFileSize ? f.size : 0), 0), reads = files.length <= maxFiles && total <= maxTotalSize;
    const out = await Promise.all(files.map(async (f) => {
      const unread = { path: path(f), text: '', read: false, size: f.size };
      if (!reads || f.size > maxFileSize) return unread;
      try { return { path: path(f), text: await f.text(), read: true, size: f.size }; } catch { return unread; }
    }));
    picked = JSON.stringify({ files: out });
  };
  input.click();
}
