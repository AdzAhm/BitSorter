// Builds the web version into dist/. `engine` compiles the C# simulator (slow: it is compiled ahead of time), `serve`
// serves dist/ on this computer, and with no word the page is built round the engine already compiled.
import { execFileSync } from "node:child_process";
import { createServer } from "node:http";
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync } from "node:fs";
import { extname, join, normalize } from "node:path";
import { fileURLToPath } from "node:url";
import * as esbuild from "esbuild";

const here = fileURLToPath(new URL(".", import.meta.url));
const engine = join(here, "../engine");
const published = join(engine, "bin/web");
const dist = join(here, "dist");
const exercises = join(here, "../../Assets/Resources/Exercises");

function buildEngine() {
  rmSync(published, { recursive: true, force: true });
  execFileSync("dotnet", ["publish", engine, "-c", "Release", "-o", published, "--nologo", "-v", "quiet"], { stdio: "inherit" });
}

async function buildPage() {
  if (!existsSync(join(published, "wwwroot/_framework/dotnet.js"))) buildEngine();
  rmSync(dist, { recursive: true, force: true });
  mkdirSync(join(dist, "exercises"), { recursive: true });
  await esbuild.build({
    entryPoints: [join(here, "src/main.ts"), join(here, "src/style.css")],
    outdir: dist,
    bundle: true,
    format: "esm",
    target: "es2022",
    minify: true,
    sourcemap: true,
    external: ["./_framework/*"],
    loader: { ".woff2": "file", ".woff": "empty" },
    assetNames: "fonts/[name]-[hash]",
  });
  cpSync(join(here, "public"), dist, { recursive: true });
  cpSync(join(published, "wwwroot/_framework"), join(dist, "_framework"), { recursive: true });
  cpSync(join(exercises, "half-adder.json"), join(dist, "exercises/half-adder.json"));
}

function serve(port) {
  const types = { ".html": "text/html; charset=utf-8", ".js": "text/javascript", ".css": "text/css", ".json": "application/json", ".wasm": "application/wasm", ".woff2": "font/woff2", ".svg": "image/svg+xml" };
  createServer((request, response) => {
    const path = normalize(decodeURIComponent(new URL(request.url, "http://localhost").pathname));
    const file = join(dist, path.endsWith("/") ? path + "index.html" : path);
    if (!file.startsWith(dist) || !existsSync(file)) {
      response.writeHead(404).end();
      return;
    }
    const packed = request.headers["accept-encoding"]?.includes("br") && existsSync(file + ".br");
    response.writeHead(200, { "content-type": types[extname(file)] ?? "application/octet-stream", ...(packed && { "content-encoding": "br" }) });
    response.end(readFileSync(packed ? file + ".br" : file));
  }).listen(port, "127.0.0.1", () => console.log(`BitSorter is at http://localhost:${port}`));
}

const what = process.argv[2];
if (what === "engine") buildEngine();
else if (what === "serve") serve(Number(process.env.PORT ?? 5173));
else await buildPage();
