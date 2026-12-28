// The words and figures of the tab You (H6): what each says, and what it does not claim where the data does not hold it.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { youViews } from '../../testing/youViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { calendarOf, figuresOf, hoursOf, milestonesOf, monthsOf, mutedOf, onAgain, scoresOf, topOf, usualHour, youOf } = await source('/src/stage/insights/you.ts') as typeof import('./you.ts');
const fig = (view: Insights, id: string) => { const f = figuresOf(view).find((x) => x.id === id); return f && [f.label, f.sign ?? `${f.figure}${f.unit ? ` ${f.unit}` : ''}`, f.note]; };
const change = (name: keyof typeof youViews, to: (view: Insights) => void) => { const view = youViews[name](); to(view); return view; };

test('risk 1: what was imported is marked, and never in the block time or the sentence', () => {
  const view = youViews.full(), plain = youViews['no import']();
  assert.deepEqual(fig(view, 'online'), ['On VATSIM', '4 h, imported', 'not block time']);
  assert.deepEqual([topOf(view).title, topOf(plain).title], ['40 flights, 69 block hours', '40 flights, 69 block hours']);
  // Nine airports, three of them only filed: the sentence is about the flights.
  assert.equal(topOf(view).say, '6 airports, and 3 more only filed, imported from VATSIM.');
  assert.equal(topOf(plain).say, '6 airports.');
  assert.equal(fig(plain, 'online'), undefined);
  assert.equal(topOf(view).when, 'Since 15 May 2025');
  assert.equal(topOf(view).note, '19 of 43 online, 3 of them imported from VATSIM, 1 not recorded');
  assert.equal(topOf(plain).note, '15 online, 1 not recorded');
  assert.match(calendarOf(view).sub, /imported sessions included\.$/);
  assert.ok(calendarOf(view).chart.days.some((d) => d.held === '1 session imported from VATSIM'));
  assert.deepEqual(hoursOf(view).byHour.series, ['flights', 'imported sessions']);
});

test('the top says only what has a source', () => {
  assert.equal(topOf(youViews.imported()).say, '5 airports only filed, imported from VATSIM.');
  assert.equal(topOf(change('no import', (v) => { v.you.airports = 0; })).say, null);
  assert.equal(topOf(change('no import', (v) => { v.you.since = null; })).when, null);
  assert.equal(topOf(youViews.first()).title, '1 flight, 1 block hour');
});

test('risk 2: the usual hour needs five flights with a Start, and two hours that stand out', () => {
  const at = (...cells: [weekday: number, hour: number, flights: number, imported?: number][]) => ({ firstHour: 8, lastHour: 22, noStart: 0, cells: cells.map(([weekday, hour, flights, imported = 0]) => ({ weekday, hour, flights, imported })) });
  assert.equal(usualHour(at([0, 18, 3], [1, 18, 1])), null, 'four');
  assert.equal(usualHour(at([0, 18, 3], [1, 18, 2])), 18);
  assert.equal(usualHour(at([0, 18, 3], [1, 20, 3])), null, 'two alike');
  assert.equal(usualHour(at([0, 18, 4, 9], [1, 20, 0, 9])), null, 'an imported session has no Start');
  assert.equal(usualHour(at()), null);
  assert.equal(hoursOf(youViews.full()).sub, 'You mostly start at about 19:00 local.');
  for (const name of ['few', 'first', 'imported', 'not recorded'] as const) assert.equal(hoursOf(youViews[name]()).sub, null, name);
  // By hour and by weekday the same flights, and those without a Start beside them.
  const { byHour, byDay, note } = hoursOf(youViews.full()), sum = (all: { value: number }[]) => all.reduce((n, c) => n + c.value, 0);
  assert.equal(sum(byHour.columns), sum(byDay.columns));
  assert.equal(byDay.columns.length, 7);
  assert.match(note, /imported sessions by the hour they began, in two hour blocks\. 1 flight without a Dispatch time\.$/);
  assert.deepEqual(hoursOf(youViews['no import']()).byHour.marked, { id: 'h18' });
});

test('G leads with its word and the rate stands beside it', () => {
  const view = youViews.full(), { last10, first10 } = view.home.form.touchdown;
  assert.deepEqual(fig(view, 'g'), ['Landing, last 10', `${last10.value!.toFixed(2)} G, good`, `the median; it was ${first10!.toFixed(2)} over your first 10, 1 without a value`]);
  assert.match(fig(view, 'rate')![2]!, /^the median; it was \d+ over your first 10, so it (came down|rose|stayed about the same)$/);
  assert.match(figuresOf(view).find((f) => f.id === 'g')!.how.measure.method, /has not been held against a real recorder.*XTWN: hard from 1\.75 G/);
});

test('the word of the median follows the limits of the types in the core, and there is none where they differ in it', () => {
  const word = (g: number, limits: number[] = [1.75, 1.75]) => fig(change('no import', (v) => {
    v.home.form.touchdown.last10 = { value: g, counted: 10, of: 10 };
    v.types = v.types.slice(0, 2).map((t, i) => ({ ...t, limit: { ...t.limit, g: limits[i] } }));
    v.logbook = v.logbook.map((r, i) => ({ ...r, aircraft: v.types[i % 2].key }));
  }), 'g')![1];
  assert.deepEqual([1.19, 1.2, 1.5, 1.504, 1.51, 1.75].map((g) => word(g)), ['1.19 G, soft', '1.20 G, good', '1.50 G, good', '1.50 G, good', '1.51 G, firm', '1.75 G, hard']);
  assert.equal(word(1.8, [1.75, 2]), '1.80 G');
  assert.equal(word(1.6, [1.75, 2]), '1.60 G, firm');
});

