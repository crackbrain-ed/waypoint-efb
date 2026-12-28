// The signs of the design system Line (design-system/line/icons.js) and the points of the city drawings: every sign the
// new pages need is there, the sprite is what its tool makes, and a drawing's file can't bring anything but shapes.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { cpSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';
import { filled, wrongInScript } from '../tablet/check.mjs';

const design = fileURLToPath(new URL('../../../design-system/', import.meta.url));
const read = (path: string) => readFileSync(join(design, path), 'utf8');

const temp = mkdtempSync(join(tmpdir(), 'wp-signs-'));
after(() => rmSync(temp, { recursive: true, force: true }));
for (const path of ['line', 'app-icons']) cpSync(join(design, path), join(temp, path), { recursive: true });
/** Runs the sprite's tool in the copy; its error, or nothing. */
const tool = (...args: string[]) => {
  const { status, stderr } = spawnSync(process.execPath, [join(temp, 'line/tools/icons.mjs'), ...args], { encoding: 'utf8' });
  return status === 0 ? '' : stderr;
};
/** What the tool says of one more drawing in the copy. */
const said = (name: string, text: string, folder = 'line/icons') => {
  const file = join(temp, folder, `${name}.svg`);
  writeFileSync(file, text);
  try { return tool('--check'); } finally { rmSync(file); }
};

/** A page with these scripts of the design system in it. */
const page = (...scripts: string[]) => {
  const { window } = new JSDOM('<!doctype html><body><div id="root"></div></body>', { runScripts: 'outside-only' });
  for (const script of scripts) window.eval(read(script));
  return window.document;
};
const ids = (document: Document) => [...document.querySelectorAll('[id]')].map((e) => e.id).filter((id) => id !== 'root');
const sprite = page('line/icons.js');

/** Every sign the design of the new pages names. A page that needs another one adds it here. */
const SIGNS = {
  'the pages': ['flight', 'flows', 'logbook', 'settings'],
  'the sections of Settings': ['palette', 'window', 'bell', 'user', 'plug', 'devices', 'logbook', 'waypoint'],
  'the services': ['ticket', 'route-plane', 'globe', 'power', 'headset', 'map', 'flight', 'cloud'],
  'the stages on the line': ['off-blocks', 'stage-taxi-out', 'takeoff', 'stage-climb', 'stage-cruise', 'stage-descent', 'landing', 'stage-taxi-in', 'on-blocks', 'stand', 'plane'],
  'the sentence': ['needs-you', 'hand', 'pin', 'mismatch', 'gauge', 'turbulence', 'plug', 'coffee', 'users', 'passengers', 'check', 'award'],
  'the steps': ['check', 'power', 'file', 'headset'],
  'the presses': ['play', 'external', 'refresh', 'search', 'swap', 'undo', 'route-plane', 'coffee'],
  'fields and lists': ['chevron-down', 'chevron-left', 'chevron-right', 'arrow-up', 'arrow-down', 'clock', 'id-card', 'lock', 'image', 'x'],
  'loading': ['passengers', 'fuel-truck', 'briefcase'],
  'the stations of ATC': ['clipboard', 'stage-taxi-out', 'tower', 'atc-approach', 'atc-control'],
  'the weather': ['weather-sun', 'weather-rain', 'weather-snow', 'weather-storm', 'weather-fog', 'cloud', 'eye', 'runway', 'radio', 'calendar', 'wind-arrow'],
  'sunset and sunrise': ['sun', 'moon'],
  'the logbook': ['award', 'timer', 'globe', 'target'],
};
const missing = (document: Document) => Object.entries(SIGNS).flatMap(([where, names]) =>
  names.filter((name) => !document.getElementById(`wl-i-${name}`)?.childElementCount).map((name) => `${name}, for ${where}`));

test('risk 3: every sign the new pages name is drawn, and every app has its sign', () => {
  assert.deepEqual(missing(sprite), []);
  const apps = readdirSync(join(design, 'app-icons')).map((f) => f.replace(/\.svg$/, ''));
  assert.equal(apps.length, 19);
  for (const app of apps) assert.ok(sprite.getElementById(`wl-app-${app}`)?.childElementCount, app);
  const less = page('line/icons.js');
  less.getElementById('wl-i-hand')!.remove();
  less.getElementById('wl-i-moon')!.replaceChildren();
  assert.deepEqual(missing(less), ['hand, for the sentence', 'moon, for sunset and sunrise']);
});

