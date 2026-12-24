# Built
App/ as planned in ADR-001: engine, view build, browser program, page, tests. The view's scripts are unchanged. Four files that call
the Unity page's plugin are rewritten as they are compiled, the originals untouched.

Debt: App is not in the CI. The code still says `using UnityEngine`.
