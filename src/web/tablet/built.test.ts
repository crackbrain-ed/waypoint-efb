// What tablet/built.mjs lets through of fonts: the page's typeface, whole, in both pages, and no other. And of wallpapers: their files, and no text of them in the script.
// Each case runs the guard itself on a small finished page of its own, laid out as the build lays it out.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { appendFileSync, cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const temp = mkdtempSync(join(tmpdir(), 'wp-built-'));
after(() => rmSync(temp, { recursive: true, force: true }));

const LINE = join(root, 'design-system/line/fonts');
const three = readdirSync(LINE).filter((f) => /\.(woff2|ttf|txt)$/.test(f));
/** The name a build gives a file: with eight signs of its content, a "-" and a "_" among them. */
const hashed = (file: string, sign = 'a') => file.replace(/(\.\w+)$/, `-${sign}b-c_d12$1`);
const face = (file: string, base: string) => {
  const [, family, weight] = /^(\w+)-([A-Za-z]+)-/.exec(file)!;
  return `@font-face{font-family:"${family.replace('Mono', ' Mono')}";font-weight:${{ Regular: 400, Bold: 700 }[weight]};src:url("${base}${file}")}`;
};

/** The scenes of the wallpapers and the drawings of the aircraft, and a script that asks for their files. */
const WALLPAPERS = join(root, 'design-system/wallpapers'), scenes = readdirSync(WALLPAPERS).filter((f) => f.endsWith('.svg'));
const AIRCRAFT = join(WALLPAPERS, 'aircraft'), drawings = readdirSync(AIRCRAFT).filter((f) => f.endsWith('.svg'));
const asks = JSON.stringify([...[...scenes, ...drawings].map((f) => `/tablet/assets/${hashed(f)}`), 'wl-in']);

/** Puts a file of the typeface's monospace sister beside it, with a face or without. */
const mono = (b: Built, page: Page, withFace: boolean) => {
  const file = hashed('B612Mono-Regular.ttf', 'z');
  cpSync(join(LINE, 'B612-Regular.ttf'), join(b[page], file));
  if (withFace) b.style(page, face(file, BASE[page]));
};

/** Where a case works: the two finished pages, and what to do with them. */
type Page = 'pc' | 'tablet';
const BASE = { pc: '/assets/', tablet: '/tablet/assets/' };
interface Built { pc: string; tablet: string; style(page: Page, css: string): void }
let made = 0;
/** Runs the guard on a finished page after `change`; what it says when it fails, or nothing. */
function guard(change: (built: Built) => void = () => {}) {
  const at = join(temp, String(++made)), web = join(at, 'src/web');
  const pc = join(web, 'dist/assets'), tablet = join(web, 'dist/tablet/assets');
  for (const folder of [pc, tablet, join(web, 'tablet')]) mkdirSync(folder, { recursive: true });
  for (const f of ['built.mjs', 'filler.js']) cpSync(join(root, 'src/web/tablet', f), join(web, 'tablet', f));
  cpSync(LINE, join(at, 'design-system/line/fonts'), { recursive: true });

  const page = join(web, 'dist/tablet/index.html');
  writeFileSync(join(web, 'dist/index.html'), '<!doctype html><link rel="stylesheet" href="/assets/index-1.css">');
  writeFileSync(join(pc, 'index-1.css'), '.wl-button{margin:0}');
  writeFileSync(page, '<!doctype html><html lang="en" data-tablet><script src="/tablet/assets/filler-1.js"></script><script defer src="/tablet/assets/helper-1.js"></script><script defer src="/tablet/assets/index-1.js"></script><link rel="stylesheet" href="/tablet/assets/index-1.css">');
  cpSync(join(root, 'src/web/tablet/filler.js'), join(tablet, 'filler-1.js'));
  writeFileSync(join(tablet, 'helper-1.js'), '');
  mkdirSync(join(at, 'design-system/wallpapers/aircraft'), { recursive: true });
  for (const f of drawings) { cpSync(join(AIRCRAFT, f), join(at, 'design-system/wallpapers/aircraft', f)); cpSync(join(AIRCRAFT, f), join(tablet, hashed(f))); }
  for (const f of scenes) { cpSync(join(WALLPAPERS, f), join(at, 'design-system/wallpapers', f)); cpSync(join(WALLPAPERS, f), join(tablet, hashed(f))); }
  writeFileSync(join(tablet, 'index-1.js'), asks);
  writeFileSync(join(tablet, 'index-1.css'), '');

  const built: Built = { pc, tablet, style: (of, css) => appendFileSync(join(of === 'pc' ? pc : tablet, 'index-1.css'), css) };
  for (const page of ['pc', 'tablet'] as const) for (const f of three) {
    cpSync(join(LINE, f), join(built[page], hashed(f, 'z')));
    if (f.endsWith('.ttf')) built.style(page, face(hashed(f, 'z'), BASE[page]));
  }
  change(built);
  const r = spawnSync(process.execPath, [join(web, 'tablet/built.mjs')], { encoding: 'utf8' });
  assert.equal(existsSync(page), r.status === 0, 'a page that is refused is taken away');
  return r.status === 0 ? '' : r.stderr;
}
const regular = hashed('B612-Regular.ttf', 'z');
const oneByte = (file: string) => { const b = readFileSync(file); b[b.length - 1] ^= 1; writeFileSync(file, b); };

