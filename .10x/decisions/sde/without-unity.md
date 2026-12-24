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
Debt: `CodeEditorView` and `FoldedView` still hold the code editor Unity's desktop build had, which the page's CodeMirror replaced; the
DATA switch does nothing, and stays until Ahmad says; the README's pictures are 5.1's.
Found by GitHub's run and fixed: the code's box stayed on the page when its scene was taken down with the code up. Run the interface's
tests all in one go before a push, as the CI does: split four ways here, no part of them showed it.
