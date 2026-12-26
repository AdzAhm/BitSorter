# BitSorter 6.3.0: long simulations and big circuits, much faster

It runs **in a browser**, at <https://adzahm.github.io/BitSorter/> with nothing to install, and **on Windows**, from the
zip below: one program, `BitSorter.exe`, with nothing to install either.

This release is about speed. Nothing on screen looks different, and every result and every wave is as it was.

---

## Faster
- **Long simulations run 4 to 8 times faster in the browser.** 100,000 clock cycles take about a quarter of a second of
  computing, where 6.2.0 took a second and a half. Circuits of the course's size were already quick, so they feel the same.
- **A finished long run holds a third to two thirds less memory.**
- **Importing a project runs its testbench once, not twice**, when the testbench ends with `$stop` or `$finish`.
- **Opening a very big circuit stops the page for less time.** The longest pause in opening about 4,000 gates went from
  about 3.4 seconds to 2.6, because the circuit is saved once as it opens, not twice.
- **Zooming and moving round a big circuit is lighter**, since the small map no longer draws itself again at every step.
  Zooming 1,000 gates took about two fifths less work.

These times are from the browser version, on one computer without a graphics card. We did not time the Windows download.

## Changed
- **If a circuit ever stops the page while it opens**, the next visit shows the start page and says why. It used to open
  whatever you had open before. The circuit is kept, in RECENT.

## Before you download
- **It keeps the work you did in the 6.0.0, 6.1.0 and 6.2.0 downloads.** Close the old one first, then run this
  `BitSorter.exe` in its place. If you still have 6.0.0, replace it: it has a security bug that 6.1.0 fixed.
- **Work saved in 6.3.0 opens in 6.2.0 too**, but 6.1.0 and older say it comes from a newer BitSorter. They copy it aside
  before they write, and find wire paths of their own.
- **It is not signed**, so Windows will probably warn that it does not recognise the publisher: "More info", then "Run
  anyway".
- Safari, phones and macOS have not been tried.
- **To check that your copy is the real one**, compare its SHA-256 with the two on its release page,
  <https://github.com/AdzAhm/BitSorter/releases/tag/v6.3.0>. In PowerShell: `Get-FileHash BitSorter-6.3.0-Windows.zip`

---

## How it is checked
- **About 4,400 automated tests**: the language, the engine, the document and the workbench's logic, and 401 that use the
  interface itself with a scripted mouse and keyboard.
- **The faster engine was held to the old one** on 7,400 generated designs, and on every sample, exercise and processor
  program: the same runs and the same waves.
- **The engine is held to Icarus Verilog** on every corpus testbench on GitHub, signal by signal.
