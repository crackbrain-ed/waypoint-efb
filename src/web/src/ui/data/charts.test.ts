// What holds for every chart of the library, the later ones too: they are found by their files.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import postcss from 'postcss';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { EVENING_1, slip } from '../gallery/slip.ts';

const EveningSlip = await part('data/EveningSlip');

const here = new URL('./', import.meta.url), styles = new URL('../../../../../design-system/line/', import.meta.url);
const files = readdirSync(here).filter((f) => f.endsWith('.tsx')), text = (f: string) => readFileSync(new URL(f, here), 'utf8');
const css = (name: string) => readFileSync(new URL(`components/${name}.css`, styles), 'utf8');
const nameOf = (file: string) => file.slice(0, -4).replace(/(?!^)[A-Z]/g, '-$&').toLowerCase();
/** The components that are drawn by the method, and the small parts beside them. */
const charts = [...files.filter((f) => /from '\.\/Chart\.tsx'/.test(text(f))), 'Chart.tsx', 'ScoreBar.tsx', 'FormTape.tsx', 'Progress.tsx', 'Bars.tsx', 'ProfileChart.tsx', 'ApproachChart.tsx'];

/** The one line in amber: rough air that was met. It is the air's and says nothing of the pilot. */
const ROUGH = /^ *\.wl-evening-slip__rough \{ fill: none; stroke: var\(--wl-color-caution\);[^}]*\}$/m;
/** What makes a landing look like a fault. */
const alarming = (style: string) => style.match(/--wl-color-(caution|danger)[\w-]*/g) ?? [];
test('risk 2: no chart has the colours of a warning or a fault, and a point outside the band has no fill', () => {
  assert.ok(charts.includes('TrendLine.tsx') && charts.includes('GateDots.tsx'), 'the charts are found');
  for (const file of charts) assert.deepEqual([alarming(file === 'EveningSlip.tsx' ? css('evening-slip').replace(ROUGH, '') : css(nameOf(file))), text(file).match(/caution|danger/g)], [[], null], file);
  assert.deepEqual(alarming('.a { fill: var(--wl-color-danger); }'), ['--wl-color-danger']);
  const rules = [...css('chart').matchAll(/^\s*\.wl-chart__dot(\S*) \{ (.*) \}$/gm)].map(([, on, what]) => ({ on, what }));
  assert.match(rules.find((r) => r.on === '')!.what, /fill: var\(--wl-color-chart\); stroke: var\(--wl-color-chart\)/);
  // Hollow on the ground, and its edge stays that of the others: also of the newest, as it stands after it.
  assert.equal(rules.find((r) => r.on === '[data-sign="out"]')!.what, 'fill: var(--wl-color-ground);');
  assert.ok(rules.findIndex((r) => r.on === '[data-sign="out"]') > rules.findIndex((r) => r.on === '[data-newest]'));
});

test('risk 2: the chart tokens are no warning, in Dark and in Light', () => {
  const tokens = [...readFileSync(new URL('tokens.css', styles), 'utf8').matchAll(/--wl-color-chart[\w-]*:\s*([^;]*)/g)].map(([, value]) => value);
  assert.ok(tokens.length >= 6);
  for (const value of tokens) assert.deepEqual(alarming(value), []);
});

