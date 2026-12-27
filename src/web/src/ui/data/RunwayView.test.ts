import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part, window } from '../../testing/ui.ts';
import { landing, LANDINGS, RUNWAY } from '../gallery/measures.ts';
import type { RunwayLanding } from './RunwayView.tsx';

const RunwayView = await part('data/RunwayView');
const show = (landings: readonly RunwayLanding[], more = {}) => draw(h(RunwayView, { ...RUNWAY, landings, ...more }));
const all = (place: Element, what: string) => [...place.querySelectorAll(`svg.wl-chart ${what}`)];
const num = (on: Element, name: string) => Number(on.getAttribute(name));
const dots = (place: Element) => all(place, 'circle.wl-chart__dot').map((d) => ({ x: num(d, 'cx'), y: num(d, 'cy'), sign: d.getAttribute('data-sign'), newest: d.hasAttribute('data-newest') }));
const signs = (place: Element) => [...place.querySelectorAll('.wl-chart__key li')].filter((k) => !k.closest('[data-beyond]')).map((k) => k.textContent);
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
  assert.deepEqual(dots(place).map((d) => [d.sign, d.newest]), [['in', false], ['out', false], ['out', true]]);
  // One without its touchdown is a diamond, so the dashes of the centreline don't hide it.
  assert.deepEqual(all(place, 'path.wl-chart__dot').map((d) => d.getAttribute('data-sign')), ['none']);
  assert.deepEqual(signs(place), ['newest', 'soft or good', 'firm or hard', 'touchdown not recorded']);
  assert.deepEqual(signs(show([landing(0, 1500, 0, 1.2)]).place), []);
  assert.deepEqual(signs(show([landing(0, 1500, 0, 1.7)]).place), ['firm or hard']);
});

/** What is drawn for a foot aside and for one along, from three landings. */
const factor = (place: Element) => { const [here, further, aside] = dots(place).slice(-3); return ((aside.y - further.y) / 20) / ((further.x - here.x) / 1000); };
const THREE = [landing(90, 1000, 0, 1.2), landing(91, 2000, 0, 1.2), landing(92, 2000, 20, 1.2)];
test('risk 1: how much larger sideways is drawn is true, the same for every pilot, and stands with every drawing', () => {
  for (const landings of [LANDINGS, [], [landing(0, 1000, 0, 1.2), landing(1, 9000, 200, 1.2)]]) {
    const { place } = show([...landings, ...THREE]);
    assert.ok(Math.abs(larger(place) - factor(place)) <= 0.5 + 1e-6, `${larger(place)} is said and ${factor(place)} is drawn`);
    assert.equal(larger(place), larger(show(LANDINGS).place), 'a landing far off changes nothing for the others');
  }
  // A page that gives no words for it can't take the number away.
  assert.match(show(LANDINGS, { words: { ...RUNWAY.words, larger: ['', ''] } }).place.querySelector('.wl-runway-view__larger')!.textContent!, /\d/);
});

test('risk 1: at no width is sideways drawn smaller', () => {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  try {
    for (const width of [280, 354, 559, 560, 1160, 2400]) {
      Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
      const { place } = show(THREE);
      assert.ok(factor(place) >= 1 && larger(place) >= 1 && Math.abs(larger(place) - factor(place)) <= 0.5 + 1e-6, `${width} px: ${factor(place)}`);
    }
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});

test('a landing beyond the drawing is a triangle at the edge, and its true place stands in words', () => {
  const { place } = show([landing(0, -1200, 0, 1.2), landing(1, 6100, 0, 1.2), landing(2, 1500, 150, 1.7), landing(3, 1500, 40, 1.2), landing(4, 6000, 0, 1.2), landing(5, 1500, -50, 1.2)]);
  assert.deepEqual(all(place, '[data-beyond] path').map((p) => p.getAttribute('data-sign')), ['in', 'in', 'out', 'in']);
  assert.equal(dots(place).length, 2, 'at 40 ft and at 6,000 ft it is a point yet');
  const ground = all(place, 'rect.wl-runway-view__ground')[0], [right, bottom] = [num(ground, 'width'), num(ground, 'height')];
  /** The tip of each triangle is its first point: it shows the way out. */
  const tips = all(place, '[data-beyond] path').map((p) => /M([\d.]+) ([\d.]+)/.exec(p.getAttribute('d')!)!.slice(1).map(Number));
  assert.deepEqual([tips[0][0], tips[1][0], tips[2][1], tips[3][1]], [3, right - 3, bottom - 3, 3]);
  assert.equal(place.querySelector('div[data-beyond]')!.textContent, 'Beyond the drawing: 6 Dec, XEXB to XEXA, about 1,500 ft past the threshold, 50 ft left; 3 Dec, XEXB to XEXA, about 1,500 ft past the threshold, 150 ft right; 2 Dec, XEXB to XEXA, about 6,100 ft past the threshold, on the centreline; 1 Dec, XEXB to XEXA, about 1,200 ft before the threshold, on the centreline.');
  assert.equal(show(LANDINGS).place.querySelector('div[data-beyond]'), null);
  // Without the caller's words the place is there all the same.
  assert.match(show([landing(0, 1500, 150, 1.2)], { words: { ...RUNWAY.words, beyond: '' } }).place.querySelector('div[data-beyond]')!.textContent!, /150 ft right/);
});

test('the newest landing is told by its size and a line around it, also hollow and beyond the drawing', () => {
  const { place } = show([landing(0, 1500, 0, 1.2), landing(1, 1600, 0, 1.2)]), [older, newest] = all(place, '.wl-chart__dot').map((d) => num(d, 'r')), [around, ...more] = all(place, '.wl-runway-view__newest');
  assert.ok(newest > older && num(around, 'r') > newest && more.length === 0);
  assert.equal(num(around, 'cx'), dots(place)[1].x);
  for (const last of [landing(1, 1600, 0, 1.7), landing(1, 9000, 0, 1.2), landing(1, 1600, 0, null)]) assert.equal(all(show([landing(0, 1500, 0, 1.2), last]).place, '.wl-runway-view__newest').length, 1);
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
