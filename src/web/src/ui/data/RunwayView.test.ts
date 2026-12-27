import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { landing, LANDINGS, RUNWAY } from '../gallery/measures.ts';
import type { RunwayLanding } from './RunwayView.tsx';

const RunwayView = await part('data/RunwayView');
const show = (landings: readonly RunwayLanding[], more = {}) => draw(h(RunwayView, { ...RUNWAY, landings, ...more }));
const all = (place: Element, what: string) => [...place.querySelectorAll(`svg.wl-chart ${what}`)];
const num = (on: Element, name: string) => Number(on.getAttribute(name));
const dots = (place: Element) => all(place, '.wl-chart__dot').map((d) => ({ x: num(d, 'cx'), y: num(d, 'cy'), sign: d.getAttribute('data-sign'), newest: d.hasAttribute('data-newest') }));
const signs = (place: Element) => [...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent);
const larger = (place: Element) => Number(/drawn ([\d.]+) times larger/.exec(place.querySelector('.wl-runway-view__larger')!.textContent!)![1]);
/** Where feet past the threshold stand, read from the marks under the runway. */
const ticks = (place: Element) => all(place, '.wl-runway-view__tick').map((t) => Number(/M([\d.]+)/.exec(t.getAttribute('d')!)![1]));

test('the threshold, the aiming marks, the distance and a point for each touchdown', () => {
  const { place } = show(LANDINGS), at = ticks(place);
  assert.equal(dots(place).length, LANDINGS.length);
  assert.deepEqual(all(place, 'text').map((t) => t.textContent), ['threshold', '1,000 ft', '2,000 ft', '3,000 ft', '4,000 ft', '5,000 ft']);
  assert.ok(all(place, '[data-aiming]').length === 2 && all(place, '[data-aiming]').every((mark) => Math.abs(num(mark, 'x') - at[1]) < 0.01));
  const [newest] = dots(show([landing(0, 2000, 0, 1.2)]).place);
  assert.ok(Math.abs(newest.x - at[2]) < 0.01, 'a point stands at its distance');
});

test('right of the centreline is under it, as seen when landing from the left', () => {
  const [left, middle, right] = dots(show([landing(0, 1500, -20, 1.2), landing(1, 1500, 0, 1.2), landing(2, 1500, 20, 1.2)]).place);
  assert.ok(left.y < middle.y && middle.y < right.y && Math.abs(right.y - middle.y - (middle.y - left.y)) < 0.01);
});

test('firm and hard are hollow, the newest is marked, and the key names what is drawn', () => {
  const { place } = show([landing(0, 1500, 0, 1.2), landing(1, 1500, 0, 1.7), landing(2, 1500, 0, null), landing(3, 1500, 0, 1.6)]);
  assert.deepEqual(dots(place).map((d) => [d.sign, d.newest]), [['in', false], ['out', false], ['none', false], ['out', true]]);
  assert.deepEqual(signs(place), ['newest', 'soft or good', 'firm or hard', 'touchdown not recorded']);
  assert.deepEqual(signs(show([landing(0, 1500, 0, 1.2)]).place), []);
  assert.deepEqual(signs(show([landing(0, 1500, 0, 1.7)]).place), ['firm or hard']);
});

test('risk 1: how much larger sideways is drawn is true, and stands with every drawing', () => {
  for (const landings of [LANDINGS, LANDINGS.slice(-1), [landing(0, 1000, 0, 1.2), landing(1, 9000, 200, 1.2)]]) {
    const { place } = show([...landings, landing(90, 1000, 0, 1.2), landing(91, 2000, 0, 1.2), landing(92, 2000, 20, 1.2)]), [here, further, aside] = dots(place).slice(-3);
    const true_ = ((aside.y - further.y) / 20) / ((further.x - here.x) / 1000);
    assert.ok(Math.abs(larger(place) - true_) <= (true_ < 2 ? 0.05 : 0.5) + 1e-6, `${larger(place)} is said and ${true_} is drawn`);
  }
  // A page that gives no words for it can't take the number away.
  assert.match(show(LANDINGS, { words: { ...RUNWAY.words, larger: ['', ''] } }).place.querySelector('.wl-runway-view__larger')!.textContent!, /\d/);
});

test('a touchdown before the threshold, far along or far off stands where it was, never at the edge', () => {
  const { place } = show([landing(0, -200, 0, 1.2), landing(1, 0, 0, 1.2), landing(2, 9000, 0, 1.2), landing(3, 1500, 100, 1.2), landing(4, 1500, 200, 1.2)]), [before, on, far, off, further] = dots(place);
  assert.ok(before.x < on.x && Math.abs(on.x - ticks(place)[0]) < 0.01);
  assert.ok(Math.abs((far.x - on.x) / 9000 - (on.x - before.x) / 200) < 0.001);
  assert.ok(Math.abs(further.y - on.y - 2 * (off.y - on.y)) < 0.01);
});

test('a landing without a place is not drawn, no older one is called the newest, and the table has it', () => {
  const { place } = show([landing(0, 1500, 0, 1.2), landing(1, null, null, 1.3)]);
  assert.deepEqual(dots(place).map((d) => d.newest), [false]);
  assert.deepEqual(signs(place), ['soft or good']);
  assert.deepEqual([...place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent)), [['1 Dec, XEXB to XEXA', 'about 1,500 ft past the threshold, on the centreline', '1.20 G'], ['2 Dec, XEXB to XEXA', "can't tell", '1.30 G']]);
});

test('risk 2: all on one place, one landing and none draw without a fault, and the same landings draw nothing again', () => {
  const alike = [0, 1, 2].map((i) => landing(i, 0, 0, 1.2));
  for (const landings of [alike, alike.slice(1)]) assert.doesNotMatch(show(landings).place.innerHTML, /NaN|Infinity/);
  for (const landings of [[], [landing(0, null, null, 1.2)]]) assert.equal(show(landings).place.querySelector('.wl-chart__empty')!.textContent, RUNWAY.empty);
  const { place, again } = show(LANDINGS), first = drawingOf(place);
  again(h(RunwayView, { ...RUNWAY, landings: [...LANDINGS] }));
  assert.ok(drawingOf(place) === first);
});
