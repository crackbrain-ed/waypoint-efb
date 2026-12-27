import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { HOURS } from '../gallery/measures.ts';

const Bars = await part('data/Bars');

test('each bar has its share, never more than all of it, and none where nothing was recorded', () => {
  const rows = [['a', 0.5], ['b', 3], ['c', -1], ['d', NaN], ['e', null]].map(([id, share]) => ({ id, label: `Name ${id}`, figure: share === null ? 'Not recorded' : '9 h', share }));
  const { place } = draw(h(Bars, { label: 'Hours', head: ['Aircraft', 'Hours'], rows }));
  assert.deepEqual([...place.querySelectorAll('.wl-bars__bar')].map((b) => (b.firstElementChild as HTMLElement | null)?.style.width), ['50%', '100%', '0%', '0%', undefined]);
  assert.deepEqual([...place.querySelectorAll('[role="row"]')].map((r) => r.textContent).slice(-1), ['Name eNot recorded']);
  assert.equal(place.querySelector('[role="table"]')!.getAttribute('aria-label'), 'Hours');
});

const column = (id: string, value: number | null, more = {}) => ({ id, name: `Week ${id}`, foot: `w${id}`, value, figure: value === null ? 'Not recorded' : `${value} h`, ...more });
const cells = (place: Element) => [...place.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent));
const bars = (place: Element) => [...place.querySelectorAll('svg.wl-chart .wl-chart__bar')].map((b) => ({ look: b.getAttribute('data-look'), y: Number(b.getAttribute('y')), high: Number(b.getAttribute('height')), x: Number(b.getAttribute('x')) }));
const frame = { label: 'Hours by week', head: ['Week', 'Hours'] };

test('risks 1 and 4: columns have a name and a table; 0 is a thin mark, and what was not recorded is a point and words, never a 0; what is still to come has nothing', () => {
  const columns = [column('1', 4), column('2', 0), column('3', null), column('4', 2), column('5', null, { coming: true, figure: 'still to come' })], { place, find } = draw(h(Bars, { ...frame, columns, marked: { id: '4', text: 'this week' }, bar: 'a week', none: 'not recorded' }));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), 'Hours by week');
  assert.deepEqual(cells(place), [['Week', 'Hours'], ['Week 1', '4 h'], ['Week 2', '0 h'], ['Week 3', 'Not recorded'], ['Week 4', '2 h'], ['Week 5', 'still to come']]);
  const [four, none, two] = bars(place);
  assert.equal(bars(place).length, 3);
  assert.deepEqual([four.look, none.high, two.look], ['bar', 2, 'bar-marked']);
  const named = draw(h(Bars, { ...frame, columns, marked: { id: '4' } })).place;
  assert.deepEqual([bars(named).at(-1)!.look, named.querySelectorAll('.wl-chart__sign').length], ['bar-marked', 0], 'without words it is named under the column alone');
  assert.ok(Math.abs(four.high - 2 * two.high) < 0.01);
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart circle')].map((c) => c.getAttribute('data-sign')), ['none']);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['a week', 'this week', 'not recorded']);
});

test('a stack has its pieces one on the other, each with its own look and its own column in the table', () => {
  const parts = [4, 2, 0, 3].map((value) => ({ value, figure: `${value} h` })), { place } = draw(h(Bars, { ...frame, columns: [column('1', 9, { parts })], series: ['Twinjet', 'Prop', 'Trijet', 'Other types'] }));
  const all = bars(place);
  assert.deepEqual(all.map((b) => b.look), ['bar', 'bar-white', 'bar-ruled']);
  for (const [i, b] of all.entries()) if (i) assert.ok(b.y + b.high <= all[i - 1].y, 'no piece covers the one below');
  assert.deepEqual(cells(place), [['Week', 'Hours', 'Twinjet', 'Prop', 'Trijet', 'Other types'], ['Week 1', '9 h', '4 h', '2 h', '0 h', '3 h']]);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['Twinjet', 'Prop', 'Trijet', 'Other types']);
});

test('a line stands over the columns with a gap where it has no value, and its values are in the table', () => {
  const line = [30, 28, null, 26, 25].map((value) => (value === null ? null : { value, figure: `${value} min` })), { place } = draw(h(Bars, { ...frame, columns: line.map((l, i) => column(`${i}`, 20 + i, { line: l })), line: 'your usual', marked: { id: '4', text: 'the newest' }, none: 'None' }));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-chart__line').length, 2);
  assert.deepEqual(bars(place).map((b) => b.look), ['bar-quiet', 'bar-quiet', 'bar-quiet', 'bar-quiet', 'bar-marked']);
  assert.deepEqual(cells(place).map((r) => r[2]), ['your usual', '30 min', '28 min', 'None', '26 min', '25 min']);
});

