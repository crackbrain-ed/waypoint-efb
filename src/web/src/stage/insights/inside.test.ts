// What is inside a part of the evening, and the flights a pressed value is held against.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { FlightMoments, Insights } from '../../state.ts';
import { flightOf } from '../../testing/flightViews.ts';
import { latest } from '../../testing/homeViews.ts';
import { insideFor, momentsOf } from '../../testing/momentViews.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { chosenOf } from './chosen.ts';
import { insideOf } from './inside.ts';
import { lastFlight } from './last.ts';
import { placesOf, standing } from './minutes.ts';

const pageWith = (evenings: number, taxis: number) => { const view = latest(); return flightOf(view, view.home.latest!, 0, { inside: insideFor(evenings, taxis) }); };
const texts = (part: Parameters<typeof insideOf>[0], page: ReturnType<typeof pageWith>) => { const { steps, rows, notes } = insideOf(part, page, page); return { steps: steps?.rows.map((r) => r.beside), rows: rows.map((r) => [r.name, r.text, r.under]), notes }; };

test('risk 3: 7 evenings and 7 taxis have no middle, 8 have one', () => {
  const seven = pageWith(7, 7), eight = pageWith(8, 8);
  assert.ok(texts('before', seven).steps!.every((beside) => beside === undefined));
  assert.deepEqual(texts('before', seven).notes, ['The middle of each step shows after 8 evenings, over all aircraft. 7 so far.']);
  assert.ok(texts('before', eight).steps!.every((beside) => /^, the middle \d+$/.test(beside!)));
  // The services are read on fewer evenings: their middle waits for 8 of its own.
  const services = (of: number) => { const page = pageWith(20, 14); Object.assign(page.inside.steps.find((s) => s.id === 'services')!, { of, middle: of < 8 ? null : 14 }); const { steps } = insideOf('before', page, page); return [steps!.rows.find((r) => r.id === 'services')!.beside, steps!.note!.includes('after 8 evenings where the services were read. 7 so far.')]; };
  assert.deepEqual([services(7), services(8)], [[undefined, true], [', the middle 14', false]]);
  assert.deepEqual(['out', 'in'].map((part) => texts(part as 'out', seven).rows.find(([name]) => name!.endsWith('the middle'))!.slice(1)), [['too few to say', 'of 7 flights'], ['too few to say', 'of 7 flights']]);
  assert.deepEqual(texts('out', eight).rows.find(([name]) => name!.endsWith('the middle')), ['At XEXB, the middle', '13 min', 'of 8 flights']);
});

test('the longest taxi stands from two flights on, and the pushback only where it was read', () => {
  const names = (taxis: number, pushback: number | null) => { const page = pageWith(20, taxis); page.account.pushback = pushback; return texts('out', page).rows.map(([name, text]) => `${name} ${text}`); };
  assert.deepEqual(names(1, null), ['Plan 12 min', 'At XEXB, the middle too few to say']);
  assert.deepEqual(names(2, 4), ['Pushback 4 of the 14 min', 'Plan 12 min', 'At XEXB, the middle too few to say', 'Longest there 21 min']);
});

test('in the air: the wind with what was told and met, the rest, the start of descent and the level part; a go-around is not cut', () => {
  const page = pageWith(20, 14);
  assert.deepEqual(texts('air', page).rows, [['The wind', '\u22125 min', 'told 18 kt ahead, met 12 kt ahead'], ['The rest', '+1 min', undefined], ['Start of descent', '6 min late', undefined], ['Level on the way down', '2 min', undefined]]);
  Object.assign(page.account.parts[2], { inside: [], whole: 'goAround' });
  assert.deepEqual(texts('air', page).notes, ['There was a go-around, so wind and the rest are not split.']);
  assert.deepEqual(texts('stand', page).rows.map(([, text]) => text), ['+15 min', '+2 min', '\u22124 min', '+1 min', '14 min late']);
});

test('the flights before a pressed value are those the core has counted', () => {
  const view = loadInsights('full') as Insights, row = view.logbook[0];
  for (const m of view.last!.usual.measures) {
    const { last } = chosenOf(m, row, view, view.types.length);
    assert.deepEqual(last?.points.slice(0, -1).map((p) => p.value) ?? [], m.before, m.id);
    if (last) assert.deepEqual([last.points.at(-1)!.id, last.points.at(-1)!.value], [row.id, m.value]);
  }
});

test('the last place is the stand, though its minute is told to a tenth', () => {
  const { slip } = lastFlight(latest())!, row = momentsOf(latest().home.latest!).rows[0], from = new Date(slip!.base).toISOString();
  for (const [end, told] of [[185.05, 185.1], [185.04, 185]]) {
    const times = { ...slip!, end, moments: slip!.moments.map((m, i) => (i === 4 ? { ...m, flown: end } : m)) as typeof slip.moments };
    const places = placesOf({ from, rows: [183, 184, told].map((minute) => ({ ...row, minute })) } as FlightMoments, times);
    assert.deepEqual(places.map((p) => [p.at, p.part]), [[183, 'in'], [184, 'in'], [end, 'stand']]);
    assert.deepEqual((['in', 'stand'] as const).map((part) => standing(times, places, part).place!.at), [183, end]);
  }
});
