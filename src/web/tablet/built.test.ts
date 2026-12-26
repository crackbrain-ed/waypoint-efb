// What tablet/built.mjs lets through of fonts: today's typeface in the tablet's version, and Line's in both, whole or not at all.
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

const TODAY = join(root, 'design-system/fonts'), LINE = join(root, 'design-system/line/fonts');
const fontFiles = (folder: string) => readdirSync(folder).filter((f) => /\.(woff2|ttf|txt)$/.test(f));
/** The name a build gives a file: with eight signs of its content, a "-" and a "_" among them. Two licences get two names. */
const hashed = (file: string, sign = 'a') => file.replace(/(\.\w+)$/, `-${sign}b-c_d12$1`);
const face = (file: string, base: string) => {
  const [, family, weight] = /^(\w+)-([A-Za-z]+)-/.exec(file)!;
  return `@font-face{font-family:"${family.replace('Mono', ' Mono')}";font-weight:${{ Regular: 400, Medium: 500, SemiBold: 600, Bold: 700 }[weight]};src:url("${base}${file}")}`;
};

/** Puts a file of the typeface's old monospace sister beside Line's, with a face or without. */
const mono = (b: Built, page: 'today' | 'tablet', withFace: boolean) => {
  const file = hashed('B612Mono-Regular.ttf', 'z');
  b.line(page);
  cpSync(join(LINE, 'B612-Regular.ttf'), join(b[page], file));
  if (withFace) b.style(page, face(file, page === 'today' ? '/assets/' : '/tablet/assets/'));
};

/** Where a case works: the two finished pages, and what to do with them. */
interface Built { today: string; tablet: string; line(page: 'today' | 'tablet', files?: string[], faces?: string[]): void; style(page: 'today' | 'tablet', css: string): void }
let made = 0;
/** Runs the guard on a finished page after `change`; what it says when it fails, or nothing. */
function guard(change: (built: Built) => void = () => {}) {
  const at = join(temp, String(++made)), web = join(at, 'src/web');
  const today = join(web, 'dist/assets'), tablet = join(web, 'dist/tablet/assets');
  for (const folder of [today, tablet, join(web, 'tablet')]) mkdirSync(folder, { recursive: true });
  for (const f of ['built.mjs', 'filler.js']) cpSync(join(root, 'src/web/tablet', f), join(web, 'tablet', f));
  cpSync(TODAY, join(at, 'design-system/fonts'), { recursive: true });
  cpSync(LINE, join(at, 'design-system/line/fonts'), { recursive: true });

  const page = join(web, 'dist/tablet/index.html');
  writeFileSync(join(web, 'dist/index.html'), '<!doctype html><link rel="stylesheet" href="/assets/index-1.css">');
  writeFileSync(join(today, 'index-1.css'), '.wp-button{margin:0}');
  writeFileSync(page, '<!doctype html><html lang="en" data-tablet data-density="touch"><script src="/tablet/assets/filler-1.js"></script><script defer src="/tablet/assets/helper-1.js"></script><script defer src="/tablet/assets/index-1.js"></script><link rel="stylesheet" href="/tablet/assets/index-1.css">');
  cpSync(join(root, 'src/web/tablet/filler.js'), join(tablet, 'filler-1.js'));
  for (const f of ['helper-1.js', 'index-1.js']) writeFileSync(join(tablet, f), '');
  for (const f of fontFiles(TODAY)) cpSync(join(TODAY, f), join(tablet, hashed(f)));
  writeFileSync(join(tablet, 'index-1.css'), fontFiles(TODAY).filter((f) => f !== 'OFL.txt').map((f) => face(hashed(f), '/tablet/assets/')).join(''));

  const built: Built = {
    today, tablet,
    style: (of, css) => appendFileSync(join(of === 'today' ? today : tablet, 'index-1.css'), css),
    line(of, files = fontFiles(LINE), faces = files.filter((f) => f.endsWith('.ttf'))) {
      for (const f of files) cpSync(join(LINE, f), join(of === 'today' ? today : tablet, hashed(f, 'z')));
      this.style(of, faces.map((f) => face(hashed(f, 'z'), of === 'today' ? '/assets/' : '/tablet/assets/')).join(''));
    },
  };
  change(built);
  const r = spawnSync(process.execPath, [join(web, 'tablet/built.mjs')], { encoding: 'utf8' });
  assert.equal(existsSync(page), r.status === 0, 'a page that is refused is taken away');
  return r.status === 0 ? '' : r.stderr;
}
const regular = hashed('B612-Regular.ttf', 'z');
const oneByte = (file: string) => { const b = readFileSync(file); b[b.length - 1] ^= 1; writeFileSync(file, b); };

test('the pages as they are built now pass: no font in the PC\'s page, today\'s alone in the tablet\'s version', () => {
  assert.equal(guard(), '');
});

test('Line\'s typeface passes whole, in either page and in both', () => {
  assert.equal(guard((b) => b.line('today')), '');
  assert.equal(guard((b) => b.line('tablet')), '');
  assert.equal(guard((b) => { b.line('today'); b.line('tablet'); }), '');
});

