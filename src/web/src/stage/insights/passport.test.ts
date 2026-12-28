// The rhythm (H4): the one count of airports and countries, the weeks and the weekday.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { daysOf } from '../../testing/homeViews.ts';
import { airport, FRIDAYS, imported, passportViews } from '../../testing/passportViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { airportsSay, rhythmOf, usualDay } = await source('/src/stage/insights/passport.ts') as typeof import('./passport.ts');
const { rhythm, weeks } = await source('/src/insightsHome.ts') as typeof import('../../insightsHome.ts');
const LANDS: Record<string, string> = { XEXA: 'Exampleland', XEXB: 'Exampleland', XEXC: 'Sampleland' };
const landOf = (code: string) => LANDS[code] ?? null;
const book = (airports: Insights['airports']['airports'], home: string | null = null) => { const view = passportViews.full(); view.airports = { ...view.airports, airports, home }; return view; };
const flownOn = (days: string[]) => { const view = passportViews.full(); view.you.calendar.days = daysOf(days); return view; };

test('risk 1: one airport without a country takes "in N countries" away, and no number stands in its place', () => {
  assert.equal(airportsSay(passportViews.full(), landOf), '3 airports in 2 countries');
  assert.equal(airportsSay(book([airport('XEXA', 1), airport('XEXD', 1)]), landOf), '2 airports');
  // Not answered yet, and a blank one.
  assert.equal(airportsSay(passportViews.full(), () => null), '3 airports');
  assert.equal(airportsSay(passportViews.full(), (code) => (code === 'XEXB' ? ' ' : 'Exampleland')), '3 airports');
  assert.equal(airportsSay(book([airport('XEXA', 1)]), landOf), '1 airport in 1 country');
});

test('risk 1: an imported airport without a country takes nothing away', () => {
  assert.equal(airportsSay(book([airport('XEXA', 1), airport('XEXD', 0, { imported: 4 })]), landOf), '1 airport in 1 country');
});

test("risk 3: under five flights, or with two weekdays one flight apart, today's sentence stands alone", () => {
  const cases: [string[], string | null][] = [
    [[], null], [FRIDAYS.slice(0, 4), null], [FRIDAYS.slice(0, 5), 'Fridays'],
    // 22 and 29 November are Saturdays.
    [[...FRIDAYS.slice(0, 3), '2025-11-22', '2025-11-29'], null], [[...FRIDAYS.slice(0, 4), '2025-11-22', '2025-11-29'], 'Fridays'],
    [[...FRIDAYS.slice(0, 3), '2025-11-22', '2025-11-29', '2025-12-06'], null],
    // Two flights of one day are two.
    [['2025-11-23', '2025-11-23', '2025-11-23', '2025-11-22', '2025-11-21'], 'Sundays'],
  ];
  for (const [days, day] of cases) {
    const view = flownOn(days);
    assert.equal(usualDay(view), day, days.join());
    assert.equal(rhythmOf(view)!.says, day ? `${rhythm(view)} Mostly on ${day}.` : rhythm(view));
  }
});

test('R3b: under five flights there is no rhythm', () => {
  const view = passportViews.full();
  assert.deepEqual([4, 5].map((flights) => rhythmOf({ ...view, flights }) !== null), [false, true]);
});

test('risk 3: imported sessions name no weekday and count in no week', () => {
  const view = flownOn([]);
  view.you.calendar.days = [...FRIDAYS.map(imported), ...daysOf(['2026-01-10'])];
  assert.equal(usualDay(view), null);
  assert.deepEqual(rhythmOf(view)!.columns.map((c) => c.value), [0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);
});

test("the weeks are today's, the newest one marked, and each says its flights", () => {
  const view = passportViews.full(), { says, columns, marked } = rhythmOf(view)!;
  assert.match(says, new RegExp(`^${columns.at(-1)!.figure} this week, `));
  assert.equal(columns.length, 10);
  assert.deepEqual(columns.map((c) => c.value), weeks(view));
  assert.equal(marked.id, columns.at(-1)!.id);
  assert.deepEqual([columns[0].name, columns[8].name, columns[9].name], ['9 weeks ago', 'Last week', 'This week']);
  for (const c of columns) assert.equal(c.figure, c.value ? `${c.value} ${c.value === 1 ? 'flight' : 'flights'}` : 'No flights');
});

test('a week that was over before the first flight has no count; one without a flight after it has none flown', () => {
  const view = flownOn(['2025-12-20', '2026-01-10']);
  view.you.since = '2025-12-20';
  // 20 December is 21 days back: the first day of the week three weeks ago is the 14th.
  assert.deepEqual(rhythmOf(view)!.columns.map((c) => c.value), [null, null, null, null, null, null, 1, 0, 0, 1]);
  assert.equal(rhythmOf(view)!.columns[5].figure, 'Before your first flight');
  assert.equal(rhythmOf(view)!.columns[5].over, undefined);
});

test('the zone of this PC moves no day', () => {
  const was = process.env.TZ, said = () => JSON.stringify([rhythmOf(passportViews.full()), usualDay(passportViews.full())]);
  try {
    const all = ['UTC', 'Pacific/Kiritimati', 'Pacific/Pago_Pago'].map((zone) => { process.env.TZ = zone; return said(); });
    assert.equal(new Set(all).size, 1);
  } finally { if (was === undefined) delete process.env.TZ; else process.env.TZ = was; }
});
