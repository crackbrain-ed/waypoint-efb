import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { FEW_NOTE, narrowRows, STRIP, usualRows } from '../gallery/measures.ts';
import type { UsualRow } from './UsualStrip.tsx';

const UsualStrip = await part('data/UsualStrip');
const show = (rows: UsualRow[], note?: string) => draw(h(UsualStrip, { ...STRIP, rows, note })).place;
const count = (place: Element, kind: string) => place.querySelectorAll(`svg.wl-usual-strip__strip .wl-usual-strip__${kind}`).length;
const ends = (place: Element, kind: string) => { const line = place.querySelector(`svg.wl-usual-strip__strip .wl-usual-strip__${kind}`)!; return ['x1', 'x2'].map((x) => parseFloat(line.getAttribute(x)!)); };
const [first] = usualRows(20);

test('the whole range, the usual on it and a mark for this flight, in a row with its name and its figure', () => {
  const place = show(usualRows(20)), row = place.querySelector('li')!;
  assert.deepEqual(['range', 'usual', 'flight', 'tick'].map((kind) => count(place, kind)), [7, 7, 7, 0]);
  assert.deepEqual([...row.children].map((c) => c.textContent), ['Start of descent', '', '6 min late', 'Usual is -4 to 5.']);
  const [low, high] = ends(place, 'usual'), [at] = ends(place, 'flight'), [from, to] = ends(place, 'range');
  assert.ok(from < low && low < high && high < at && at < to, 'later than usual, and there was a later one');
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), ['your usual', 'this flight']);
});

test('a value outside is told by its name, and only where there is a usual', () => {
  const marked = (rows: UsualRow[]) => [...show(rows).querySelectorAll('[data-outside] .wl-usual-strip__name')].map((n) => n.textContent);
  assert.deepEqual(marked(usualRows(20)), ['Start of descent', 'Speed at 1,000 ft', 'Dispatch to off blocks']);
  assert.deepEqual(marked([{ ...first, outside: false }]), []);
  assert.deepEqual(marked([{ ...first, usual: null }]), []);
  assert.deepEqual(marked([{ ...first, value: null }]), []);
});

test('under ten values there are only ticks, also when a usual is handed in', () => {
  const nine = show([{ ...first, before: first.before.slice(0, 9) }], FEW_NOTE), ten = show([{ ...first, before: first.before.slice(0, 10) }]);
  assert.deepEqual(['usual', 'tick'].map((kind) => count(nine, kind)), [0, new Set(first.before.slice(0, 9)).size]);
  assert.deepEqual([nine.querySelector('[data-outside]') === null, nine.querySelector('.wl-chart__key') === null, nine.querySelector('.wl-usual-strip__note')!.textContent], [true, true, FEW_NOTE]);
  assert.deepEqual(['usual', 'tick'].map((kind) => count(ten, kind)), [1, 0]);
});

test('risk 2: all values equal, one value, none and one that can\'t be told draw without a fault', () => {
  const alike = show([{ ...first, value: 3, before: Array(12).fill(3), usual: { from: 3, to: 3 }, outside: false }]);
  assert.deepEqual([ends(alike, 'flight'), ends(alike, 'usual')], [[50, 50], [42, 58]]);
  const narrow = ends(show([{ ...first, value: 6, before: [0, 12, ...Array(10).fill(6)], usual: { from: 6, to: 6 }, outside: false }]), 'usual');
  assert.ok(narrow[1] - narrow[0] >= 6, 'a narrow usual is wider than the mark on it');
  assert.deepEqual(ends(show([{ ...first, value: 3, before: [3], usual: null }]), 'tick'), [50, 50]);
  assert.equal(show([{ ...first, before: [], usual: null }]).querySelectorAll('li svg').length, 0);
  const unknown = show([{ ...first, value: null, figure: "can't tell", before: [3], usual: null }]);
  assert.deepEqual([count(unknown, 'flight'), count(unknown, 'tick')], [0, 1]);
  for (const place of [alike, unknown]) assert.doesNotMatch(place.innerHTML, /NaN|Infinity/);
  assert.equal(show([]).querySelectorAll('li').length, 0);
});

test('a narrow usual that is drawn wider never covers a mark just outside of it, and still lies under one that is in it', () => {
  for (const row of narrowRows) {
    const place = show([row]), [low, high] = ends(place, 'usual'), [mark] = ends(place, 'flight'), way = Math.sign(row.value! - row.usual!.from);
    assert.ok(Math.abs(high - low - 6) < 0.01 && low >= 0 && high <= 100 && mark >= 0 && mark <= 100, row.name);
    if (way === 0) assert.ok(low < mark && mark < high, row.name);
    else assert.ok((way > 0 ? mark - high : low - mark) >= 2.99, `${row.name}: ${low} to ${high}, the mark at ${mark}`);
  }
  // Far enough away nothing moves, and with too few values for a usual the mark stays in its place.
  const far = show([{ ...narrowRows[0], value: 60 }]);
  assert.deepEqual([ends(far, 'usual'), ends(far, 'flight')[0]], [[47, 53], 59.6]);
  assert.equal(ends(show([{ ...narrowRows[3], before: [0, 0, 100] }]), 'flight')[0], 2.96);
});