test('names without room are left out evenly, the last one stays, and with no column its words stand there', () => {
  const many = Array.from({ length: 40 }, (_, i) => column(`${i}`, 1, { foot: `day ${i}` })), feet = [...draw(h(Bars, { ...frame, columns: many })).place.querySelectorAll('svg.wl-chart text')].map((t) => Number(t.textContent!.slice(4))).sort((a, b) => a - b);
  assert.equal(feet.at(-1), 39);
  assert.equal(new Set(feet.slice(1).map((f, i) => f - feet[i])).size, 1);
  assert.equal(draw(h(Bars, { ...frame, columns: [], empty: 'Your first flight shows here.' })).place.textContent, 'Your first flight shows here.');
});

test('a name with markup in it shows as typed', () => {
  const bad = '<img src=x onerror=y()>', { place } = draw(h(Bars, { ...frame, columns: [column('1', 1, { name: bad, foot: bad, over: bad, parts: [{ value: 1, figure: bad }] })], series: [bad] }));
  assert.equal(place.querySelector('img'), null);
  assert.ok(place.querySelectorAll('svg.wl-chart text').length >= 1);
});

test('a value of the line alone between gaps, or over the only column, is a short piece of it', () => {
  const at = (lines: (number | null)[]) => draw(h(Bars, { ...frame, columns: lines.map((value, i) => column(`${i}`, 3, { line: value === null ? null : { value, figure: '' } })), line: 'your usual' })).place;
  for (const [lines, drawn] of [[[2], 1], [[2, null, 3, 3, null, 2], 3], [[null, null], 0]] as const) {
    const place = at([...lines]);
    assert.equal(place.querySelectorAll('svg.wl-chart .wl-chart__line').length, drawn);
    assert.equal([...place.querySelectorAll('.wl-chart__sign')].some((s) => s.textContent === 'your usual'), drawn > 0);
  }
});

test('the numbers over the columns are fewer where they have no room, the marked one stays, and none touches another one or a higher column', () => {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!, columns = Array.from({ length: 24 }, (_, i) => column(`${i}`, 10 + ((i * 7) % 9), { foot: undefined, over: `${10 + i}` }));
  try {
    for (const [width, all] of [[1000, true], [342, false]] as const) {
      Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
      const { place } = draw(h(Bars, { ...frame, columns, marked: { id: '20', text: 'the most' } })), rects = [...place.querySelectorAll('svg.wl-chart .wl-chart__bar')].map((r) => ({ left: Number(r.getAttribute('x')), wide: Number(r.getAttribute('width')), top: Number(r.getAttribute('y')) }));
      const words = [...place.querySelectorAll('svg.wl-chart text')].map((t) => ({ n: Number(t.textContent), x: Number(t.getAttribute('x')), y: Number(t.getAttribute('y')) }));
      assert.equal(words.length === 24, all);
      assert.ok(words.length > 2 && words.some((w) => w.n === 30));
      for (const w of words) {
        assert.ok(rects.every((r) => r.left > w.x + 8 || r.left + r.wide < w.x - 8 || r.top >= w.y), `${w.n} stands on a column`);
        assert.ok(words.every((o) => o === w || Math.abs(o.x - w.x) >= 18 || Math.abs(o.y - w.y) >= 14), `${w.n} touches another one`);
      }
    }
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});

test('a column is picked over its whole height, also one of none, and the page gives the way on', () => {
  let value = 'h7';
  const at = () => h(Bars, { ...HOURS, pick: { value, press: 'example', onPick: (id: string) => { value = id; again(at()); }, way: (id: string) => h('a', { href: '#' }, `the flights of ${id}`) } }), { place, find, again } = draw(at());
  assert.deepEqual([find('[role="status"]').textContent, find('.wl-chart__on a').textContent], ["19 to 20 o'clock: 9 flights.", 'the flights of h7']);
  act(() => { find('[role="slider"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Home', bubbles: true })); });
  assert.deepEqual([find('[role="status"]').textContent, place.querySelectorAll('.wl-chart__picked').length, find('.wl-chart__picked').getAttribute('x')], ["12 to 13 o'clock: no flights.", 1, '1']);
  assert.equal(draw(h(Bars, HOURS)).place.querySelector('[role="slider"], .wl-chart__picked, .wl-chart__on'), null);
});