const ROUND = /(^|[^a-z])(ring|gauge|dial|donut|radial)/i;
const decorated = (file: string, source: string) => [
  ...(ROUND.test(file) || /(Ring|Gauge|Dial|Donut|Radial)/.test(file) ? ['its name'] : []), ...(source.match(/conic-?gradient|radial-?gradient|linear-?gradient/gi) ?? []),
  ...[...source.matchAll(/(?:className="|\.)wl-[\w-]*?(ring|gauge|dial|donut)\b/g)].map((m) => m[1]),
];
test('risk 7: no ring, gauge or gradient in ui/data, by its name, its shapes or its style', () => {
  for (const file of files) assert.deepEqual([...decorated(file, text(file)), ...decorated(file, css(nameOf(file)))], [], file);
  for (const [file, source] of [['ScoreRing.tsx', ''], ['Gauge.tsx', ''], ['a.tsx', '<radialGradient id="a" />'], ['a.tsx', '<svg className="wl-score__ring" />'], ['a.css', 'background: conic-gradient(red, blue)']]) assert.equal(decorated(file, source).length, 1, `${file} ${source}`);
});

test('a line draws itself by the style alone, once, and not in still mode', () => {
  const style = css('chart');
  assert.deepEqual(style.match(/animation: [^;]*/g), ['animation: wl-chart-enter var(--wl-motion-long) var(--wl-motion-ease)', 'animation: none']);
  assert.match(style, /\[data-wl-motion="still"\] \.wl-chart\[data-enter\] \.wl-chart__line \{ animation: none; \}/);
  for (const file of charts.filter((f) => f !== 'Chart.tsx')) assert.doesNotMatch(css(nameOf(file)) + text(file), /animat|requestAnimationFrame|transition/, file);
});

test('a drawing by the method measures nothing and has no colour of its own', () => {
  for (const file of files.filter((f) => /from '\.\/Chart\.tsx'/.test(text(f)))) assert.doesNotMatch(text(file), /useWidth|getBoundingClientRect|clientWidth|(fill|stroke)="(?!none)|#[0-9a-f]{3,8}\b/i, file);
});

const outside = (source: string) => source.match(/\bfetch\b|XMLHttpRequest|WebSocket|EventSource|sendBeacon|<img\b|<image\b|<iframe\b|\bnew Image\b|https?:|url\((?!#)|["'`]\/\/|dangerouslySetInnerHTML|innerHTML|\bimport\(/gi) ?? [];
test('risk 4: no chart asks for something outside of this PC, in its code or its style', () => {
  for (const file of files) assert.deepEqual([outside(text(file)), outside(css(nameOf(file)))], [[], []], file);
  for (const source of ["fetch('/a')", '<img src="a.png" />', '<image href="a" />', "'https://example.com'", "'//example.com/a'", 'background: url(a.png)', 'new Image()', '<p dangerouslySetInnerHTML={x} />']) assert.ok(outside(source).length > 0, source);
});

test('no text is selected while a drawing is dragged, and all text around it still can be', () => {
  const off = readdirSync(new URL('components/', styles)).filter((f) => f.endsWith('.css')).flatMap((f) => {
    const found: string[] = [];
    postcss.parse(readFileSync(new URL(`components/${f}`, styles), 'utf8')).walkRules((rule) => {
      const said = rule.nodes.flatMap((n) => (n.type === 'decl' && n.prop.endsWith('user-select') ? [`${n.prop}: ${n.value}`] : []));
      if (!said.length) return;
      // The older engines know it by its prefix alone.
      assert.deepEqual(said, ['-webkit-user-select: none', 'user-select: none'], rule.selector);
      found.push(rule.selector);
    });
    return found;
  });
  assert.deepEqual(off.sort(), ['.wl-chart__place[role="slider"]', '.wl-chart__turned > .wl-chart__place', '.wl-profile-chart[role="slider"]']);
  assert.deepEqual(files.filter((f) => text(f).includes('onPointerMove')).sort(), ['Chart.tsx', 'Globe.tsx', 'ProfileChart.tsx'], 'a new drawing that is dragged needs it too');
  const { place } = draw(h(EveningSlip, { ...slip(EVENING_1), value: null, press: 'example', onPick: () => {}, moves: { at: [0, 100], now: 1, name: 'Minutes', words: 'Cruise', press: 'example.move', onPick: () => {} }, now: { wind: null, ground: false, wire: 'example.now', values: [{ id: 'stage', name: 'Stage', text: 'Cruise' }] } }));
  const held = [...place.querySelectorAll(off.join())];
  assert.deepEqual(held.map((e) => e.getAttribute('role')), ['slider']);
  for (const around of ['.wl-evening-slip__now', '.wl-evening-slip__parts', '.wl-evening-slip__say']) assert.equal(place.querySelector(around)!.closest(off.join()), null, around);
});