const three = fontFiles(LINE);
const refused: [string, (b: Built) => void, RegExp][] = [];
for (const [page, name] of [['today', 'today\'s version'], ['tablet', 'the tablet\'s version']] as const) {
  const part = new RegExp(`Line's typeface in ${name}: all three or none`);
  for (const gone of three) refused.push([`${name} without ${gone}`, (b) => b.line(page, three.filter((f) => f !== gone)), part]);
  refused.push([`${name} with a font file twice`, (b) => { b.line(page); cpSync(join(LINE, 'B612-Bold.ttf'), join(b[page], hashed('B612-Bold.ttf', 'y'))); }, part]);
  for (const withFace of [true, false]) refused.push([`${name} with a monospace file ${withFace ? 'and its face' : 'alone'}`, (b) => mono(b, page, withFace), page === 'today' ? part : /the font files and their licence/]);
  refused.push([`${name} with one byte of a font changed`, (b) => { b.line(page); oneByte(join(b[page], regular)); }, new RegExp(`${regular} as it is in the repository`)]);
  refused.push([`${name} with a face of another family`, (b) => { b.line(page); b.style(page, '@font-face{font-family:"Example Sans";src:url("https://fonts.example/a.ttf")}'); }, page === 'today' ? /each face of today's version has the files of Line's typeface/ : /the styles ask only for files of the tablet's version/]);
  const base = page === 'today' ? '/assets/' : '/tablet/assets/', faces = page === 'today' ? /each face of today's version has the files of Line's typeface/ : /each face of the tablet's version has the files of its own family/;
  refused.push([`${name} with another family's name on a file of Line`, (b) => { b.line(page); b.style(page, `@font-face{font-family:Example;src:url(${base}${regular})}`); }, faces]);
  refused.push([`${name} with a monospace face on a file of Line`, (b) => { b.line(page); b.style(page, `@font-face{font-family:"B612 Mono";src:url(${base}${regular})}`); }, faces]);
  refused.push([`${name} with a face from the PC's own fonts`, (b) => { b.line(page); b.style(page, `@font-face{font-family:B612;src:local("B612"),url(${base}${regular})}`); }, faces]);
}
refused.push(
  ['a script of more than 1.55 times what the tablet had before V1', (b) => { writeFileSync(join(b.tablet, 'index-1.js'), ' '.repeat(1559234 * 1.55 + 1)); }, /the tablet's script has 2416813 bytes, 1\.550 times/],
  ['a third font file in the PC\'s page', (b) => { b.line('today'); cpSync(join(LINE, 'B612-Bold.ttf'), join(b.today, hashed('B612-Italic.ttf'))); }, /Line's typeface in today's version: all three or none/],
  ['a third font file in the tablet\'s version', (b) => { b.line('tablet'); cpSync(join(LINE, 'B612-Bold.ttf'), join(b.tablet, hashed('B612-Italic.ttf'))); }, /the font files and their licence/],
  ['a WOFF2 of Line\'s typeface in the PC\'s page', (b) => { b.line('today'); writeFileSync(join(b.today, hashed('B612-Regular.woff2')), 'wOF2'); }, /Line's typeface in today's version: all three or none/],
  ['a WOFF2 of Line\'s typeface in the tablet\'s version', (b) => { b.line('tablet'); writeFileSync(join(b.tablet, hashed('B612-Regular.woff2')), 'wOF2'); }, /the font files and their licence/],
  ['a second licence in the PC\'s page', (b) => { b.line('today'); cpSync(join(TODAY, 'OFL.txt'), join(b.today, hashed('OFL.txt'))); }, /Line's typeface in today's version: all three or none/],
  ['a third licence in the tablet\'s version', (b) => { b.line('tablet'); writeFileSync(join(b.tablet, hashed('OFL.txt', 'x')), 'Another licence'); }, /the font files and their licence/],
  ['the licence of today\'s font beside Line\'s fonts', (b) => { b.line('today', three.filter((f) => f !== 'OFL.txt')); cpSync(join(TODAY, 'OFL.txt'), join(b.today, hashed('OFL.txt'))); }, /OFL-\S+ as it is in the repository/],
  ['a font file outside the PC\'s assets', (b) => { b.line('today'); cpSync(join(LINE, 'B612-Bold.ttf'), join(b.today, '../B612-Bold.ttf')); }, /Line's typeface in today's version: all three or none/],
  ['a font file outside the tablet\'s assets', (b) => { cpSync(join(LINE, 'B612-Bold.ttf'), join(b.tablet, '../B612-Bold.ttf')); }, /every font file lies beside the styles/],
  ['a font of Line from another host', (b) => { b.line('today'); b.style('today', `@font-face{font-family:B612;src:url(https://fonts.example/assets/${regular})}`); }, /each face of today's version has the files of Line's typeface/],
  ['a style from another host', (b) => { b.line('today'); b.style('today', '@import url(https://fonts.example/b612.css);'); }, /today's styles fetch no other style/],
  ['a face without a file in the PC\'s page', (b) => { b.style('today', `@font-face{font-family:B612;src:url(/assets/${regular})}`); }, /each face of today's version has the files of Line's typeface/],
  ['a file of Line no style of the PC\'s page asks for', (b) => { b.line('today', three, ['B612-Regular.ttf']); }, /today's styles ask for every font file/],
  ['a file of Line no style of the tablet asks for', (b) => { b.line('tablet', three, []); }, /the styles ask for every font file/],
  ['today\'s font in the PC\'s page', (b) => { cpSync(join(TODAY, 'Geist-Regular.woff2'), join(b.today, hashed('Geist-Regular.woff2'))); }, /Line's typeface in today's version: all three or none/],
  ['the tablet\'s version without a file of today\'s font', (b) => { rmSync(join(b.tablet, hashed('Geist-Medium.ttf'))); }, /the styles ask only for files of the tablet's version/],
  ['the tablet\'s version without the licence of today\'s font', (b) => { b.line('tablet'); rmSync(join(b.tablet, hashed('OFL.txt'))); }, /the font files and their licence/],
);
for (const [name, change, says] of refused) test(`refused: ${name}`, () => { assert.match(guard(change), says); });
