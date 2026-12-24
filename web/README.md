# BitSorter for the web

A first, small web version of BitSorter: one exercise, the half adder, drawn, run, read as waves and checked in
the browser. It has no Unity in it. The simulator is the same C# the Unity version uses, compiled to WebAssembly,
so both give the same answers.

| Folder | What it is |
| --- | --- |
| `engine/` | A thin C# layer over `Assets/Scripts` that the page can call. It holds no rules of its own. |
| `app/` | The page: TypeScript and SVG, with no framework. |
| `app/test/` | Tests that use the page as a student does, with the mouse, in a real browser. |

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org) 22 or later.

```
dotnet workload install wasm-tools     once
cd web/app
npm install                            once
npm run engine                         after changing any C#; takes a few minutes
npm start                              then open http://localhost:5173
```

## Test it

```
npx playwright install chromium        once
npm test
```

The circuit is kept in the browser's own storage. Nothing is sent anywhere.