test('without a G the rate leads with its band, and without either it says so', () => {
  assert.equal(fig(youViews['without G'](), 'g'), undefined);
  assert.match(fig(youViews['without G'](), 'rate')!.join(' | '), /^Landing, last 10 \| \d+ ft\/min \| In your band, G not recorded\. the median; it was /);
  assert.deepEqual(fig(youViews['not recorded'](), 'rate')!.slice(0, 2), ['Landing, last 10', 'Not recorded']);
  assert.deepEqual([topOf(youViews['not recorded']()).title, topOf(youViews['not recorded']()).hours], ['1 flight', 'Block time not recorded']);
  assert.deepEqual(fig(youViews['not recorded'](), 'stable'), ['Stable by 1,000 ft', 'Not judged', 'of your last approaches; 1 not judged']);
  const waits = { ...youViews['not recorded'](), withoutValues: 1 };
  assert.deepEqual(['rate', 'stable'].map((id) => fig(waits, id)![1]), ['Not worked out yet', 'Not worked out yet'], 'it only waits');
});

test('few flights: no scores, with the sentence of today', () => {
  for (const name of ['few', 'first', 'not recorded'] as const) {
    const view = youViews[name]();
    assert.equal(scoresOf(view).chart, null);
    assert.equal(scoresOf(view).empty, `Trends after 5 flights. You have ${view.flights}.`);
  }
  assert.equal(scoresOf(change('no import', (v) => { v.home.scores = v.home.scores.map((s) => ({ ...s, landing: null })); })).empty, 'Scores start with your fourth flight on a type.');
  assert.equal(monthsOf(youViews.first()).chart, null);
});

test('the scores, the months and the firsts have the figures of today', () => {
  const view = youViews.full(), scores = scoresOf(view);
  assert.equal(scores.sub, 'Your last 20 flights. Each score comes from its parts; open a flight to see them.');
  assert.match(scores.chart!.points[8].said, /no landing score, no flight score\.$/);
  const months = monthsOf(view).chart!;
  assert.deepEqual(months.series, ['XTWN', 'XTRI', 'XQUD']);
  assert.equal(Math.round(months.columns.reduce((n, c) => n + c.value, 0)), Math.round(view.you.byAircraft.series.flatMap((s) => s.minutes).reduce((a, b) => a + b, 0) / 60));
  assert.deepEqual(monthsOf(change('full', (v) => { v.you.byAircraft.series[1].other = true; v.you.byAircraft.series[2].name = null; })).chart!.series, ['XTWN', 'Other types', 'Type not told']);
  assert.equal(monthsOf(change('full', (v) => { v.you.blockMinutes.counted = 38; })).note, "wayPoint doesn't know the block time of 2 flights in your logbook.");
  const { rows, next, few } = milestonesOf(view);
  assert.equal(rows.length, view.you.milestones.length);
  assert.deepEqual(few, { count: 6, all: 'Show all 13' });
  assert.equal(milestonesOf(youViews.few()).few, null);
  assert.match(`${next!.name}, ${next!.when}`, /^\d+ hours, \d+ hours? to go$/);
});

test('landings whose place did not count beside ones whose place does are said where the scores or a best score go over both, and only there', () => {
  const says = 'Before 1.0.16 the place on the runway did not count in the landing score.', all = (v: Parameters<typeof scoresOf>[0]) => [scoresOf(v).sub, milestonesOf(v).sub].map((s) => s.includes(says));
  assert.deepEqual(all(youViews.full()), [false, false]);
  assert.deepEqual(all(change('full', (v) => { v.home.scoresMixed = true; })), [true, false]);
  assert.deepEqual(all(change('full', (v) => { v.you.trend.bestMixed = true; })), [false, true]);
  assert.deepEqual(all(change('full', (v) => { v.you.trend.bestMixed = true; v.you.milestones = v.you.milestones.filter((m) => m.kind !== 'bestScore'); })), [false, false], 'no best is shown');
});

test('the muted notes: the name, until when, and what is said after', () => {
  assert.deepEqual(mutedOf(youViews.full()).map((m) => [m.name, m.until]), [['Approach speed notes', 'Until 1 Feb'], ['Descent timing notes', 'For good']]);
  assert.equal(onAgain('slowEarlier'), 'Approach speed notes are on again.');
});

test('risk 4: with imports alone there is one figure, the calendar and the hours', () => {
  const you = youOf(youViews.imported(), () => null);
  assert.equal(you.flown, null);
  assert.equal(you.top.title, '0 flights');
  assert.deepEqual(you.figures.map((f) => f.id), ['online']);
  assert.equal(you.hours.none, null);
  assert.equal(youOf(loadInsights('full'), () => null).flown !== null, true);
});

test('two charts with the same pieces share one key', () => {
  const { byHour, byDay } = hoursOf(youViews.full());
  assert.deepEqual(byDay.series, byHour.series);
  assert.deepEqual([(byHour as { keyless?: boolean }).keyless, byDay.keyless], [undefined, true]);
});
