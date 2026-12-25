// A student's save from the Unity version of BitSorter, on the same site: its circuits, solves and settings, brought over the first time
// this version opens. Unity keeps its files in the IndexedDB database /idbfs, each under /idbfs/<a number made from the address>/<name>.
// It is only ever read, so the Unity version finds everything as it left it.

/** The save and the settings as this version keeps them, [name, text] pairs; none where there is no Unity save. */
export async function fromUnity() {
  const base = await open();
  if (!base) return [];
  try {
    const store = base.transaction('FILE_DATA').objectStore('FILE_DATA');
    const names = (await ask(store.getAllKeys())).filter((n) => /^\/idbfs\/[^/]+\/progress\.json$/.test(n));
    // Other Unity games may share the site, so a save counts only if it reads as BitSorter's; of two, the last one written.
    let found = null;
    for (const name of names) {
      const file = await ask(base.transaction('FILE_DATA').objectStore('FILE_DATA').get(name)), text = textOf(file);
      if (isSave(text) && (!found || file.timestamp > found.at)) found = { at: file.timestamp, text, folder: name.slice(0, -'progress.json'.length) };
    }
    if (!found) return [];
    const kept = [['progress.json', found.text]];
    const settings = settingsOf((await ask(base.transaction('FILE_DATA').objectStore('FILE_DATA').get(found.folder + 'PlayerPrefs')))?.contents);
    if (settings.length) kept.push(['settings.txt', settings.map(([k, v]) => `${k}=${v}\n`).join('')]);
    return kept;
  } finally { base.close(); }
}

const ask = (r) => new Promise((yes, no) => { r.onsuccess = () => yes(r.result); r.onerror = () => no(r.error); });

// Opening a database makes it where there was none, so one that would be made is given up instead.
const open = () => new Promise((yes) => {
  const r = indexedDB.open('/idbfs');
  r.onupgradeneeded = () => r.transaction.abort();
  r.onsuccess = () => {
    if (r.result.objectStoreNames.contains('FILE_DATA')) return yes(r.result);
    r.result.close();
    yes(null);
  };
  r.onerror = () => yes(null);
});

const textOf = (file) => (file?.contents ? new TextDecoder().decode(file.contents) : '');

function isSave(text) {
  try {
    const save = JSON.parse(text);
    return Array.isArray(save.completed) && Array.isArray(save.hintsSeen);
  } catch { return false; }
}

/**
 * BitSorter's own whole-number settings out of Unity's PlayerPrefs file: a 16-byte head, then for each its name's length, its name and
 * its value, whose first byte says what it is. The switch for reporting is left: this version reports nothing. Anything not understood ends the reading, with what was read before it.
 */
export function settingsOf(bytes) {
  const found = [];
  if (!bytes || new TextDecoder().decode(bytes.subarray(0, 8)) !== 'UnityPrf') return found;
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  try {
    for (let at = 16; at < bytes.length;) {
      const length = view.getUint8(at++), name = new TextDecoder().decode(bytes.subarray(at, at += length)), kind = view.getUint8(at++);
      if (kind === 0xfe) {
        const value = view.getInt32(at, true);
        at += 4;
        if (/^(bitsorter|workbench|keys)\./.test(name) && name !== 'bitsorter.analytics') found.push([name, value]);
      } else if (kind === 0xfd) at += 4;
      else if (kind === 0x80) at += 4 + view.getUint32(at, true);
      else if (kind < 0x80) at += kind;
      else break;
    }
  } catch { /* cut short: what was read stands */ }
  return found;
}
