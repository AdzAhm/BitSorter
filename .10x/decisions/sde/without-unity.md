# Built
App/ as planned in ADR-001: engine, view build, browser program, page, tests. The view's scripts are unchanged. Four files that call
the Unity page's plugin are rewritten as they are compiled, the originals untouched.

Debt: the code still says `using UnityEngine`.

## A laptop's window (2026-12-24)
Words stop at 0.9 pixels a unit (`Screen.UnitScale`), so a laptop's window holds about 1520 by 730 units, and the workbench has a
layout for windows under 900 units tall (`WorkbenchPanel.Short.cs`). Tall windows are untouched. It is in the shared view, but
Unity's canvas never makes a 16 by 9 window that short. Checked at 1280 by 585, 1366 by 657 and 1536 by 730 by `App/Tests/page.mjs`.
Unity's own Edit and Play Mode tests have not been run on it: they need Unity.

## The download (2026-12-24)
`App/Native`, as planned in ADR-002, and `App/page/native.js`. Found on the way, and fixed for both versions: clicks and keys made
during a slow frame were read out of order or where the pointer had got to since, and a double-click over slow frames was not one.
A page loaded again now asks for its program only once it has all its files, since the program before it stops serving them then.

Debt: not signed, no icon, not run on Windows or macOS. Very large drawings wait for the page to draw, not for the simulator.

## The PIPELINE tab (2026-12-24)
As planned in ADR-003. In the shared view, so Unity's version has it too once built there; not compiled or tested in Unity. On a
laptop's window its rows are closer, and with the tab there the waves' buttons are too, or EXPORT ran off the end.
Debt: found by names, in one module.

## Unity out of the repository (2026-12-24)
As planned in ADR-004. Gone with Unity's builds, and not replaced: QUIT, full screen, vertical sync, the frame cap, drawing less while
still, the reference shots and the GIF recorder. App is built and tested by the CI.
Debt: the README's pictures are 5.1's.
Found by GitHub's run and fixed: the code's box stayed on the page when its scene was taken down with the code up. Run the interface's
tests all in one go before a push, as the CI does: split four ways here, no part of them showed it.

## Big designs (2026-12-24)
A wire's dashes and bars are drawn by the page's shader from where they are along the wire, not as shapes of their own, and a net that
does not fit a mesh is no longer left out and drawn again every frame. A wire's way is looked for only as far as it can run clear
(`WireObstacles.Reach`), and takes the same route as before to the last bit: held by `RouteSearchTests` on random boards, and compared
once on 4,243 drawings. A 4,004-part drawing routes in 0.8 s where it took 13.7 on the same machine.
Not done: threads (not needed now), keeping routes between edits (an edit of 4,004 parts is 1.1 s, most of it routing), and the faster
graphics card (the page already asks for it; Windows decides, and a launch flag works only with a browser profile of its own).

## 6.0.0 on the site (2026-12-25)
Tried before it went up in Firefox 162 and in WebKitGTK 2.52.6, Safari's engine on Linux, beside Chromium: a sample played, the wheel's
zoom, RUN TO, the code editor, SETTINGS, the pipelined processor, and the page loaded again. Safari itself, a phone and a touch screen
have not been tried. The Unity site is kept as the branch `gh-pages-5.1.0`.

## A hint off the circuit, and the download released (2026-12-25)
The first hint a new student met stood on the fitted circuit's last output. A fit now keeps clear of the strip where it would reach
under it (`SchematicView.Foot`), and goes back when the strip does; a view moved by hand is left. The code, the zoom slider and the
controller's diagram already kept clear. In a laptop's window the circuit is drawn smaller while a hint is up.
Debt: the download does not read the Unity version's Windows save, is not signed, and has not run on macOS.

## The DATA switch gone (2026-12-25)
Ahmad's choice. With it went the PRIVACY section, whose line still said, wrongly since 5.1, that Settings reports which exercises people
get stuck on, and the empty class the view called in place of Unity's analytics. 6.0.0 as released has the switch and the line.

## 6.1.0 (2026-12-25)
Ahmad's yes to the number and the Windows release: pull requests 187 to 197, the fix of 6.0.0's opened-file bug among them. The site
already had all of it and says 6.0.0 until it is next published, which waits for a yes of its own.

## The old code editor gone, and a click before a freeze (2026-12-26)
Ahmad: "make sure nothing is still on". The field Unity's desktop build typed code in was still built, and hidden behind the page's
CodeMirror, on the site and in the download alike. It went, with what only it used: `FoldedView`, `CodeFolds`, `CodeEdits` and
`CodeDocument`'s history of the typing, which CodeMirror keeps. The fixture `folds.js` is held to stays.
And 6.1.0's fault with a double-click after a freeze: `InputState.Held` holds the view's time to the browser's count of clicks both ways.

## 6.2.0 (2026-12-26)
Ahmad's choice of number, over 6.1.1, since it adds things: pull requests 200 to 205, the new wire
drawing among them at Ahmad's word. The site and the Windows download go out together, at Ahmad's word ("No will make a new release"), so the site's number is right again.

## 6.3.0 (2026-12-26)
Ahmad's word ("6.3.0 yes"): pull requests 207 to 209, the speed work, on the site and for Windows together. The save has no new
key, so 6.2.0 and 6.3.0 open each other's.
