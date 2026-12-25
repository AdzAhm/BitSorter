# BitSorter 6.1.0: your own machine code, a backup in one file, and a security fix

**If you have the 6.0.0 download, replace it with this one.** 6.0.0 has a security bug: a project made to do it
could draw over BitSorter's window, and make it ask an outside address for a picture, as you opened or ran it. No way was
found for one to run a program or read your save. It is fixed here, and the page now refuses every outside address as well.

It runs **in a browser**, at <https://adzahm.github.io/BitSorter/> with nothing to install, and **on Windows**, from the
zip below: one program, `BitSorter.exe`, with nothing to install either.

---

## New
- **Your own machine code on the RISC-V processors.** YOURS, on each processor's card and in its PROGRAM menu, opens a window
  to type, paste or open a program in, one instruction a line in hex or binary. Each word is read back as an instruction
  beside it, and the TRANSCRIPT lists the registers and memory the program left. There is no assembler.
- **A backup of all your work in one file.** FILE, BACK UP ALL MY WORK, and BRING BACK A BACKUP, which asks whether to add it
  to what is here or to replace everything.
- **Inputs are set beside the circuit.** Select an input and its value is there, with buttons to change it. ALL COMBINATIONS
  works with no column chosen first.
- **A new logo**, the sorted b.

## Better
- **Big circuits open much faster.** In our browser test, an adder of 4,000 gates opened in about 17 seconds where it took
  over two minutes.
- **The pipelined processor can be read.** Its stages stand in one row, no wire runs through a block, and the blocks' names
  stay readable with the whole processor on screen.
- **More room for the circuit on a laptop.** A selected part's settings are in the side panel, or in a card over the circuit,
  and no longer in a bar across the window.
- **A smoother first exercise**: CHECK works on the first press, with the goal still up.
- **The keyboard reaches the buttons.** Tab goes round the page's buttons and fields, and Enter or Space presses one. It does
  not reach the buttons drawn over the circuit.

## Fixed
- An edit made just before you close BitSorter is kept. It could be lost.
- In a browser, a save the browser refuses is said beside STEP and tried again. It went unnoticed.
- The dock's buttons no longer run off the edge of a squarer window.

## Gone
- **The DATA switch in SETTINGS.** It did nothing: BitSorter sends no data anywhere, and neither did 6.0.0.

## Before you download
- **It keeps the work you did in the 6.0.0 download.** Close 6.0.0 first, then run this `BitSorter.exe` in its place. It does
  not read 5.1's: 6.0.0's notes say how to move a circuit from there.
- **It is not signed**, so Windows will probably warn that it does not recognise the publisher: "More info", then "Run
  anyway".
- Safari, phones and macOS have not been tried.
- **To check that your copy is the real one**, compare its SHA-256 with the two on its release page,
  <https://github.com/AdzAhm/BitSorter/releases/tag/v6.1.0>. In PowerShell: `Get-FileHash BitSorter-6.1.0-Windows.zip`

---

## How it is checked
- **About 4,300 automated tests**: the language, the engine, the document and the workbench's logic, and 393 that use the
  interface itself with a scripted mouse and keyboard.
- **The engine is held to Icarus Verilog** on every corpus testbench on GitHub, signal by signal.
