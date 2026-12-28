import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, drawingOf, part, window } from '../../testing/ui.ts';
import { inWind, landing, LANDINGS, MANY, RUNWAY } from '../gallery/measures.ts';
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
  const ground = all(place, 'rect.wl-runway-view__ground')[0], [right, top, bottom] = [num(ground, 'width'), num(ground, 'y'), num(ground, 'y') + num(ground, 'height')];
  /** The tip of each triangle is its first point: it shows the way out. */
  const tips = all(place, '[data-beyond] path').map((p) => /M([\d.]+) ([\d.]+)/.exec(p.getAttribute('d')!)!.slice(1).map(Number));
  assert.deepEqual([tips[0][0], tips[1][0], tips[2][1], tips[3][1]], [3, right - 3, bottom + 7, top - 7]);
  // A sign beyond a side is farther off than a point at 40 ft, not nearer.
  const [at40] = dots(place), middle = (top + bottom) / 2;
  assert.ok(tips[2][1] - 7 - middle > at40.y - middle && middle - (tips[3][1] + 7) > at40.y - middle);
  assert.equal(place.querySelector('div[data-beyond]')!.textContent, 'Beyond the drawing: 6 Dec, XEXB to XEXA, about 1,500 ft past the threshold, 50 ft left; 3 Dec, XEXB to XEXA, about 1,500 ft past the threshold, 150 ft right; 2 Dec, XEXB to XEXA, about 6,100 ft past the threshold, on the centreline; and 1 more.', 'three at most, the newest first, then their count');
  assert.match(show([1, 2, 3].map((i) => landing(i, 9000, 0, 1.2))).place.querySelector('div[data-beyond]')!.textContent!, /4 Dec.*3 Dec.*2 Dec[^;]*\.$/, 'three need no count');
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

