# ADR-005: The layout lays the wires too

**Status:** Accepted
**Date:** 2026-12-26
**Feature:** faster-wires

## Context
Opening a design of 4,000 gates took about 11 seconds in the browser, 9 of them finding a way for each wire, one at a time, round
parts that had been placed with no thought for wires. Where there was no room the wire ran through a part. Ahmad asked for the
wires to be rebuilt.

## Decision
`LayeredLayout` places the parts and makes every wire's way in one pass: a line for each net in each column it goes by, a track in
each gap where it changes height. The way is kept on the wire (`Route.Laid`) and in the save (`laid`). It holds while the wire's two
pins stand where it ends and no part has been put on it. Bends made by hand win over it. A wire with no way that holds is routed by
search as before.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Make the search faster | Changes no drawing | Already tuned three times; still wires through parts | The parts leave no room to find |
| Search in the background | The page never freezes | Threads are off limits here; wires jump into place | Hides the wait and keeps the faults |
| A layout library (ELK) | Well tried | JavaScript or Java, not in our layers | The download and the tests run in .NET |

## Consequences
- Better: no wire through a part or along another net's in any sample or exercise answer; 4,000 gates open in under 4 seconds.
- Worse: imports are laid out with more room and more bends, and a design of 1,000 gates or fewer opens no faster than it did.
- A save from before has no `laid`, so its circuits keep the layout they had. A BitSorter from before says a save with `laid` is newer.
