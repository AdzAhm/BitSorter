// The logo, drawn once: this writes every copy of it, so none is ever edited by hand. The app shows the page's (shell.js).
//   node App/logo/make.mjs     needs Playwright's Chromium, for the pictures
// The b is seven pieces in order, each larger than the last, round a face whose eyes are a 0 and a 1; the last stands up as the
// b's stem. An icon of 32 pixels or fewer has five pieces and no mouth, and one of 20 or fewer has eyes on whole pixels, which is
// what can be seen at those sizes. The name is Outfit Bold's letters (SIL Open Font License) as outlines: no font is sent for it.
import { createRequire } from 'node:module';
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url)), page = join(here, '../page');
const FACE = '#FFCB47', INK = '#17151F', TILE = '#1F1840', STEM = '#8E86F5';
const SEVEN = ['#FFB24D', '#FA984C', '#F27A5A', '#E4586F', '#C9559A', '#A85ACB', '#7F5CEB'], FIVE = ['#FFB24D', '#F58455', '#E4586F', '#C356A8', '#8A5BEA'];
const n = (v) => String(+v.toFixed(2)), at = (x, y) => n(x) + ' ' + n(y);

// An ellipse's arc as cubics, turned by `turn` degrees about 0, 0 and then moved: what every drawer of it can draw.
function arc(cx, cy, rx, ry, from, to, turn = 0, first = 'M') {
  const steps = Math.ceil(Math.abs(to - from) / 90), step = ((to - from) / steps) * Math.PI / 180, k = 4 / 3 * Math.tan(step / 4), t = turn * Math.PI / 180;
  const put = (x, y) => at(cx + x * Math.cos(t) - y * Math.sin(t), cy + x * Math.sin(t) + y * Math.cos(t));
  let a = from * Math.PI / 180, d = first + put(rx * Math.cos(a), ry * Math.sin(a));
  for (let i = 0; i < steps; i++, a += step) {
    const b = a + step, [ca, sa, cb, sb] = [Math.cos(a), Math.sin(a), Math.cos(b), Math.sin(b)];
    d += 'C' + put(rx * (ca - k * sa), ry * (sa + k * ca)) + ' ' + put(rx * (cb + k * sb), ry * (sb - k * cb)) + ' ' + put(rx * cb, ry * sb);
  }
  return d;
}
const box = (x, y, w, h, r) => arc(x + w - r, y + r, r, r, -90, 0) + arc(x + w - r, y + h - r, r, r, 0, 90, 0, 'L') + arc(x + r, y + h - r, r, r, 90, 180, 0, 'L')
  + arc(x + r, y + r, r, r, 180, 270, 0, 'L') + 'Z';

// Each shape: its path, the colour it is filled with, and the colour and width of its line. On a square of 128.
function mark(size = 512) {
  const small = size <= 32, dot = 128 / size, whole = (v) => Math.round(v / dot) * dot;
  const cx = 69, cy = 78, colours = small ? FIVE : SEVEN, last = colours.length - 1, shapes = [[box(0, 0, 128, 128, 29), TILE]];
  shapes.push([arc(cx, cy, small ? 23.5 : 22.5, small ? 23.5 : 22.5, 0, 360) + 'Z', FACE]);
  const gap = small ? 9 : 8.5, inner = small ? 27.5 : 28, share = colours.map((_, i) => 1 + i * .11), all = share.reduce((a, b) => a + b);
  let from = -122;
  colours.forEach((colour, i) => {
    const span = share[i] / all * 302, a = from + gap / 2, b = from + span - gap / 2, outer = 35.5 + i * 8.5 / last;
    shapes.push([arc(cx, cy, inner, inner, a + 1, b - 1) + arc(cx, cy, outer, outer, b, a, 0, 'L') + 'Z', colour, colour, 3]);
    from += span;
  });
  shapes.push([box(cx - 45.5, 13, 19, 64, 3), STEM]);
  // the face, its head a little to one side
  const t = -6 * Math.PI / 180, put = (x, y) => at(cx + x * Math.cos(t) - y * Math.sin(t), cy + x * Math.sin(t) + y * Math.cos(t));
  const eye = (x, y, rx, ry) => { const [px, py] = put(x, y).split(' ').map(Number); return arc(px, py, rx, ry, 0, 360, -6) + 'Z'; };
  if (size <= 20) for (const x of [-9.5, 12]) shapes.push([box(whole(cx + x - dot / 2), whole(cy - 12), dot, 3 * dot, 0), INK]);
  else if (small) shapes.push([eye(-8.5, 0, 5.6, 9.5), null, INK, 6], ['M' + put(10.5, -10) + 'L' + put(10.5, 10), null, INK, 7.5]);
  else shapes.push([eye(-8, -5, 4.3, 6.4), null, INK, 3.9], ['M' + put(8, -11) + 'L' + put(8, 1), null, INK, 4.6],
    ['M' + put(-8.5, 9.5) + 'Q' + put(0, 17.5) + ' ' + put(8.5, 9.5), null, INK, 3.8]);
  return shapes;
}

