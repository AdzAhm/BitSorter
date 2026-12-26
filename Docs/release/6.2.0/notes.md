# BitSorter 6.2.0: a code editor that helps you write, and wires you can follow

It runs **in a browser**, at <https://adzahm.github.io/BitSorter/> with nothing to install, and **on Windows**, from the
zip below: one program, `BitSorter.exe`, with nothing to install either.

---

## New
- **Suggestions as you type SystemVerilog**: its words, whole blocks such as `always_ff`, and the names your own code
  declares. Tab or Enter takes one. Brackets close themselves, an `else` lines up under its `if`, and Ctrl+D selects the
  next match, to edit them all at once.
- **Wires you can follow.** Where BitSorter lays a circuit out itself -- an import, TIDY, or the drawing of your code -- wires
  no longer run through parts or on top of another signal's wire, and they cross far less, though they bend a little more
  often. We checked this on every sample and exercise answer. A circuit you drew and saved before looks as it did, and TIDY
  lays it out the new way. A drawing of code changes at once.
- **A time slider that shows where things happen.** It is a row of bars, taller where more signals change, and pointing at it
  shows the exact time you would go to.
- **Three new warnings.** Two always blocks that write the same signal, when one is an `always_ff`, `always_comb` or
  `always_latch`; an `always @(a)` that also reads a signal not in its list; and a clocked block with a signal in its list
  that has no edge, such as `@(posedge clk or rst)`. The design still runs, so code that was silent before may warn now.

## Better
- **Very big circuits open faster in the browser.** In our tests, an 800-bit adder of about 4,000 gates opened about
  three times as fast. Circuits of about 1,000 gates or fewer open about as fast as before.
- **The start page shows each sample's own circuit** on its card, the three processors aside, and EXERCISES has a mark for
  each one you solved. On a laptop RECENT lists 4 circuits, and OPEN A CIRCUIT has the rest.
- **PARTS shows each part's symbol** over its name, and RESTART, PLAY and STEP have a player's signs.
- **The circuit's zoom has - and + buttons** and shows the percent, and wires no longer run through it.
- **The code panel** no longer covers its own border and the side panels' arrows. Its find box, scrollbars and error marks
  match the rest of the page, and the line you are typing stays in sight when errors are listed under it.

## Fixed
- **A negative index counts as negative.** With a small signed `i` of -1, `m[i]` reads x and writes nothing. It used to read
  or overwrite a real word of the memory.
- **A join of one signal, `{a}`, is unsigned**, as the language says, even when `a` is signed. `{a} / {b}`, `{a} < {b}` and
  `{a} >>> 2` gave a wrong answer for a negative `a`.
- A double-click on a part right after the computer stood still for a moment opens its field and leaves it open. The field
  could open and shut again.

## Before you download
- **It keeps the work you did in the 6.0.0 and 6.1.0 downloads.** Close the old one first, then run this `BitSorter.exe` in
  its place. If you still have 6.0.0, replace it: it has a security bug that 6.1.0 fixed.
- **Work saved in 6.2.0 is best kept in 6.2.0.** If you open it in 6.1.0 or older, that version says the save comes from a
  newer BitSorter and copies it aside before it writes. The circuits open, but it forgets the new wire paths and finds its own.
- **It is not signed**, so Windows will probably warn that it does not recognise the publisher: "More info", then "Run
  anyway".
- Safari, phones and macOS have not been tried.
- **To check that your copy is the real one**, compare its SHA-256 with the two on its release page,
  <https://github.com/AdzAhm/BitSorter/releases/tag/v6.2.0>. In PowerShell: `Get-FileHash BitSorter-6.2.0-Windows.zip`

---

## How it is checked
- **About 4,400 automated tests**: the language, the engine, the document and the workbench's logic, and 399 that use the
  interface itself with a scripted mouse and keyboard.
- **The engine is held to Icarus Verilog** on every corpus testbench on GitHub, signal by signal.
