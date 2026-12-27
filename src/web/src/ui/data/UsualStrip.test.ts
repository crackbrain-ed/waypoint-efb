import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { farRows, FEW_NOTE, narrowRows, STRIP, usualRows } from '../gallery/measures.ts';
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
  const mixed = usualRows(20).map((r, i) => (i ? r : { ...r, usual: null }));
  assert.deepEqual([...show(mixed).querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), ['your usual', 'this flight', 'earlier flights']);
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
  assert.deepEqual([ends(alike, 'flight'), ends(alike, 'usual'), ends(alike, 'end')], [[50, 50], [50, 50], [50, 50]]);
  assert.deepEqual(ends(show([{ ...first, value: 3, before: [3], usual: null }]), 'tick'), [50, 50]);
  assert.equal(show([{ ...first, before: [], usual: null }]).querySelectorAll('li svg').length, 0);
  const unknown = show([{ ...first, value: null, figure: "can't tell", before: [3], usual: null }]);
  assert.deepEqual([count(unknown, 'flight'), count(unknown, 'tick')], [0, 1]);
  for (const place of [alike, unknown]) assert.doesNotMatch(place.innerHTML, /NaN|Infinity/);
  assert.equal(show([]).querySelectorAll('li').length, 0);
});

/** Where a value stands on a strip from `low` to `high`. */
const true100 = (v: number, low: number, high: number) => 2 + ((v - low) / (high - low)) * 96;
const near = (found: number, wanted: number, what: string) => assert.ok(Math.abs(found - wanted) <= 0.005 + 1e-9, `${what}: ${found}, not ${wanted}`);

test('the mark and both ends of the usual stand at their values, however slim the usual is and wherever it lies', () => {
  for (const [value, from, to] of [[50, 50, 50], [51, 50, 50], [49, 50, 50], [1, 0, 0], [99, 100, 100], [50.1, 40, 60], [3, 10, 60]]) {
    const place = show([{ ...first, value, before: [0, 25, 50, 75, 100, ...Array<number>(15).fill(from)], usual: { from, to } }]), what = `${value} beside ${from} to ${to}`;
    near(ends(place, 'flight')[0], true100(value, 0, 100), what);
    ends(place, 'usual').forEach((end, i) => near(end, true100([from, to][i], 0, 100), what));
    if (to - from < 10) near(ends(place, 'end')[0], true100(from, 0, 100), what);
  }
});

test('an end of the usual beyond all values makes the range longer and is not cut, and a usual that is not drawn does not', () => {
  const before = Array.from({ length: 12 }, (_, i) => 10 + i), beyond = show([{ ...first, value: 15, before, usual: { from: 5, to: 30 } }]);
  assert.deepEqual(ends(beyond, 'usual'), [2, 98]);
  near(ends(beyond, 'flight')[0], true100(15, 5, 30), 'the mark');
  near(ends(show([{ ...first, value: 12, before: [10, 20], usual: { from: 0, to: 100 } }]), 'flight')[0], true100(12, 10, 20), 'with few values');
});

test('the mark lies over the usual, and a slim usual is seen over and under it at its true place', () => {
  for (const row of [first, ...narrowRows]) {
    const lines = [...show([row]).querySelectorAll('svg.wl-usual-strip__strip > *')], high = (line: Element) => Number(line.getAttribute('y2')) - Number(line.getAttribute('y1'));
    assert.deepEqual(lines.map((l) => l.getAttribute('class')!.split('__')[1]), ['range', 'usual', ...(row === first ? [] : ['end']), 'flight'], row.name);
    assert.ok(row === first ? high(lines.at(-1)!) >= 8 : high(lines[2]) >= 10 + high(lines.at(-1)!), row.name);
  }
});

const beyond = (place: Element) => ['before', 'newest'].map((kind) => place.querySelectorAll(`svg.wl-usual-strip__strip [data-kind="${kind}"]`).length);
const far = (place: Element) => place.querySelector('[data-beyond]')?.textContent ?? null;

