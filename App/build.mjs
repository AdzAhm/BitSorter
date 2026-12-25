// Makes the app: publishes App/Browser and puts the page round it in App/dist.
//   node App/build.mjs         the one to publish, compiled ahead of time (minutes)
//   node App/build.mjs --fast  the one to work with (interpreted, several times slower to run)
//   node App/build.mjs --native [win-x64 ...]  the download: one program for each system named, in App/dist-native,
//                              or with none named the one to work with, for this computer
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const app = dirname(fileURLToPath(import.meta.url)), native = process.argv.indexOf('--native');
const dist = native < 0 ? join(app, 'dist') : join(app, 'Native/obj/page');
const fast = process.argv.includes('--fast'), out = join(app, 'Browser/bin', fast ? 'fast' : 'whole');

if (native < 0 && !process.argv.includes('--page')) {
  // One kind of build keeps what the other compiled and links nothing again, so a change of kind starts afresh.
  const was = join(app, 'Browser/obj/kind'), kind = fast ? 'fast' : 'whole';
  if (!existsSync(was) || readFileSync(was, 'utf8') !== kind) rmSync(join(app, 'Browser/obj'), { recursive: true, force: true });
  mkdirSync(join(app, 'Browser/obj'), { recursive: true });
  writeFileSync(was, kind);
  rmSync(out, { recursive: true, force: true });
  execFileSync('dotnet', ['publish', join(app, 'Browser'), '-c', 'Release', '-o', out, '-v', 'q', '--nologo', `-p:Aot=${!fast}`], { stdio: 'inherit' });
}
rmSync(dist, { recursive: true, force: true });
mkdirSync(dist, { recursive: true });

if (native < 0) {
  mkdirSync(join(dist, 'framework'));
  const built = join(out, 'wwwroot/_framework');
  for (const name of readdirSync(built)) if (!/\.(br|gz|map|pdb)$/.test(name)) cpSync(join(built, name), join(dist, 'framework', name));   // a host may refuse a folder named with _
}
cpSync(join(app, 'page', native < 0 ? 'wasm.js' : 'native.js'), join(dist, 'core.js'));
for (const name of ['index.html', 'main.js', 'draw.js', 'shell.js', 'keys.js', 'files.js', 'unity.js', 'codemirror.js', 'style.css', 'favicon.ico', 'fonts']) cpSync(join(app, 'page', name), join(dist, name), { recursive: true });
if (native < 0) cpSync(join(app, 'page/preview.png'), join(dist, 'preview.png'));   // what a link to the site shows

if (native >= 0) {
  const systems = process.argv.slice(native + 1).filter((a) => /^\w+-\w+$/.test(a)), project = join(app, 'Native');
  const run = (...a) => execFileSync('dotnet', [...a, '-c', 'Release', '-v', 'q', '--nologo'], { stdio: 'inherit' });
  if (!systems.length) run('build', project);
  for (const system of systems) {
    const into = join(app, 'dist-native', system);
    rmSync(into, { recursive: true, force: true });
    run('publish', project, '-r', system, '-o', into);
    for (const name of readdirSync(into)) if (name.endsWith('.pdb')) rmSync(join(into, name));
  }
}
