// The engine in a program on this computer, App/Native, over one WebSocket. What it asks of the page comes many to a message, each a
// number, its values and any bytes, in order (App/Native/Link.cs writes them); what the student does goes back a line each.
const words = new TextDecoder();

export async function connect(progress, rest) {
  progress(0.5);
  // Asked for once the page has all its files: a program done with its first page stops serving them as the next page asks.
  if (document.readyState !== 'complete') await new Promise((r) => addEventListener('load', r, { once: true }));
  await rest;
  // The program starts again to serve a page loaded again, so the first tries may find nobody.
  let socket = null;
  for (let tries = 0; !socket; tries++) {
    socket = await new Promise((yes) => {
      const s = new WebSocket(new URL('link', location.href).href.replace(/^http/, 'ws'));
      s.binaryType = 'arraybuffer';
      s.onopen = () => yes(s);
      s.onerror = () => yes(null);
    });
    if (!socket && tries > 100) throw new Error('its program is not running. Close this window and open BitSorter again.');
    if (!socket) await new Promise((r) => setTimeout(r, 100));
  }
  progress(1);

  let heap = new Uint8Array(0), page = null, started = null, framed = null;
  const say = (...what) => { if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify(what)); };
  const answer = (value) => socket.send(value instanceof Uint8Array ? value : new TextEncoder().encode(value ?? '\0'));
  const number = (n) => answer(new Uint8Array(new Float64Array([n]).buffer));

  socket.onmessage = ({ data }) => {
    const view = new DataView(data);
    heap = new Uint8Array(data);
    let at = 0;
    const int = () => { at += 4; return view.getInt32(at - 4, true); };
    const real = () => { at += 8; return view.getFloat64(at - 8, true); };
    // Bytes stand at a multiple of eight, so a list of numbers can be read where it is.
    const bytes = () => { const n = int(); if (n < 0) return 0; at = (at + 7) & ~7; const from = at; at += n; return from; };
    const text = () => { const n = int(); if (n < 0) return null; at += n; return words.decode(heap.subarray(at - n, at)); };
    while (at < data.byteLength) {
      switch (int()) {
        case 1: page.log(int(), text()); break;
        case 2: page.open(text()); break;
        case 3: page.copy(text()); break;
        case 4: page.shell(text()); break;
        case 5: page.scale(real()); break;
        case 6: page.drop(int()); break;
        case 7: { const count = int(), ids = bytes(), places = bytes(); page.measure(ids, places, count); answer(heap.subarray(places, places + count * 80)); break; }
        case 8: number(page.fieldScroll(int())); break;
        case 9: number(page.pick(real(), real())); break;
        case 10: { const id = int(), count = int(), triangles = int(); page.mesh(id, bytes(), bytes(), bytes(), count, bytes(), triangles); break; }
        case 11: { const id = int(), count = int(); page.text(id, bytes(), count); break; }
        case 12: page.texture(int(), int(), int(), bytes()); break;
        case 13: { const count = int(); page.draw(bytes(), count); break; }
        case 14: {
          const count = int(), w = int(), h = int(), r = real(), g = real(), b = real(), items = bytes(), into = bytes();
          page.picture(items, count, w, h, r, g, b, into);
          answer(heap.subarray(into, into + w * h * 4));
          break;
        }
        case 15: page.code(text(), text(), real(), real(), real(), real(), real()); break;
        case 16: answer(page.codeText()); break;
        case 17: { const name = text(), mime = text(), n = view.getInt32(at, true), from = bytes(); page.download(name, heap.slice(from, from + n), mime); break; }
        case 18: page.pickFiles(int(), int(), int(), int()); break;
        case 19: answer(page.takeFiles()); break;
        case 20: page.reload(); break;
        case 21: started(text()); break;
        case 22: framed?.(); framed = null; break;
        default: throw new Error('The program said something this page does not know.');
      }
    }
  };

  // What the engine would ask every frame goes along with the frame instead: the code editor's state and whether files wait.
  const asked = ['focused', 'takeChanged', 'takeApply', 'takeEscape'];
  const state = () => asked.reduce((bits, what, i) => bits | (page.codeTake(what) ? 1 << i : 0), page.filesWait() ? 16 : 0);
  let under = [0, 0]; // where the pointer is
  const app = {
    Start: (w, h, density) => new Promise((yes) => { started = yes; say('Start', w, h, density); }),
    Frame: (now) => new Promise((yes) => { framed = yes; say('Frame', now, state(), ...under, page.pick(...under)); }),
  };
  for (const name of ['Resize', 'Moved', 'Pressed', 'Released', 'Wheeled', 'Lost', 'Cancelled', 'Typed', 'KeyPressed']) app[name] = (...a) => {
    if (/^(Moved|Pressed|Released|Wheeled)$/.test(name)) under = [a[0], a[1]];
    say(name, ...a);
  };
  return {
    heap: () => heap,
    async join(functions) {
      page = functions;
      socket.onclose = () => page.stopped('its program has stopped. Close this window and open BitSorter again.');
      return app;
    },
  };
}
