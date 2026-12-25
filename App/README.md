# The app

BitSorter as a student runs it: the view, `Source/View`, on a small engine of our own, drawn in a page. Until 5.1 the view ran on
Unity, and it is still written against `UnityEngine`; that name is `Engine/` here.

- `Engine/`: the Unity types the view uses, written for this. No code of Unity's.
- `View/`: builds the view against it. `AppScene.cs` makes the scene, and `PageCalls.cs` is what the view asks of the page.
- `Browser/`: the program the page starts. `page/`: the page. `draw.js` draws the circuit and the waves (WebGL 2), `shell.js` the
  panels and the text (HTML), `keys.js` the keyboard round them, `files.js` keeps the save (IndexedDB) and handles imports and exports.
  `unity.js` brings over, once, the save and settings of the Unity version on the same site, and leaves them there.
- `logo/`: `make.mjs` draws the logo and writes every copy of it, the icons included.
  **The page reaches its own files and no other site** (the Content-Security-Policy at the top of `index.html`), whatever an opened file
  gets it to draw. A picture, font, script or request from anywhere else needs that line changed, or the browser refuses it with an
  error in its console. `build.mjs` puts the hashes of the scripts written in the page into it, so they may be edited freely.
- `Native/`: the download, a program on the student's own computer behind the same page (`.10x/adrs/002-*`). `Program.cs` runs the
  engine and opens the window, `Server.cs` serves the page to this computer alone, and `Link.cs` is the socket between the two.
- `View.Tests/`: the interface's own tests, on the download's program and a browser with no window.
- `Tests/`: `Smoke.cs` runs the app with no page. `page.mjs` uses it in Chromium as a student would.

## Building
Needs the .NET 10 SDK with the `wasm-tools` workload, and Node.

    node App/build.mjs --fast   # to work with: seconds, but slow to run
    node App/build.mjs          # to publish: about two minutes
    node App/build.mjs --page   # only the page's own files again
    node App/build.mjs --native                       # the download, to work with here
    node App/build.mjs --native win-x64 linux-x64     # the download to give out: a file for each, in App/dist-native

`App/dist` is then the whole site, for any server of static files.

## Checking
    dotnet run --project App/Tests
    node App/build.mjs --native && dotnet test App/View.Tests
    node App/Tests/page.mjs http://localhost:8102/      # with App/dist served there
    node App/Tests/page.mjs App/Native/bin/Release/net10.0/BitSorter    # the same, on the download

## The download
One file of about 20 MB, with .NET in it: nothing to install. It opens in a window of Edge or Chrome with no tabs, or in the usual
browser, and stops when that window closes. Its save is `BitSorter App/progress.json` in the user's local application data, never the
Unity version's. Loading the page again starts the program again. `--no-window` prints the address and opens nothing, `--folder` keeps
the save elsewhere, and `--slow 50` says where every frame longer than 50 ms went.

It has run on Linux and Windows, never on macOS, and it is not signed, so Windows warns before the first run.

## Slow frames
What a student does during a slow frame is read a press at a time, each where it was made (`Engine/Input.cs`), and a double-click is
one however slow the frames between its two presses.

## Not the same as 5.1, the Unity version
- The page fills its window: there is no frame or footer round it, so the circuit gets that room.
- Text is the browser's own, so it is sharp at any screen's density. Its sizes are the Unity version's, but for a laptop's window.
- **In a laptop's window** (`Screen.UnitScale`) words stop shrinking with it: the smallest is about 11 pixels at 1366 by 657, where
  it was 8. The window then holds fewer units, and under 900 tall the workbench lays itself out for that
  (`WorkbenchPanel.Short.cs`, `ShellLayout.IsShort`): the time slider stands beside STEP, in one row; what the run is doing takes the
  place of the circuit's description in the header; the dock's tabs stand closer and the dock is a little shorter; a hint takes less room; and the keyboard map scrolls. A window of 1080 units is as it was, but that a
  fitted circuit keeps clear of TIDY and CODE in every window, and the dock's tabs and tools stand closer in one too narrow for them.
- **Tab, Enter and Space** go round the buttons and fields and press them (`page/keys.js`), a button lights under the pointer, and a
  screen reader is told each one's name. The buttons drawn over the circuit are not reached this way yet.
- The header's name of what is open lists the samples; S still steps to the next. A new, empty circuit says how to begin.
- The browser keeps F5, F11, F12, Ctrl+R, T, W, N and L, and Ctrl with +, - or 0.
- Nothing is ever reported, and Settings has no switch for it.
