# ADR-006: The engine works on pairs of words

**Status:** Accepted
**Date:** 2026-12-26
**Feature:** faster-simulator

## Context
Ahmad was told the simulator could run ten times faster. The site was already compiled ahead of time, and a small program ran in
some 10 ms. A long run did not: 100,000 clock cycles took 1.5 s of work in a browser. Little of that was the circuit's. Every
value was a `LogicVec`, a struct with a reference in it, copied and cleared several times a step; every expression was a tree
walked through virtual calls; and the waves copied each change and wrote its text whether or not it was ever drawn.

## Decision
A signal of up to 64 bits is two words in the engine (`Planes`), and an expression on such values is a list of steps
(`PackedCode`), made once for a design and shared by its runs (`PackedDesign`). Events, changes and transitions hold no
references, so the garbage collector has nothing to follow in them. The waves keep places in the history and read a change, or
write its text, when it is asked for. What is over 64 bits, calls a function, or is a real or a string runs on the trees as before.

The scheduling is not changed: the same deltas, regions, inertial delay, order of processes and race warnings.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Compile the design, as Verilator does | Faster still on clocked designs | Loses delays, x and the changes between, which the workbench exists to show | A different simulator |
| Generate WebAssembly for each design | Fast inner loop | Reflection or a second compiler, and another path in the download | Against the layers' rules |
| Another language for the engine | Perhaps twice as fast | A second language, a bridge, everything verified again | The gain was in the shape of the data |

## Consequences
- Better: long runs take a quarter to an eighth of the time in a browser, and a finished run holds a half to two thirds less memory
  on most designs (a third less on one of many small gates). Small circuits run faster too, though nobody would notice.
- Worse: an operator is written twice, as steps and as a tree. `PackedExpressionTests` holds the two to one answer on random
  expressions, x and z included, and a new operator without steps falls back to its tree. The page downloads 25 KB more.
