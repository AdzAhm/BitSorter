# BitSorter 6.0.0: no Unity, a pipeline you can read, and a download in one file

6.0 is the same simulator with Unity taken out of it. It looks and works as 5.1 did, and runs on a small engine of its
own, in a browser and on Windows.

It runs **in a browser**, at <https://adzahm.github.io/BitSorter/> with nothing to install, and **on Windows**, from the
zip below: one program, `BitSorter.exe`, with nothing to install either.

---

## New
- **PIPELINE.** The five-stage RISC-V processor has a tab that draws its program as the textbook does: each instruction a
  row, each cycle a column, with what waits, what is dropped and what is handed on early. Click a cycle to go to it and
  read what happens in it.
- **A laptop's window has more room for the circuit**, and its smallest words are larger.
- **Bigger designs.** Drawing wires with nothing driving them, and finding a way for the wires of a large drawing, are
  both many times faster: a drawing of 4,000 parts is laid out in under a second where it took fourteen.
- **A hint no longer stands on your circuit.** The circuit moves up, or is drawn a little smaller, while a first-time hint
  is up.

## Fixed
- `$display` and `$monitor` print a space for an empty argument, as the standard says.

## Different from 5.1
- **The Windows download opens in a window of Edge or Chrome**, or in your usual browser, and stops when you close that
  window. It listens to your own computer alone and needs no internet. QUIT, the frame cap and vertical sync are gone:
  the browser does those.
- **BitSorter sends no data anywhere.** 5.1 reported which exercises were opened and solved; 6.0 reports nothing.

## Before you download
- **The Windows download does not bring over what you saved in 5.1 for Windows.** It starts a save of its own, in
  `%LOCALAPPDATA%\BitSorter App`, and leaves 5.1's alone. To move a circuit, open it in 5.1 and use FILE, EXPORT PROJECT,
  unzip what it saves, then FILE, IMPORT A PROJECT'S FOLDER in 6.0. In a browser, 5.1's circuits and progress are brought over by themselves the first time 6.0 opens.
- **It is not signed**, so Windows will probably warn that it does not recognise the publisher: "More info", then "Run
  anyway".
- It has been tried on Windows and Linux, in Chromium, which Chrome and Edge are built on, and in Firefox. Safari, phones
  and macOS have not been tried.
- **To check that your copy is the real one**, compare its SHA-256 with these. In PowerShell: `Get-FileHash BitSorter-6.0.0-Windows.zip`
  - `BitSorter-6.0.0-Windows.zip`: `50ab8729051a70d36ae78a91a3f4b212a829f12b2655cac2295507a76a92ca06`
  - `BitSorter.exe`: `d4e002ab931222bcafd96fcf909f743d604e7c436f28e729ae0d6625e128b185`

---

## How it is checked
- **About 4,300 automated tests**: the language, the engine, the document and the workbench's logic, and 369 that use the
  interface itself with a scripted mouse and keyboard.
- **The engine is held to Icarus Verilog** on every corpus testbench on GitHub, signal by signal.
