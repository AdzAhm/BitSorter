// Makes the app: publishes App/Browser and puts the page round it in App/dist.
//   node App/build.mjs         the one to publish, compiled ahead of time (minutes)
//   node App/build.mjs --fast  the one to work with (interpreted, several times slower to run)
//   node App/build.mjs --native [win-x64 ...]  the download: one program for each system named, in App/dist-native,
//                              or with none named the one to work with, for this computer
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const app = dirname(fileURLToPath(import.meta.url)), assets = join(app, '../Assets'), native = process.argv.indexOf('--native');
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
mkdirSync(join(dist, 'fonts'), { recursive: true });

if (native < 0) {
  mkdirSync(join(dist, 'framework'));
  const built = join(out, 'wwwroot/_framework');
  for (const name of readdirSync(built)) if (!/\.(br|gz|map|pdb)$/.test(name)) cpSync(join(built, name), join(dist, 'framework', name));   // a host may refuse a folder named with _
}
cpSync(join(app, 'page', native < 0 ? 'wasm.js' : 'native.js'), join(dist, 'core.js'));
for (const name of ['main.js', 'draw.js', 'shell.js', 'files.js', 'style.css']) cpSync(join(app, 'page', name), join(dist, name));
cpSync(join(assets, 'Plugins/WebGL/codemirror.jspre'), join(dist, 'codemirror.js'));
for (const face of ['IBMPlexSans/IBMPlexSans-Regular.ttf', 'IBMPlexSans/IBMPlexSans-Bold.ttf', 'IBMPlexMono/IBMPlexMono-Regular.ttf'])
  cpSync(join(assets, 'Fonts', face), join(dist, 'fonts', face.split('/')[1]));
const licence = join(assets, 'Fonts/IBMPlexSans/OFL.txt');
if (existsSync(licence)) cpSync(licence, join(dist, 'fonts/OFL.txt'));
cpSync(join(assets, 'WebGLTemplates/BitSorter/TemplateData/favicon.ico'), join(dist, 'favicon.ico'));

// The loading screen is the Unity page's own, taken from its template.
const template = readFileSync(join(assets, 'WebGLTemplates/BitSorter/index.html'), 'utf8');
const between = (from, to, text = template) => {
  const a = text.indexOf(from), b = text.indexOf(to, a);
  if (a < 0 || b < 0) throw new Error(`The template has no ${from}`);
  return text.slice(a, b + to.length);
};
const style = between('<style>', '</style>'), mark = between('<svg width="0"', '</svg>');
const layer = between('<div id="bs-loading">', '<div id="unity-warning">').replace(/<\/div>\s*<div id="unity-warning">$/, '');
const script = between('<script>\n/* The loading layer', '</script>');
writeFileSync(join(dist, 'index.html'), readFileSync(join(app, 'page/index.html'), 'utf8')
  .replace('<!--style-->', () => style).replace('<!--mark-->', () => mark).replace('<!--layer-->', () => layer).replace('<!--script-->', () => script));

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