test('the sprite is what the tool makes from the files', () => {
  assert.equal(tool('--check'), '');
  const file = join(temp, 'line/icons/hand.svg'), hand = readFileSync(file, 'utf8');
  for (const [path, text] of [[file, hand.replace('<path', '<path d="M1 1h1"/><path')], [join(temp, 'line/icons.js'), read('line/icons.js').replace('"hand"', '"palm"')]]) {
    const was = readFileSync(path, 'utf8');
    assert.notEqual(text, was);
    writeFileSync(path, text);
    assert.match(tool('--check'), /icons\.js is old/, path);
    writeFileSync(path, was);
  }
  assert.equal(tool('--check'), '');
});

const svg = (inside: string, more = '') => `<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor"${more}>${inside}</svg>\n`;

test('risk 1: a file with a script, an event, an address or a style is refused', () => {
  // What is allowed gets as far as the comparison with the sprite.
  assert.match(said('planted', svg('<!-- a note --><g transform="rotate(45 12 12)"><path stroke-width="1.5" d="M1 1h.01"/></g>')), /icons\.js is old/);
  for (const [text, words] of [
    [svg('<script>alert(1)</script>'), '<script>'],
    [svg('<SCRIPT>alert(1)</SCRIPT>'), '<SCRIPT>'],
    [svg('<path d="M1 1" onload="alert(1)"/>'), 'path with onload'],
    [svg('<path d="M1 1"/onload="alert(1)"/>'), "can't be read"],
    [svg('<path d="M1 1" onload=alert(1) />'), "can't be read"],
    [svg('<path d="M1 1"/>', ' onload="alert(1)"'), 'svg with onload'],
    [svg('<a href="https://example.com"><path d="M1 1"/></a>'), '<a>'],
    [svg('<use href="#wl-i-x"/>'), '<use>'],
    [svg('<use xlink:href="other.svg#x"/>'), '<use>'],
    [svg('<image href="http://example.com/a.png"/>'), '<image>'],
    [svg('<path d="M1 1" fill="url(http://example.com/a.svg)"/>'), 'fill="url'],
    [svg('<path d="M1 1" transform="http"/>', ' xmlns:x="http://example.com"'), 'svg with xmlns:x'],
    [svg('<path d="M1 1"/>').replace('www.w3.org', 'example.com'), 'xmlns="http://example.com'],
    [svg('<path d="M1 1" style="fill:red"/>'), 'path with style'],
    [svg('<style>*{fill:red}</style>'), '<style>'],
    [svg('<foreignObject/>'), '<foreignObject>'],
    [svg('<path d="M1 1"/>words'), "can't be read"],
    [svg('<g><path d="M1 1"/>'), 'not whole'],
    [svg('</symbol><path d="M1 1"/>'), '</symbol>'],
    [`<script>alert(1)</script>${svg('<path d="M1 1"/>')}`, 'not one plain svg'],
    ['', 'not one plain svg'],
    // Comments that open anew once the first is gone, or never end.
    [svg('<!-<!-- a -->- b --><path d="M1 1"/>'), 'a comment inside a comment'],
    [svg('<path d="M1 1"/><!-- a'), 'a comment without its end'],
    // Drawn for another field, or with what only its outer element says: it would look different in the sprite.
    [svg('<path d="M1 1"/>').replace('0 0 24 24', '0 0 96 96'), 'the field 0 0 96 96'],
    [svg('<path d="M1 1"/>', ' transform="scale(2)"'), 'svg with transform'],
    [svg('<path d="M1 1"/>').replace('fill="none"', 'fill="currentColor"'), 'fill currentColor on the outer element'],
  ]) for (const folder of ['line/icons', 'app-icons']) {
    const found = said('planted', text, folder);
    assert.ok(found.includes(`planted.svg: `) && found.includes(words), `${text}\n${found}`);
  }
});

