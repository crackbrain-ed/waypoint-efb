import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { GATES, PLAN, spread, spreads } from '../gallery/measures.ts';
import { approachAt, LANDINGS, landings, LANES, STRIPS, types } from '../gallery/recorded.ts';
import type { SpreadRow } from './PlanSpread.tsx';

const PlanSpread = await part('data/PlanSpread'), GateDots = await part('data/GateDots'), ApproachLanes = await part('data/ApproachLanes'), TypeStrips = await part('data/TypeStrips'), TrendLine = await part('data/TrendLine');
const show = (rows: SpreadRow[]) => draw(h(PlanSpread, { ...PLAN, rows }));
const all = (place: Element, what: string) => [...place.querySelectorAll(`svg.wl-chart ${what}`)];
const xs = (place: Element) => all(place, '.wl-chart__dot').map((d) => Number(d.getAttribute('cx')));
const signs = (place: Element) => [...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent);
const words = (place: Element) => all(place, 'text').map((t) => t.textContent);

test('a row for each measure, a point for each flight, the last one marked and the middle as a line', () => {
  const { place } = show(spreads(20));
  assert.equal(all(place, '[data-row]').length, 5);
  assert.ok(all(place, '[data-row]').every((row) => row.querySelectorAll('.wl-chart__dot').length === 20 && row.querySelectorAll('[data-newest]').length === 1 && row.querySelectorAll('.wl-plan-spread__middle').length === 1));
  assert.deepEqual(signs(place), ['last flight', 'each flight', 'the middle']);
  assert.deepEqual(words(place).slice(-3), ['plan', '\u221231 min', '+31 min']);
});

test('the plan is in the middle and a minute is as long on both sides', () => {
  const { place } = show([spread('Air time', [-8, 0, 4])]), [early, plan, late] = xs(place);
  assert.ok(Math.abs((plan - early) - 2 * (late - plan)) < 0.01);
  assert.deepEqual(words(place).slice(-3), ['plan', '\u22128 min', '+8 min']);
});

test('the middle begins with five flights that can be told', () => {
  const middles = (row: SpreadRow) => all(show([row]).place, '.wl-plan-spread__middle').length;
  assert.deepEqual([middles(spread('Air time', [1, 2, 3, 4])), middles(spread('Air time', [1, null, 2, 3, 4])), middles(spread('Air time', [1, 2, 3, 4, 5]))], [0, 0, 1]);
  assert.deepEqual(signs(show(spreads(4)).place), ['last flight', 'each flight']);
});

test('what can\'t be told has no point and says so, and no other flight is the last one', () => {
  const { place } = show([spread('Air time', [3, -2, null]), spread('Taxi in', [null, null, null])]);
  assert.equal(all(place, '.wl-chart__dot').length, 2);
  assert.equal(all(place, '[data-newest]').length, 0);
  assert.ok(words(place).includes("can't tell"));
  assert.deepEqual([...place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent)), [
    ['Air time', "can't tell", "can't tell", "3 min more, 2 min less, can't tell"], ['Taxi in', "can't tell", "can't tell", "can't tell, can't tell, can't tell"],
  ]);
});

test('risk 2: all values equal, one value and none draw without a fault', () => {
  const { place } = show([spread('Air time', [0, 0, 0, 0, 0])]);
  assert.equal(new Set(xs(place)).size, 1);
  assert.deepEqual(words(place).slice(-2), ['\u22126 min', '+6 min']);
  assert.equal(xs(show([spread('Air time', [40])]).place).length, 1);
  for (const rows of [[spread('Air time', [9, 9])], [spread('Air time', [40])]]) assert.doesNotMatch(show(rows).place.innerHTML, /NaN|Infinity/);
  for (const rows of [[], [spread('Air time', [])], [spread('Air time', [null])]]) assert.equal(show(rows).place.querySelector('.wl-chart__empty')!.textContent, PLAN.empty);
});

test('the same flights draw nothing again', () => {
  const { place, again } = show(spreads(20)), first = drawingOf(place);
  again(h(PlanSpread, { ...PLAN, rows: spreads(20) }));
  assert.ok(drawingOf(place) === first);
});

test('from the last 20 flights to all of them, each mark that is still there is the one of the same flight', () => {
  const book = Array.from({ length: 40 }, (_, n) => `f${n}`), minutes = book.map((_, n) => (n * 7) % 23 - 9), some = <T,>(all: readonly T[], n: number) => all.slice(-n);
  const plan = (n: number, ids = true) => h(PlanSpread, { ...PLAN, rows: [spread('Air time', some(minutes, n)), spread('Taxi in', some(minutes, n))], ...(ids && { ids: some(book, n) }) });
  const gates = (n: number) => h(GateDots, { ...GATES, whole: true, flights: some(book, n).map((id) => ({ id, name: id })), rows: ['a', 'b'].map((id) => ({ id, name: id, values: some(minutes, n).map((m) => (m > 0 ? 'yes' : 'not')) })) });
  const strips = (n: number) => h(TypeStrips, { ...STRIPS, types: types.slice(0, 2).map((t) => ({ ...t, landings: some(minutes, n).map((m) => ({ value: 1.2 + m / 100, inBand: true, figure: `${m}` })) })) });
  for (const [name, of] of [['minutes', plan], ['minutes without their flights', (n: number) => plan(n, false)], ['gates', gates], ['landings by type', strips]] as const) {
    const { place, again } = draw(of(20)), flightOf = (n: number) => new Map(all(place, '.wl-chart__dot').map((d, i) => [d, some(book, n)[i % n]])), before = flightOf(20);
    again(of(40));
    const now = flightOf(40), stayed = [...before].filter(([mark]) => now.has(mark));
    assert.deepEqual([now.size, stayed.length], [80, 40], name);
    assert.deepEqual(stayed.map(([mark]) => now.get(mark)), stayed.map(([, flight]) => flight), name);
  }
  // With one more approach the lines before the newest are one further down, in both lanes.
  const lanes = (from: number) => h(ApproachLanes, { ...LANES, approaches: Array.from({ length: 8 - from }, (_, i) => approachAt(from + i)) }), { place, again } = draw(lanes(1)), past = () => all(place, '.wl-approach-lanes__past').map((lane) => [...lane.children]), was = past();
  again(lanes(0));
  assert.deepEqual(past().map((lane, at) => [lane.length, was[at].length, was[at].every((line, i) => line === lane[i + 1])]), [[7, 6, true], [7, 6, true]]);
  // A line through other flights is another line.
  const line = (n: number) => h(TrendLine, { ...LANDINGS, points: landings.slice(0, n), value: 'f1', onPick: () => {} }), trend = draw(line(12)), before = all(trend.place, '.wl-chart__line');
  trend.again(line(20));
  assert.deepEqual([before.length > 0, before.filter((one) => one.isConnected).length], [true, 0]);
});
