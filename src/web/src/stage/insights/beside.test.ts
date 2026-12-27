// What two flights beside each other say (G7), and that the reasons of the score say what its points say.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { pointsText, whyOf } from '../../score.ts';
import type { Debrief, FlightPage, Part } from '../../state.ts';
import { flightViews, heightOf, type FlightCase } from '../../testing/flightViews.ts';
import { besideOf, choicesOf } from './beside.ts';

const two = (one: FlightCase) => [one.page, one.other!.page] as [FlightPage, FlightPage];
const cells = (told: ReturnType<typeof besideOf>, id: string) => { const r = told.rows.find((one) => one.id === id)!; return [r.own.text, r.other.text, ...r.notes]; };

test('risk 1: a value one flight lacks is not known in its column with the reason, and nothing is said of the two', () => {
  const told = besideOf(...two(flightViews['beside, not all known']()));
  assert.deepEqual(cells(told, 'touchdown'), ['not known', 'not known', 'Both: No touchdown was recorded.']);
  assert.deepEqual(cells(told, 'point'), ['about 2,100 ft', 'not known', '20 Dec 2025: No touchdown was recorded.']);
  assert.deepEqual(cells(told, 'stand'), ['14 min late', 'not known', '20 Dec 2025: The plan was read after off blocks.']);
  // Only the other one has it: the reason is this flight's alone.
  const [lacks, has] = two(flightViews.beside()), alone = besideOf({ ...lacks, usual: { ...lacks.usual, measures: lacks.usual.measures.map((m) => (m.id === 'touchdown' ? { ...m, value: null, reason: 'noTouchdown' as const } : m)) } }, has);
  assert.deepEqual(cells(alone, 'touchdown'), ['not known', '1.23 G', '10 Jan 2026: No touchdown was recorded.']);
  assert.deepEqual(told.rows.map((r) => r.own.missing || r.other.missing), [false, false, true, true, true, false, false, true]);
  const own = flightViews.beside().page as FlightPage, other: FlightPage = { ...own, usual: { ...own.usual, measures: own.usual.measures.map((m) => ({ ...m, value: null, reason: null })) } };
  assert.deepEqual(cells(besideOf(own, other), 'descent'), ['6 min late', 'not known', '10 Jan 2026, the other: Not worked out yet.']);
});

test('all eight values stand in two columns, and no word compares or praises', () => {
  const told = besideOf(...two(flightViews.beside()));
  assert.deepEqual(told.rows.map((r) => [r.name, r.own.text, r.other.text]), [
    ['Start of descent', '6 min late', '3 min late'], ['Speed at 1,000 ft', '+20 kt', '+4 kt'], ['Touchdown', '1.24 G', '1.23 G'], ['Past the threshold', 'about 2,100 ft', 'about 1,700 ft'],
    ['Off the centreline', 'about 10 ft', 'under 5 ft'], ['Air time without wind', '+1 min', '+4 min'], ['Dispatch to off blocks', '64 min', '48 min'], ['On stand', '14 min late', '2 min late'],
  ]);
  assert.doesNotMatch(JSON.stringify(told), /better|worse|softer|firmer|good|bad|well|more than|less than/i);
});

test('the choice has the two groups as the core sends them, and is empty where it sends none', () => {
  const { page } = flightViews.beside();
  assert.deepEqual(choicesOf(page as FlightPage).map((c) => `${c.group}: ${c.text}`).filter((_, i) => i === 0 || i > 5), ['Same route: 13 Dec 2025, XEXB to XEXA', 'Same landing: 20 Dec 2025, XEXD to XEXA']);
  assert.deepEqual(choicesOf({ ...page as FlightPage, beside: { sameRoute: [], sameLanding: [] } }), []);
  // Two of one day and way, and one that shares both with the open flight.
  const flown = (id: string, date: string, time: string) => ({ id, date, at: `${date}T${time}:00+00:00`, from: 'XEXB', to: 'XEXA' });
  assert.deepEqual(choicesOf({ ...page as FlightPage, beside: { sameRoute: [flown('a', '2026-01-10', '05:10'), flown('b', '2025-12-13', '19:20'), flown('c', '2025-12-13', '08:05'), flown('d', '2025-12-06', '08:05')], sameLanding: [] } }).map((c) => c.text),
    ['10 Jan 2026, 05:10Z, XEXB to XEXA', '13 Dec 2025, 19:20Z, XEXB to XEXA', '13 Dec 2025, 08:05Z, XEXB to XEXA', '6 Dec 2025, XEXB to XEXA']);
});