test('every sign is an outline in one colour, and none has a name the system leaves out', () => {
  for (const shape of sprite.querySelectorAll('symbol *')) for (const name of ['fill', 'stroke', 'style', 'class', 'opacity']) assert.equal(shape.getAttribute(name) ?? 'none', 'none', shape.outerHTML);
  assert.match(said('planted', svg('<path fill="#f0b45a" d="M1 1"/>')), /planted\.svg: fill="#f0b45a"/);
  assert.match(said('planted', svg('<path stroke="red" d="M1 1"/>'), 'app-icons'), /planted\.svg: the colour red/);
  const banned: string[] = JSON.parse(read('line/theme-rules.json')).bannedIcons;
  for (const name of ['sparkle', 'star', 'wand']) assert.ok(banned.includes(name), name);
  for (const name of banned) {
    assert.equal(sprite.getElementById(`wl-i-${name}`), null);
    assert.match(said(name, svg('<path d="M1 1"/>')), new RegExp(`not in this system: ${name}`));
  }
});

/** The names of the sprite that something else in the page has too, or that have not Line's prefix. */
const shared = (ours: string[], others: string[]) => ours.filter((id, i) => others.includes(id) || ours.indexOf(id) !== i || !/^wl-(i|app)-[\w-]+$/.test(id));

test('risk 2: no sign of the sprite has a name of a drawing of a city, and both stand in one page', () => {
  const ours = ids(sprite), others = ids(page('skylines.js'));
  assert.ok(ours.length > 150 && others.length > 4, 'both are read');
  assert.deepEqual(shared(ours, others), []);
  for (const planted of ['hand', others[0], ours[0]]) assert.deepEqual(shared([...ours, planted], others), [planted]);
  const both = ids(page('line/icons.js', 'skylines.js'));
  assert.equal(new Set(both).size, ours.length + others.length);
});

test('the sprite can be shown on the tablet: no inline style, and nothing its browser does not know', () => {
  const box = sprite.querySelector('svg[data-wl-icons]')!;
  assert.equal(box.getAttribute('display'), 'none');
  const wrong = (text: string) => [
    ...(/\sstyle=|\son\w+=|<script|<style/i.test(text) ? ['inline'] : []),
    ...wrongInScript(text, { added: filled(readFileSync(new URL('../tablet/filler.js', import.meta.url), 'utf8')) }),
  ];
  const text = read('line/icons.js');
  assert.deepEqual(wrong(text), []);
  assert.deepEqual(wrong(text.replace(' display="none"', ' style="position:absolute"')), ['inline']);
  assert.equal(wrong(text.replace('Object.keys(I)', 'I?.names')).length, 1);
});

/** The points of the city drawings against the drawings, which are 400 by 120. */
function points(drawings: string[], marks: Record<string, { x: number; y: number }>) {
  const inside = (n: unknown, most: number) => typeof n === 'number' && n >= 0 && n <= most;
  return [
    ...drawings.filter((name) => !Object.hasOwn(marks, name)).map((name) => `${name} has no point`),
    ...Object.keys(marks).filter((name) => !drawings.includes(name)).map((name) => `${name} is not drawn`),
    ...Object.entries(marks).filter(([, at]) => !inside(at.x, 400) || !inside(at.y, 120)).map(([name]) => `${name}: the point is outside the drawing`),
  ];
}

test('every city drawing and the airfield has its landmark, inside the drawing', () => {
  const drawn = [...page('skylines.js').querySelectorAll('symbol')];
  for (const symbol of drawn) assert.equal(symbol.getAttribute('viewBox'), '0 0 400 120', symbol.id);
  const drawings = drawn.map((symbol) => symbol.id.replace(/^sky-/, ''));
  assert.ok(drawings.includes('airfield') && drawings.length >= 5);
  const { note, ...marks } = JSON.parse(read('line/landmarks.json'));
  assert.equal(typeof note, 'string');
  assert.deepEqual(points(drawings, marks), []);
  assert.deepEqual(points([...drawings, 'newtown'], marks), ['newtown has no point']);
  assert.deepEqual(points(drawings, { ...marks, airfield: { x: 401, y: 30 }, gone: { x: 1, y: -1 } }),
    ['gone is not drawn', 'airfield: the point is outside the drawing', 'gone: the point is outside the drawing']);
});
