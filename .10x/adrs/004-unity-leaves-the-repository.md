# ADR-004: Unity leaves the repository

**Status:** Accepted
**Date:** 2026-12-24
**Feature:** without-unity

## Context
Since ADR-001 and ADR-002 the browser app and the download run the view without Unity. Two versions in one tree meant `#if`s, two
builds and Unity's folders around code Unity no longer runs. Ahmad: "Strip out / remove unity/ things that are not needed from the
project ( be carful if they are used )". Nobody but Ahmad uses the released version yet.

## Decision
- The Unity project goes: scenes, settings, packages, editor code, the template, `.meta` files, and code only its builds ran.
- What is still used moves out of Unity's folders: `Source/` for the code, `Exercises/`, `App/page/` for the fonts and the editor.
- The editor's Edit Mode and Play Mode tests that hold something move to `App/View.Tests`, run on the download's own program with its
  page in a browser with no window. This comes first, in a commit of its own, so that nothing is removed while untested.
- `using UnityEngine` stays in the view. It names `App/Engine`, which has none of Unity's code.
- The `v5.1.0` tag is the Unity version's source.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Keep both versions building | A way back at any commit | Every change to the view made and tried twice, with a licence for one of them | The tag is the way back |
| Rename `UnityEngine` too | No word of Unity left | A change to nearly every file of the view, and no behaviour gained | Can be done later by itself |
| Start a new repository | Clean history | Loses the reasons the history holds, and the exercises' and releases' links | Nothing gained |

## Consequences
- Better: one version, built and tested with free tools, by CI too; 800 files where there were 1,432.
- Worse: no pixel reference shots until something takes them again; 5.1 can be changed only from its tag.
- Risk: a test left behind held something. 379 were carried over; what was not is listed in the pull request.
