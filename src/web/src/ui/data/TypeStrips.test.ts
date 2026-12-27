import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part, window } from '../../testing/ui.ts';
import { STRIPS, types } from '../gallery/recorded.ts';

const TypeStrips = await part('data/TypeStrips');
const strips = (shown: object[]) => draw(h(TypeStrips, { ...STRIPS, types: shown }));
const words = (place: Element) => [...place.querySelectorAll('svg.wl-chart text')].map((t) => t.textContent);

test('risk 1: each type is a row of the table with its middle one, its limit and every landing', () => {
  const { place, find } = strips(types), rows = [...place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), STRIPS.label);
  assert.deepEqual(rows, types.map((t) => [t.name, t.median!.figure, t.limit!.text, t.landings.map((l) => l.figure).join(', ')]));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-chart__dot').length, types.reduce((n, t) => n + t.landings.length, 0));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-type-strips__median').length, types.length);
  assert.equal(place.querySelectorAll('svg.wl-chart [data-sign="out"]').length, types.flatMap((t) => t.landings).filter((l) => !l.inBand).length);
});

test('risk 3: a name that is too long is cut in the drawing and whole in the table', () => {
  const name = 'Example Twinjet Long Range '.repeat(6).trim(), { place } = strips([{ ...types[0], name }]);
  assert.ok(words(place).some((w) => w!.startsWith('Example Twinjet') && w!.endsWith('...') && w!.length < name.length));
  assert.equal(place.querySelector('tbody tr')!.firstChild!.textContent, name);
});

test('every band begins and ends at its true value, on the scale of the landings', () => {
  const { place } = strips([{ ...types[0], landings: [STRIPS.scale.from, STRIPS.band.from, STRIPS.band.to, types[0].limit!.at].map((value) => ({ value, inBand: false, figure: `${value} G` })), median: null }]);
  const at = [...place.querySelectorAll('svg.wl-chart .wl-chart__dot')].map((d) => Number(d.getAttribute('cx'))), zone = (kind: string) => { const z = place.querySelector(`[data-kind="${kind}"]`)!, x = Number(z.getAttribute('x')); return [x, x + Number(z.getAttribute('width'))]; };
  const ends = [['good', at[1], at[2]], ['firm', at[2], at[3]]] as const;
  for (const [kind, from, to] of ends) zone(kind).forEach((x, i) => assert.ok(Math.abs(x - [from, to][i]) < 0.01, `${kind}: ${x}`));
  assert.ok(Math.abs(zone('soft')[1] - at[1]) < 0.01 && Math.abs(zone('hard')[0] - at[3]) < 0.01);
});

test('the word of the limit never covers a landing', () => {
  const limit = types[0].limit!, hard = (values: number[]) => words(strips([{ ...types[0], landings: values.map((value) => ({ value, inBand: false, figure: `${value} G` })) }]).place).includes(limit.text);
  assert.deepEqual([hard([]), hard([2.22, 2.25, 2.28, 2.31, 2.34, 2.37])], [true, false]);
});

/** Drawn at this width. */
function wide<T>(width: number, what: () => T): T {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
  try { return what(); } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
}
test('on a phone, where the limit is only its figure, the word for it stands under its part', () => {
  const at = (width: number) => words(wide(width, () => strips(types).place)).filter((w) => /hard/.test(w!));
  assert.deepEqual(at(342), ['hard']);
  assert.deepEqual(at(1000), types.map((t) => t.limit!.text));
});

test('a type without a landing says why, and before the first one its words stand there', () => {
  const { place } = strips([{ ...types[1], landings: [], median: null, note: 'none with G' }]);
  assert.ok(words(place).includes('none with G'));
  assert.deepEqual([...place.querySelectorAll('tbody td')].slice(-3).map((c) => c.textContent), ['Not recorded', types[1].limit!.text, 'none with G']);
  assert.equal(strips([]).place.textContent, STRIPS.empty);
});

test('the same landings draw nothing again', () => {
  const { place, again } = strips(types), first = drawingOf(place);
  again(h(TypeStrips, { ...STRIPS, types: JSON.parse(JSON.stringify(types)) }));
  assert.equal(drawingOf(place), first);
});