test('a landing without its centreline is a line across the runway at its true distance, and the key says so', () => {
  const { place } = show([landing(0, 1000, 0, 1.2), landing(1, 2000, null, 1.7)]), at = ticks(place), lines = all(place, '.wl-runway-view__across'), ground = all(place, 'rect.wl-runway-view__ground')[0], top = num(ground, 'y');
  assert.deepEqual(lines.map((l) => /M([\d.]+) ([\d.]+)V([\d.]+)/.exec(l.getAttribute('d')!)!.slice(1).map(Number)), [[at[2], top, top + num(ground, 'height')]]);
  assert.equal(dots(place).length, 1);
  assert.deepEqual(signs(place), ['newest', 'soft or good', 'centreline not known']);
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

/** A runway to pick from, 1,160 px wide, that keeps what was picked and opened. */
function picking(landings: readonly RunwayLanding[], first: string) {
  let value = first;
  const opened: string[] = [], at = () => h(RunwayView, { ...RUNWAY, landings, pick: { value, press: 'example', onPick: (id: string) => { value = id; again(at()); }, onOpen: (id: string) => opened.push(id), open: { text: 'Open this flight', press: 'example.open' } } });
  const { place, find, again } = draw(at()), chart = place.querySelector('[role="slider"]');
  if (chart) chart.getBoundingClientRect = () => ({ left: 0, top: 0, width: 700, height: 156 }) as DOMRect;
  const send = (type: string, x: number, y: number) => act(() => { chart!.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: x, clientY: y }), { pointerType: 'touch' })); });
  const key = (name: string) => act(() => { chart!.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
  return { place, find, key, press: (x: number, y: number) => { send('pointerdown', x, y); send('pointerup', x, y); send('click', x, y); }, now: () => value, opened, ring: () => { const [one, ...more] = all(place, '.wl-runway-view__newest'); assert.equal(more.length, 0); return { x: num(one, 'cx'), y: num(one, 'cy') }; } };
}

test('risk 1: each of 300 landings is reached by the arrow keys, and a press takes the nearest', () => {
  const { key, now, press, ring, place } = picking(MANY, 'f299'), seen = new Set([now()]);
  for (let i = 0; i < 299; i++) { key('ArrowLeft'); seen.add(now()); }
  assert.deepEqual([seen.size, now()], [300, 'f0']);
  key('End');
  assert.equal(now(), 'f299');
  const spots = dots(place);
  for (const [x, y] of [[0, 0], [150, 40], [203, 61], [260, 100], [699, 145]]) {
    press(x, y);
    const least = Math.min(...spots.map((s) => Math.hypot(s.x - x, s.y - y))), got = ring();
    assert.ok(Math.abs(Math.hypot(got.x - x, got.y - y) - least) < 0.01, `${x}, ${y}`);
  }
});

test('the line goes from the newest landing to the picked one, which lies on top, and the newest stays the largest', () => {
  const { place, key, ring, find } = picking(LANDINGS, 'gone'), last = dots(place).at(-1)!;
  assert.deepEqual([ring().x, last.newest, signs(place)[0]], [last.x, true, 'newest'], 'the newest is picked at first');
  key('ArrowLeft');
  const [top, newest] = [dots(place).at(-1)!, all(place, '.wl-chart__dot[data-newest]')];
  assert.deepEqual([ring(), newest.length, num(newest[0], 'r')], [{ x: top.x, y: top.y }, 1, 5]);
  assert.ok(!top.newest);
  assert.equal(place.querySelector('.wl-chart__key .wl-runway-view__newest'), null, 'the line is not the sign of the newest');
  assert.equal(find('[role="status"]').textContent, `${LANDINGS.at(-2)!.name}: ${LANDINGS.at(-2)!.place}, ${LANDINGS.at(-2)!.figure}.`);
});

test('a second press on a landing opens it, one on the empty runway beside it does not', () => {
  const { press, now, opened, ring } = picking([landing(0, 1500, 0, 1.2), landing(1, 4000, 0, 1.2)], 'f1');
  press(200, 66);
  assert.equal(now(), 'f0');
  const near = ring();
  press(near.x + 60, near.y);
  press(near.x + 60, near.y);
  assert.deepEqual([now(), opened], ['f0', []]);
  press(near.x + 5, near.y);
  assert.deepEqual(opened, ['f0']);
});

test('of three on one place a tap takes the latest, a tap on the ringed one goes to the one underneath, and the words say so', () => {
  const { press, key, now, opened, ring, find } = picking([landing(0, 1500, 0, 1.2), landing(1, 1500, 0, 1.3), landing(2, 1500, 0, 1.2), landing(3, 4000, 0, 1.2)], 'f3'), said = () => find('[role="status"]').textContent!;
  assert.doesNotMatch(said(), /One of/);
  key('Home');
  const { x, y } = ring(), taps = (n: number) => Array.from({ length: n }, () => { press(x, y); return now(); });
  assert.deepEqual(taps(4), ['f2', 'f1', 'f0', 'f2'], 'each is reached by the finger, from the one that a key has chosen on');
  assert.ok(said().endsWith(' One of 3 landings on this place. Press it for the next one. Enter opens this one.'));
  assert.deepEqual(opened, [], 'the way on opens it, not the tap');
  key('Enter');
  assert.deepEqual(opened, ['f2']);
  key('End');
  assert.deepEqual(taps(1), ['f2'], 'from elsewhere it is the latest');
});

test('the first press on the untouched newest goes to the next one, as its words say', () => {
  const { press, now, ring, find } = picking([landing(0, 1500, 0, 1.2), landing(1, 1500, 0, 1.3), landing(2, 1500, 0, 1.2)], 'f2'), { x, y } = ring();
  assert.match(find('[role="status"]').textContent!, /One of 3 landings on this place\. Press it for the next one\./);
  press(x, y);
  assert.equal(now(), 'f1');
});

test('landings beyond the edge, or closer than a pixel, are drawn on one spot, and nothing says that they lie on one place', () => {
  for (const all of [[landing(0, 7000, 0, 1.2), landing(1, 60000, 0, 1.3)], [landing(0, 1500, 0, 1.2), landing(1, 1502, 0, 1.3)]]) {
    const { press, now, ring, find } = picking([landing(9, 3000, 0, 1.2), ...all], 'f1'), said = () => find('[role="status"]').textContent!;
    assert.match(said(), /One of 2 landings drawn on this spot\./);
    const { x, y } = ring();
    press(x, y);
    assert.equal(now(), 'f0');
    assert.match(said(), /One of 2 landings drawn on this spot\./);
  }
  assert.match(picking([landing(0, 7000, 0, 1.2), landing(1, 7000, 0, 1.3)], 'f1').find('[role="status"]').textContent!, /One of 2 landings on this place\./);
});

test('the wind of the picked landing blows over the whole runway and nowhere beside it; too little of it, or none known, is said', () => {
  const { place, key } = picking([{ ...landing(0, 1500, 0, 1.2), air: { wind: null, text: 'the wind at touchdown is not known.' } }, inWind(landing(1, 1600, 0, 1.2), -1, 0), inWind(landing(2, 2100, 10, 1.2), -8, -9)], 'f2');
  const streaks = () => all(place, '.wl-wind-stream__layer .wl-wind-stream__streak').map((s) => /translate\(([\d.]+) ([\d.]+)\)/.exec(s.getAttribute('transform')!)!.slice(1).map(Number)), said = () => place.querySelector('.wl-runway-view__larger')!.textContent;
  const [ground] = all(place, 'rect.wl-runway-view__ground'), [cut] = all(place, 'clipPath rect'), wide = num(ground, 'width'), high = num(ground, 'height'), on = streaks();
  assert.deepEqual(['x', 'y', 'width', 'height'].map((a) => num(cut, a)), ['x', 'y', 'width', 'height'].map((a) => num(ground, a)));
  // In each piece of the runway, near both edges too.
  for (let i = 0; i < 6; i++) assert.ok(on.filter(([x]) => x >= (wide * i) / 6 && x <= (wide * (i + 1)) / 6).length >= 3);
  assert.ok(on.length <= 45 && on.some(([, y]) => y < num(ground, 'y') + high / 4) && on.some(([, y]) => y > num(ground, 'y') + (high * 3) / 4));
  assert.equal(signs(place)[0], 'the wind at touchdown: 8 kt ahead, 9 kt from the right');
  key('ArrowLeft');
  assert.deepEqual([streaks().length, said()], [0, 'The wind at touchdown: 1 kt ahead.']);
  key('ArrowLeft');
  assert.deepEqual([streaks().length, said()], [0, 'The wind at touchdown is not known.']);
});

test('risk 3: without a choice the wind of the newest landing blows, with 45 streaks at most however wide the runway is', () => {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  try {
    Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => 2400 });
    const { place } = show([inWind(landing(0, 1500, 0, 1.2), 0, 30), inWind(landing(1, 2100, 10, 1.2), -8, -9)]), count = all(place, '.wl-wind-stream__streak').length;
    assert.ok(count > 20 && count <= 45, `${count} streaks`);
    assert.equal(signs(place)[0], 'the wind at touchdown: 8 kt ahead, 9 kt from the right');
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});

test('one landing alone, or one beside those without a place, is not picked and keeps its line', () => {
  const { place, ring } = picking([landing(0, null, null, 1.2), landing(1, 1500, 0, 1.2)], 'f1');
  assert.ok(ring().x > 0);
  assert.deepEqual([place.querySelector('[role="slider"]'), place.querySelector('.wl-chart__on')], [null, null]);
});