const NAME = 'M188 0V-122H354Q400 -122 426 -149Q452 -176 452 -215Q452 -242 440 -263Q428 -284 406 -296Q385 -308 354 -308H188V-427H341Q380 -427 404 -446Q428 -466 428 -506Q428 -545 404 -564Q380 -584 341 -584H188V-706H371Q439 -706 486 -681Q534 -656 559 -614Q584 -572 584 -521Q584 -456 542 -411Q500 -366 418 -349L422 -402Q511 -385 560 -333Q608 -281 608 -205Q608 -147 580 -100Q551 -54 498 -27Q444 0 369 0ZM68 0V-706H223V0ZM680 0V-486H833V0ZM757 -553Q721 -553 698 -578Q674 -602 674 -637Q674 -673 698 -697Q721 -721 757 -721Q793 -721 816 -697Q839 -673 839 -637Q839 -602 816 -578Q793 -553 757 -553ZM995 0V-687H1148V0ZM885 -356V-486H1258V-356ZM1536 11Q1449 11 1386 -18Q1324 -46 1272 -104L1374 -205Q1408 -166 1450 -144Q1491 -123 1546 -123Q1596 -123 1624 -141Q1651 -159 1651 -191Q1651 -220 1633 -238Q1615 -256 1586 -269Q1556 -282 1520 -294Q1485 -306 1450 -322Q1415 -337 1386 -360Q1356 -384 1338 -420Q1320 -455 1320 -509Q1320 -574 1352 -621Q1383 -668 1439 -692Q1495 -717 1568 -717Q1642 -717 1704 -691Q1765 -665 1805 -620L1703 -519Q1671 -552 1638 -568Q1606 -584 1565 -584Q1524 -584 1500 -568Q1476 -553 1476 -524Q1476 -497 1494 -480Q1512 -464 1542 -452Q1571 -440 1606 -428Q1642 -416 1677 -400Q1712 -384 1742 -360Q1771 -335 1789 -298Q1807 -260 1807 -205Q1807 -104 1735 -46Q1663 11 1536 11ZM2109 11Q2034 11 1974 -22Q1913 -56 1878 -114Q1843 -172 1843 -244Q1843 -316 1878 -373Q1913 -430 1973 -464Q2033 -497 2109 -497Q2185 -497 2245 -464Q2305 -431 2340 -374Q2375 -316 2375 -244Q2375 -172 2340 -114Q2305 -56 2245 -22Q2185 11 2109 11ZM2109 -128Q2142 -128 2167 -142Q2192 -157 2206 -184Q2219 -210 2219 -244Q2219 -278 2205 -304Q2191 -329 2166 -344Q2142 -358 2109 -358Q2077 -358 2052 -344Q2027 -329 2013 -303Q1999 -277 1999 -243Q1999 -210 2013 -184Q2027 -157 2052 -142Q2077 -128 2109 -128ZM2436 0V-486H2589V0ZM2589 -267 2525 -317Q2544 -402 2589 -449Q2634 -496 2714 -496Q2749 -496 2776 -486Q2802 -475 2822 -453L2731 -338Q2721 -349 2706 -355Q2691 -361 2672 -361Q2634 -361 2612 -338Q2589 -314 2589 -267ZM2922 0V-687H3075V0ZM2812 -356V-486H3185V-356ZM3467 11Q3388 11 3326 -22Q3265 -54 3230 -112Q3195 -170 3195 -243Q3195 -316 3230 -374Q3264 -431 3323 -464Q3382 -497 3456 -497Q3528 -497 3583 -466Q3638 -435 3670 -380Q3701 -325 3701 -254Q3701 -241 3700 -226Q3698 -212 3694 -193L3275 -192V-297L3629 -298L3563 -254Q3562 -296 3550 -324Q3538 -351 3514 -366Q3491 -380 3457 -380Q3421 -380 3394 -364Q3368 -347 3354 -317Q3339 -287 3339 -244Q3339 -201 3354 -170Q3370 -140 3398 -124Q3427 -107 3466 -107Q3502 -107 3531 -120Q3560 -132 3582 -157L3666 -73Q3630 -31 3579 -10Q3528 11 3467 11ZM3760 0V-486H3913V0ZM3913 -267 3849 -317Q3868 -402 3913 -449Q3958 -496 4038 -496Q4073 -496 4100 -486Q4126 -475 4146 -453L4055 -338Q4045 -349 4030 -355Q4015 -361 3996 -361Q3958 -361 3936 -338Q3913 -314 3913 -267Z', NAMEBOX = [68, -721, 4078, 732];   // its box: left, top, width, height
const paths = (shapes) => shapes.map(([d, fill, line, width]) => `<path d="${d}" fill="${fill || 'none'}"${line ? ` stroke="${line}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round"` : ''}/>`).join('');
const svg = (size) => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128"${size ? ` width="${size}" height="${size}"` : ''}>${paths(mark(size))}</svg>`;
const between = (file, start, end, text) => {
  const was = readFileSync(file, 'utf8'), a = was.indexOf(start), b = was.indexOf(end, a);
  if (a < 0 || b < 0) throw new Error(`${file} has no ${start}`);
  writeFileSync(file, was.slice(0, a + start.length) + text + was.slice(b));
};

