# ADR-001: Run the view on a small engine of our own

**Status:** Accepted
**Date:** 2026-12-24
**Feature:** without-unity

## Context
Everything the student sees is 27,000 lines of C# in `Assets/Scripts/View`, written against Unity. It is the look and the
feel Ahmad wants kept. It builds its interface in code, with no scene, prefab, UXML or USS to convert.

## Decision
Compile that code unchanged against `App/Engine`, our own implementation of the Unity types it uses, and draw with the page.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Rewrite the view in TypeScript | Usual web code | Every rule of layout, wiring and keys written twice and drifting | Months, and the last attempt lost the look |
| Draw the whole shell on one canvas | One renderer | Text fields, selection and accessibility made by hand | The page has them already |
| Stay on Unity | Nothing to do | A large download, a licence, blurred small text | Ahmad chose to leave it |

## Consequences
- Better: one source for both versions, so a fix reaches both and they can be compared state by state.
- Worse: the code still says `using UnityEngine`, though nothing of Unity's is there. Renaming it waits until Unity is dropped.
- Risk: something behaves a little differently from Unity. Held by side-by-side shots and by driving the page.
- Risk: speed in WebAssembly on big drawings. Measured before anything is promised.
