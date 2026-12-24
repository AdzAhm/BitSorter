# BitSorter without Unity

The workbench of `Assets/Scripts/View`, compiled as it stands and run in a page with no Unity in it.

- `Engine/`: the Unity types the view uses, written for this. No code of Unity's.
- `View/`: builds the view's own scripts against it. `PageCalls.cs` is what they ask of the page.
- `Browser/`: the program the page starts. `page/`: the page. `draw.js` draws the circuit and the waves (WebGL 2), `shell.js` the
  panels and the text (HTML), `files.js` keeps the save (IndexedDB) and handles imports and exports.
- `Tests/`: `Smoke.cs` runs the app with no page. `page.mjs` uses it in Chromium as a student would.

## Building
Needs the .NET 10 SDK with the `wasm-tools` workload, and Node.

    node App/build.mjs --fast   # to work with: seconds, but slow to run
    node App/build.mjs          # to publish: about two minutes
    node App/build.mjs --page   # only the page's own files again

`App/dist` is then the whole site, for any server of static files.

## Checking
    dotnet run --project App/Tests -- Assets
    node App/Tests/page.mjs http://localhost:8102/      # with App/dist served there

## Not the same as the Unity version
- The page fills its window: there is no frame or footer round it, so the circuit gets that room.
- Text is the browser's own, so it is sharp at any screen's density. Its sizes are the Unity version's.
- The browser keeps F5, F11, F12, Ctrl+R, T, W, N and L, and Ctrl with +, - or 0.
- Nothing is ever reported: the DATA switch in Settings is off and stays off.
