// The months, the marks and a year (E11): what they say, over how many flights, and which years have a page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { yearViews, youViews } from '../../testing/youViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { marksOf, storyOf, yearOf } = await source('/src/stage/insights/year.ts') as typeof import('./year.ts');
const change = (to: (view: Insights) => void) => { const view = youViews.full(); to(view); return view; };
const noName = () => null;
test('risk 2: a year has a page from ten flights on, and none before', () => {
  const at = (flights: number) => change((v) => { v.chapters.years[1].year.flights = flights; });
  assert.deepEqual(storyOf(youViews.full(), noName).years, [{ key: '2025', text: '2025 as a whole' }], 'the four flights of 2026 are no year');
  assert.deepEqual([storyOf(at(9), noName).years, yearOf(at(9), '2025'), yearOf(at(9))], [[], null, null]);
  assert.equal(storyOf(at(10), noName).years.length, 1);
  assert.equal(yearOf(at(10))!.when, '2025');
  assert.equal(yearOf(youViews.full(), '2026'), null);
});

test('a month says over how many flights a figure goes, and that one is still to be worked out', () => {
  const first = (to: (view: Insights) => void) => storyOf(change(to), (code) => (code === 'XEXB' ? 'Exampleton · Exampleland' : null)).months[0];
  const month = first((v) => { Object.assign(v.chapters.months[0], { airMinutes: { value: 125, counted: 3, of: 4 }, firstLandings: ['XEXA', 'XEXB', 'XEXC', 'XEXD', 'XEXE'].map((code) => ({ id: code, date: '2026-01-02', code, withWayPoint: true, earlierUnknown: false })) }); v.chapters.months[0].across.counted = 2; });
  assert.equal(month.lead, '4 flights, 2:05 h air time on 3 of them.');
  assert.match(month.say, /^First landings with wayPoint at XEXA, Exampleton \(XEXB\), XEXC and 2 more\. Longest: .*, 2:11 h, \d+ Jan\. Most wind across: 11 kt at XQAB, 7 Jan, over 2 of 4 flights\.$/);
  const waits = first((v) => { Object.assign(v.chapters.months[0], { airMinutes: { value: null, counted: 0, of: 4 }, waiting: 4 }); v.chapters.months[0].across.waits = true; });
  assert.equal(waits.lead, '4 flights, air time not worked out yet.');
  assert.match(waits.say, /Most wind across: not worked out yet\.$/);
  assert.deepEqual(storyOf(change((v) => { v.chapters.unreadable = 2; }), noName).notes, ["2 flights can't be read and are in no month."]);
});

test('the marks: none under five flights, no word of a run that ended, and how many flights the next round number leaves out', () => {
  assert.equal(marksOf(youViews.few()), null);
  const told = (to: (view: Insights) => void) => Object.fromEntries(marksOf(change(to))!.map((f) => [f.id, [f.value, f.note]]));
  const all = told((v) => { v.marks!.unreadable = 3; v.marks!.across = { flight: null, counted: 0, of: 40, asMuch: 0, waits: false }; v.marks!.ahead = { flight: null, counted: 12, of: 40, asMuch: 0, waits: false }; });
  assert.deepEqual(all.next, ['50 flights, 10 to go', "3 flights that can't be read are not counted"]);
  assert.deepEqual([all.across, all.ahead], [['Not recorded', undefined], ['None', 'over 12 of 40 flights']]);
  assert.equal(told((v) => { v.marks!.run = null; }).run, undefined);
  assert.deepEqual(told((v) => { v.marks!.run = null; v.withoutValues = 2; }).run, ['Not worked out yet', undefined]);
});

test('a year: the hours of each month at their value, no column for one still to come, and a line for each type', () => {
  const view = yearViews['year now'](), { when, chart, touchdown } = yearOf(view)!;
  assert.equal(when, '2025, to 25 Oct');
  assert.deepEqual(chart.columns.map((c) => c.value), view.chapters.years[0].airMinutes.map((m, i) => (i > 9 ? null : (m.value ?? 0) / 60)));
  assert.deepEqual(chart.columns.map((c) => 'coming' in c), Array.from({ length: 12 }, (_, i) => i > 9));
  assert.deepEqual(touchdown.types.map((t) => [t.type, t.figure, t.rest]), [['XTWN', '1.21 G', '180 ft/min, 9 landings'], ['XTRI', '1.21 G', '185 ft/min over 8, 9 landings']]);
  const few = (told: object) => yearOf(change((v) => { Object.assign(v.chapters.years[1].touchdowns.at(-1)!, told); }))!.touchdown.types.at(-1)!;
  assert.deepEqual(few({}), { type: 'XQUD', figure: 'too few to say', rest: '3 landings' });
  // While a flight on the type is worked out, few landings are no word on how many there are.
  for (const counted of [0, 2]) assert.equal(few({ g: { value: null, counted, of: 3 }, waits: true }).figure, 'Not worked out yet');
  assert.equal(few({ g: { value: null, counted: 0, of: 3 } }).figure, 'Not recorded');
  // A month whose air time was not recorded is no month without a flight.
  const without = change((v) => { v.chapters.years[1].airMinutes[4] = { value: null, counted: 0, of: 2 }; });
  assert.deepEqual([yearOf(without)!.chart.columns[4].value, yearOf(without)!.chart.columns[4].figure], [null, '2 flights, air time not recorded']);
  // Nothing of it is worked out yet: it opens on the newest month with a flight all the same.
  const waits = yearOf(change((v) => { const y = v.chapters.years[1]; y.year.waiting = y.year.flights; y.airMinutes = y.airMinutes.map((m, i) => ({ value: null, counted: 0, of: i === 11 ? 0 : m.of })); }))!;
  assert.equal(waits.first, '2025-11');
  assert.match(waits.chart.columns[10].figure, /^\d+ flights, air time not worked out yet$/);
});

test('a year without a first landing says so only when every landing of it can be told', () => {
  const told = (to: (view: Insights) => void) => { const { say, notes } = yearOf(change((v) => { v.chapters.years[1].year.firstLandings = []; for (const r of v.logbook) r.to ??= 'XEXB'; to(v); }), '2025')!; return [say, notes]; };
  const lost = (year: string) => (v: Insights) => { v.logbook.find((r) => r.date.startsWith(year))!.to = null; };
  assert.deepEqual(told(lost('2026')), ['No first landing in 2025.', []]);
  assert.deepEqual(told(lost('2025')), ["wayPoint can't tell where every flight of 2025 landed.", []]);
  assert.deepEqual(told((v) => { v.chapters.unreadable = 1; }), [null, ["1 flight can't be read and is in no year."]]);
});
