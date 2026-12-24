# ADR-003: The pipeline is read off the run, by its signals' names

**Status:** Accepted
**Date:** 2026-12-24
**Feature:** without-unity

## Context
The computer structure half of the course draws a pipeline as a table: an instruction a row, a cycle a column. The pipelined RISC-V
runs here, but only its waves and its drawing show it. CLAUDE.md: anything shown is derived, never restated.

## Decision
A dock tab, PIPELINE, there only when one module has the signals of a five-stage RISC-V, by the sample's names or the textbook's
(`PCF`, `InstrD`, `StallD`, `FlushE`). `PipelineTrace` follows each instruction from the run's values at every clock edge: fetched
address and word, stall, flush, and the register written in each later stage. Every cycle is held to the run, and one it does not bear
out stops the diagram and says so.

## Alternatives considered
| Alternative | Pros | Cons | Why not |
| --- | --- | --- | --- |
| Run a RISC-V model of our own beside the design | Works for any names | Shows what a processor should do, not what this one does | A student's bug would be hidden |
| Find the stages from the netlist's registers | Needs no names | A guess on most designs, wrong without a word | Can be added later |
| Ask the student which signal is which | Works for any design | A form to fill in before anything is seen | Later, if a student's own processor needs it |

## Consequences
- Better: stalls, flushes and forwarding are read, not worked out in the head from waves.
- Worse: a processor with other names, or its stages' signals in different modules, has no tab.
- The five new files, their tests and small edits to the dock are commits of their own, and can be dropped together.