/** Leaves a font file where it is and takes its face away. */
const withoutFaces = (b: Built, page: Page, keep: string[]) => writeFileSync(join(b[page], 'index-1.css'), keep.map((f) => face(hashed(f, 'z'), BASE[page])).join(''));

test('the pages as they are built pass: the typeface with its licence in each, and nothing else', () => {
  assert.deepEqual(three, ['B612-Bold.ttf', 'B612-Regular.ttf', 'OFL.txt']);
  assert.equal(guard(), '');
});

const refused: [string, (b: Built) => void, RegExp][] = [];
for (const [page, name] of [['pc', "the PC's page"], ['tablet', "the tablet's version"]] as const) {
  const whole = new RegExp(`the typeface in ${name}: its three files and no other`), faces = new RegExp(`each face of ${name} has the files of its own family`), asks = page === 'pc' ? /the page's styles ask for every font file/ : /the styles ask for every font file/;
  // In the tablet's version a style that asks for a file that is not there is found first.
  const missing = page === 'pc' ? whole : /the styles ask only for files of the tablet's version/;
  for (const gone of three) refused.push([`${name} without ${gone}`, (b) => rmSync(join(b[page], hashed(gone, 'z'))), gone === 'OFL.txt' ? whole : missing]);
  refused.push(
    [`${name} without any typeface`, (b) => { for (const f of three) rmSync(join(b[page], hashed(f, 'z'))); withoutFaces(b, page, []); }, whole],
    [`${name} with a font file twice`, (b) => cpSync(join(LINE, 'B612-Bold.ttf'), join(b[page], hashed('B612-Bold.ttf', 'y'))), whole],
    [`${name} with a monospace file and its face`, (b) => mono(b, page, true), whole], [`${name} with a monospace file alone`, (b) => mono(b, page, false), whole],
    [`${name} with a third font file`, (b) => cpSync(join(LINE, 'B612-Bold.ttf'), join(b[page], hashed('B612-Italic.ttf'))), whole],
    [`${name} with a WOFF2 of the typeface`, (b) => writeFileSync(join(b[page], hashed('B612-Regular.woff2')), 'wOF2'), whole],
    [`${name} with a second licence`, (b) => writeFileSync(join(b[page], hashed('OFL.txt', 'x')), 'Another licence'), whole],
    [`${name} with another licence in its place`, (b) => writeFileSync(join(b[page], hashed('OFL.txt', 'z')), 'Another licence'), /OFL-\S+ as it is in the repository/],
    [`${name} with one byte of a font changed`, (b) => oneByte(join(b[page], regular)), new RegExp(`${regular} as it is in the repository`)],
    [`${name} with a face of another family from another host`, (b) => b.style(page, '@font-face{font-family:"Example Sans";src:url("https://fonts.example/a.ttf")}'), page === 'pc' ? faces : missing],
    [`${name} with the typeface from another host`, (b) => b.style(page, `@font-face{font-family:B612;src:url(https://fonts.example${BASE[page]}${regular})}`), page === 'pc' ? faces : missing],
    [`${name} with another family's name on a file of the typeface`, (b) => b.style(page, `@font-face{font-family:Example;src:url(${BASE[page]}${regular})}`), faces],
    [`${name} with a monospace face on a file of the typeface`, (b) => b.style(page, `@font-face{font-family:"B612 Mono";src:url(${BASE[page]}${regular})}`), faces],
    [`${name} with a face from the PC's own fonts`, (b) => b.style(page, `@font-face{font-family:B612;src:local("B612"),url(${BASE[page]}${regular})}`), faces],
    [`${name} with a file no style asks for`, (b) => withoutFaces(b, page, ['B612-Regular.ttf']), asks],
  );
}
refused.push(
  ['scripts of more than 1.3 times what the tablet had before V1', (b) => writeFileSync(join(b.tablet, 'index-1.js'), asks.padEnd(Math.floor(1559234 * 1.3) + 1 - readFileSync(join(b.tablet, 'filler-1.js')).length)), /the tablet's scripts have 2027005 bytes, 1\.300 times/],
  ['the drawing of an aircraft in the script, with fewer letters', (b) => appendFileSync(join(b.tablet, 'index-1.js'), `const s='${readFileSync(join(AIRCRAFT, 'a320.svg'), 'utf8').trim().replace(/ xmlns="[^"]*"/, '').replace(/(\d) -/g, '$1-').replace(/viewBox="[^"]*"/, 'viewBox="-191.8 -81.5 383.6 130.3"')}';`), /no drawing of a320\.svg in the script/],
  ['the tablet\'s version without a drawing', (b) => rmSync(join(b.tablet, hashed('b77w.svg'))), /the drawings of the aircraft: every file once/],
  ['a drawing with one byte changed', (b) => oneByte(join(b.tablet, hashed('b77w.svg'))), /b77w\S+ as it is in the repository/],
  ['a drawing of more than 16 KB', (b) => { for (const f of [join(b.tablet, '../../../../../design-system/wallpapers/aircraft/a388.svg'), join(b.tablet, hashed('a388.svg'))]) appendFileSync(f, ' '.repeat(4000)); }, /a388\.svg has more than 16384 bytes/],
  ['the text of a scene in the script', (b) => appendFileSync(join(b.tablet, 'index-1.js'), `const s='${readFileSync(join(WALLPAPERS, scenes[3]), 'utf8').trim()}';`), new RegExp(`no text of ${scenes[3]} in the script`)],
  ['the tablet\'s version without a scene', (b) => rmSync(join(b.tablet, hashed(scenes[0]))), /the scenes of the wallpapers: every file once/],
  ['a scene with one byte changed', (b) => oneByte(join(b.tablet, hashed(scenes[1]))), new RegExp(`${hashed(scenes[1])} as it is in the repository`)],
  ['a script that asks for no file of a scene', (b) => writeFileSync(join(b.tablet, 'index-1.js'), ''), /the script asks for a20n-/],
  ['a script that asks for the drawings of the aircraft alone', (b) => writeFileSync(join(b.tablet, 'index-1.js'), JSON.stringify([...drawings.map((f) => `/tablet/assets/${hashed(f)}`), 'wl-in'])), /the script asks for above-the-clouds/],
  ['a script that draws its buttons without buttons.mjs', (b) => writeFileSync(join(b.tablet, 'index-1.js'), asks.replace('wl-in', '')), /every button is drawn through buttons\.mjs/],
  ['a font file outside the PC\'s assets', (b) => cpSync(join(LINE, 'B612-Bold.ttf'), join(b.pc, '../B612-Bold.ttf')), /the typeface in the PC's page: its three files and no other/],
  ['a font file outside the tablet\'s assets', (b) => cpSync(join(LINE, 'B612-Bold.ttf'), join(b.tablet, '../B612-Bold.ttf')), /every font file lies beside the styles/],
  ['a style from another host', (b) => b.style('pc', '@import url(https://fonts.example/b612.css);'), /the page's styles fetch no other style/],
);
for (const [name, change, says] of refused) test(`refused: ${name}`, () => { assert.match(guard(change), says); });