test('one value at 2, 5 and 10 times the others never presses them together: from where it would, it is at the edge with its true value in words', () => {
  const others = Array.from({ length: 19 }, (_, i) => 10 + i), usual = { from: 12, to: 26 };
  for (const times of [2, 5, 10]) {
    const top = 28 * times, held = times === 2, row: UsualRow = { ...first, name: 'Taxi out', value: 20, figure: '20 min', say: (v) => `${v} min`, before: [...others, top], usual };
    const earlier = show([row]), now = show([{ ...row, before: others, value: top, figure: `${top} min` }]), both = show([{ ...row, value: top, figure: `${top} min` }]), few = show([{ ...row, before: [10, 12, 14, 16, top], usual: null }]);
    for (const [what, place] of Object.entries({ earlier, now, both })) { const [from, to] = ends(place, 'usual'); assert.ok(to - from >= 14 - 0.01, `${times} times, ${what}: the usual has ${to - from} %`); }
    assert.deepEqual([earlier, now, both].map((p) => [...beyond(p), count(p, 'flight')]), held ? [[0, 0, 1], [0, 0, 1], [0, 0, 1]] : [[1, 0, 1], [0, 1, 0], [1, 1, 0]]);
    assert.deepEqual([earlier, now, both].map(far), held ? [null, null, null] : [`Beyond the strip: Taxi out, an earlier flight ${top} min.`, `Beyond the strip: Taxi out, this flight ${top} min.`, `Beyond the strip: Taxi out, this flight ${top} min, an earlier flight ${top} min.`]);
    // What is held still stands at its value, on the scale that is left.
    const [low, high] = ends(earlier, 'range'), place = (v: number) => low + ((v - 10) / ((held ? top : 28) - 10)) * (high - low);
    near(ends(earlier, 'flight')[0], place(20), 'the mark');
    near(ends(earlier, 'usual')[0], place(12), 'the usual');
    // Also without a usual the ticks stay apart.
    const ticks = [...few.querySelectorAll('svg .wl-usual-strip__tick')].map((t) => parseFloat(t.getAttribute('x1')!)).sort((a, b) => a - b);
    assert.ok(ticks.length === (held ? 5 : 4) && ticks.every((t, i) => !i || t - ticks[i - 1] > (held ? 4 : 10)), `${times} times: ticks at ${ticks}`);
    assert.deepEqual(beyond(few), [held ? 0 : 1, 0]);
  }
});

test('a value far below is at the other end, and the signs stand outside of all that is held', () => {
  const place = show([{ ...first, value: -500, figure: '500 min early', before: [...Array.from({ length: 12 }, (_, i) => i), 400], usual: { from: 1, to: 10 } }]);
  assert.deepEqual([...place.querySelectorAll('svg.wl-usual-strip__strip > svg')].map((s) => [s.getAttribute('x'), s.querySelector('path')!.getAttribute('data-kind')]), [['0%', 'newest'], ['100%', 'before']]);
  assert.deepEqual(ends(place, 'range'), [12, 88]);
  assert.deepEqual(show(farRows).querySelectorAll('[data-kind]').length, 4);
});

test('several earlier values beyond the strip are told as earlier flights', () => {
  const before = [...Array.from({ length: 18 }, (_, i) => i * 100), 30000, -9000], row: UsualRow = { ...first, name: 'Past the threshold', value: 24000, figure: 'about 24,000 ft', say: (v) => `${v} ft`, before, usual: { from: 100, to: 1600 } };
  assert.equal(far(show([row])), 'Beyond the strip: Past the threshold, this flight about 24,000 ft, earlier flights 30000 ft, -9000 ft.');
});

test('a value that was never recorded stands beside the others without a strip', () => {
  const place = show([first, { ...first, id: 'speed', name: 'Speed at 1,000 ft', value: null, before: [], usual: null, figure: 'not recorded' }]);
  assert.equal(place.querySelectorAll('li.wl-usual-strip').length, 2);
  assert.equal(place.querySelectorAll('svg.wl-usual-strip__strip').length, 1);
});
