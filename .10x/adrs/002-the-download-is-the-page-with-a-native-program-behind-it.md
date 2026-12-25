# ADR-002: The download is the page with a native program behind it

**Status:** Accepted
**Date:** 2026-12-24
**Feature:** without-unity

## Context
Ahmad asked for a web app and, for those who want it, a download with better performance and room for bigger designs. It has to be the
same interface. WebAssembly runs heavy work several times slower than native .NET, on one thread, and a tab's memory is limited.

## Decision
One program, `App/Native`: the same view and engine run by .NET itself, and the same page (`App/page`) showing it. The program listens
on 127.0.0.1 alone, on a port the system picks, and opens the page in a window of Edge or Chrome with no tabs or address bar (or in the
default browser where neither is there). The page and the program talk over one WebSocket: input goes in, drawing comes out, and the few
questions the engine asks (where an element came out, what is under the pointer) wait for the page's answer.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Electron, or an installed web page | Usual | Still WebAssembly inside: no faster, no more memory; Electron adds over 100 MB | It would not be what was asked for |
| A web view in a window of our own (WebView2, Photino) | A true window, its own icon | A native library for each system, none of which can be tried here | Can be added later round the same program |
| ASP.NET as the server | Written already | Tens of MB for one socket and ten files | `TcpListener` and .NET's own `WebSocket` do it |

## Consequences
- Better: one interface; only how the page reaches the engine differs (`page/wasm.js`, `page/native.js`).
- Better: the save is a file in a folder of its own, never the Unity version's, and is written as the window closes.
- Worse: what is drawn is one screen refresh later than in the browser version.
- Worse: it needs a browser on the computer, which Windows always has. The program is not signed, so Windows asks before the first run.
- Risk: another web page, or another person on the computer, reaching the port. Every address starts with a random key made at each
  start, the Host and the Origin have to be the program's own, and a second page is refused while one is open.
