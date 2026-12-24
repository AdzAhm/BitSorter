# Built
App/ as planned in ADR-001: engine, view build, browser program, page, tests. The view's scripts are unchanged. Four files that call
the Unity page's plugin are rewritten as they are compiled, the originals untouched.

Debt: App is not in the CI. The code still says `using UnityEngine`.

## A laptop's window (2026-12-24)
Words stop at 0.9 pixels a unit (`Screen.UnitScale`), so a laptop's window holds about 1520 by 730 units, and the workbench has a
layout for windows under 900 units tall (`WorkbenchPanel.Short.cs`). Tall windows are untouched. It is in the shared view, but
Unity's canvas never makes a 16 by 9 window that short. Checked at 1280 by 585, 1366 by 657 and 1536 by 730 by `App/Tests/page.mjs`.
Unity's own Edit and Play Mode tests have not been run on it: they need Unity.