test('one scale holds both flights: a short hop, a long flight, and a field under the sea', () => {
  const [own, other] = two(flightViews.beside()), of = (a: FlightPage['height'], b: FlightPage['height']) => besideOf({ ...own, height: a }, { ...other, height: b }).heights;
  const long = of(heightOf(960, 41000, 30), heightOf(25, 6000, 8));
  assert.deepEqual([long.scale, long.times.map((t) => t.text)], [{ from: -960, low: 0, high: 50000 }, ['landing', '4:00 h before', '8:00 h before', '12:00 h before', '16:00 h before']]);
  assert.deepEqual([long.own.cells, long.other.cells], [['16:00 h before the landing', 'about 41,000 ft'], ['25 min before the landing', 'about 6,000 ft']]);
  assert.deepEqual(of(heightOf(100, 36000, 20), heightOf(95, 34000, 20)).times.map((t) => t.text), ['landing', '30 min before', '1:00 h before', '1:30 h before']);
  const low = of({ points: [{ minute: -20, feet: -200, gap: false }, { minute: 0, feet: 900, gap: false }], reason: null }, { points: [], reason: 'noTakeOff' });
  assert.deepEqual([low.scale.low, low.other.cells], [-200, ['not known', 'not known']]);
  const none = besideOf({ ...own, height: { points: [], reason: 'noTakeOff' } }, { ...other, height: { points: [], reason: null } });
  assert.deepEqual([none.heights.empty, none.notes], ['Neither height can be drawn.', ['10 Jan 2026: the height is not known. No take-off was recorded.', '13 Dec 2025: the height is not known. This flight has no reading of it.']]);
});

interface Edge { part: Part; gates: Debrief['gates']; metrics: Record<string, number | null>; touchdown: NonNullable<Debrief['figures']['touchdown']> }
const edges = JSON.parse(readFileSync(new URL('../../../../../tests/fixtures/scores/limits.json', import.meta.url), 'utf8')) as Pick<Debrief, 'limits' | 'band'> & { cases: Edge[] };
/** What the words alone say of the points: all of them, none, or some. */
function saidOf(id: string, text: string): 'all' | 'none' | 'some' {
  const num = (found: string) => +found.replace(/,/g, ''), figure = (of: RegExp) => { const [, just, value] = of.exec(text)!; return num(value) + (just?.toLowerCase() === 'just over ' ? 0.01 : just?.toLowerCase() === 'just under ' ? -0.01 : 0); };
  if (id === 'stable') {
    if (/^Stable at 1,000 ft and 500 ft\.$/.test(text)) return 'all';
    const [, just, value, most] = /(?:by|were|was) (just over |just under )?([\d,.]+)(?: kt| ft\/min|%).*? the most is ([\d,.]+)/i.exec(text)!;
    assert.ok(num(value) > num(most) || (just === 'just over ' && num(value) === num(most)), text);
    return 'some';
  }
  if (id === 'attitude') return /all inside the limits/.test(text) ? 'all' : 'some';
  if (id === 'touchdown') {
    const [, from, to] = /(?:from ([\d.]+) to|Up to) ([\d.]+) (?:ft\/min|G) gets? full/.exec(text)!, none = /, from ([\d.]+) (?:ft\/min|G) there/.exec(text), at = figure(/^(just over |just under )?([\d,.]+)/i);
    return none && at >= num(none[1]) ? 'none' : at > num(to) || (from && at < num(from)) ? 'some' : 'all';
  }
  const at = figure(/^(?:About )?(just over |just under )?([\d,]+) ft/i), room = /with (\d+) ft of room/.exec(text), about = room ? num(room[1]) : 0;
  if (id === 'aiming') {
    const [, from, to] = /From ([\d,]+) to ([\d,]+) ft gets full/.exec(text)!, none = /up to ([\d,]+) and from ([\d,]+) ft there/.exec(text);
    return at >= num(from) - about && at <= num(to) + about ? 'all' : at <= num(none![1]) - about || at >= num(none![2]) + about ? 'none' : 'some';
  }
  const full = /Up to (\d+) ft gets full/.exec(text)!, none = /from (\d+) ft there/.exec(text);
  return at <= num(full[1]) + about ? 'all' : at >= num(none![1]) + about ? 'none' : 'some';
}
test('risk 2: at and beside each limit the words and the points of a part say the same', () => {
  const seen = new Set<string>();
  for (const { part, gates, metrics, touchdown } of edges.cases) {
    const d = { gates, limits: edges.limits, band: edges.band, figures: { touchdown }, metrics: Object.fromEntries(Object.entries(metrics).map(([key, value]) => [key, { value }])) } as unknown as Debrief;
    const text = whyOf(d, part, true).replace('ft/min. The most', 'ft/min, the most'), points = pointsText({ points: part.points!, max: part.max }), told = points === `${part.max}` ? 'all' : points === '0' ? 'none' : 'some';
    assert.equal(saidOf(part.id, text), told, `${part.id}: ${points} of ${part.max}. ${text}`);
    assert.equal(told, part.points === part.max ? 'all' : part.points === 0 ? 'none' : 'some', `${part.points} is shown as ${points}`);
    seen.add(`${part.id} ${told}`);
  }
  assert.deepEqual([...seen].sort(), ['aiming all', 'aiming none', 'aiming some', 'attitude all', 'attitude some', 'centreline all', 'centreline none', 'centreline some', 'stable all', 'stable some', 'touchdown all', 'touchdown none', 'touchdown some']);
});