writeFileSync(join(page, 'icon.svg'), svg() + '\n');
between(join(page, 'index.html'), '<symbol id="bs-b" viewBox="0 0 128 128">', '</symbol>', paths(mark()));
between(join(page, 'index.html'), `<symbol id="bs-wm" viewBox="${NAMEBOX.join(' ')}">`, '</symbol>', `<path d="${NAME}"/>`);
const { chromium } = createRequire('/')('playwright'), browser = await chromium.launch(), sheet = await browser.newPage();
const png = async (size) => {
  await sheet.setViewportSize({ width: size, height: size });
  await sheet.setContent(`<!DOCTYPE html><style>*{margin:0}svg{display:block}</style>${svg(size)}`);
  return sheet.screenshot({ omitBackground: true });
};
writeFileSync(join(page, 'icon.png'), await png(512));
const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256], pictures = [];
for (const size of sizes) pictures.push(await png(size));
await browser.close();
const head = Buffer.alloc(6 + 16 * sizes.length);
head.writeUInt16LE(1, 2);
head.writeUInt16LE(sizes.length, 4);
let offset = head.length;
sizes.forEach((size, i) => {
  const o = 6 + 16 * i;
  head[o] = head[o + 1] = size & 255;   // 256 is written 0
  head.writeUInt16LE(1, o + 4);
  head.writeUInt16LE(32, o + 6);
  head.writeUInt32LE(pictures[i].length, o + 8);
  head.writeUInt32LE(offset, o + 12);
  offset += pictures[i].length;
});
writeFileSync(join(page, 'favicon.ico'), Buffer.concat([head, ...pictures]));
