// The words and figures of the tab You (H6): what each says, and what it does not claim where the data does not hold it.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { landed, youViews } from '../../testing/youViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { calendarOf, figuresOf, hoursOf, landingsOf, leadSay, milestonesOf, monthsOf, mutedOf, onAgain, rolling, scoresOf, topOf, usualHour, youOf } = await source('/src/stage/insights/you.ts') as typeof import('./you.ts');
const fig = (view: Insights, id: string) => { const f = figuresOf(view).find((x) => x.id === id); return f && [f.label, f.sign ?? `${f.figure}${f.unit ? ` ${f.unit}` : ''}`, f.note]; };
const change = (name: keyof typeof youViews, to: (view: Insights) => void) => { const view = youViews[name](); to(view); return view; };

test('risk 1: what was imported is marked, and never in the block time or the sentence', () => {
  const view = youViews.full(), plain = youViews['no import']();
  assert.deepEqual(fig(view, 'online'), ['On VATSIM', '4 h, imported', 'not block time']);
  assert.deepEqual(fig(view, 'block'), fig(plain, 'block'));
  assert.equal(fig(view, 'block')![1], '69 h');
  // Nine airports, three of them only filed: the sentence is about the flights.
  assert.deepEqual(fig(view, 'airports'), ['Airports', '9', '3 only filed, imported from VATSIM']);
  assert.equal(leadSay(view), '69 hours and 6 airports since May.');
  assert.equal(leadSay(plain), leadSay(view));
  assert.equal(fig(plain, 'online'), undefined);
  assert.equal(topOf(view).note, 'Since 15 May 2025, 19 of 43 online, 3 of them imported from VATSIM, 1 not recorded');
  assert.equal(topOf(plain).note, 'Since 15 May 2025, 15 online, 1 not recorded');
  assert.match(calendarOf(view).sub, /imported sessions included\.$/);
  assert.ok(calendarOf(view).chart.days.some((d) => d.held === '1 session imported from VATSIM'));
  assert.deepEqual(hoursOf(view).byHour.series, ['flights', 'imported sessions']);
});

test('the sentence says only the half that has a source', () => {
  assert.equal(leadSay(youViews.imported()), null);
  assert.equal(leadSay(youViews.none()), null);
  assert.equal(leadSay(change('no import', (v) => { v.you.blockMinutes = { value: null, counted: 0, of: 40 }; })), '6 airports since May.');
  assert.equal(leadSay(change('no import', (v) => { v.you.airports = 0; })), '69 hours since May.');
  assert.equal(leadSay(change('no import', (v) => { v.you.since = null; })), null);
  assert.equal(leadSay(youViews.first()), '1 hour and 2 airports since January.');
  // The same month a year before is another one.
  assert.match(leadSay(change('no import', (v) => { v.you.since = '2025-02-03'; }))!, /since February\.$/);
  assert.match(leadSay(change('no import', (v) => { v.you.since = '2025-01-10'; }))!, /since January 2025\.$/);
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
  assert.deepEqual(fig(youViews['not recorded'](), 'block'), ['Block time', 'Not recorded', '1 without a value']);
  assert.deepEqual(fig(youViews['not recorded'](), 'stable'), ['Stable by 1,000 ft', 'Not judged', 'of your last approaches; 1 not judged']);
  const waits = { ...youViews['not recorded'](), withoutValues: 1 };
  assert.deepEqual(['rate', 'stable'].map((id) => fig(waits, id)![1]), ['Not worked out yet', 'Not worked out yet'], 'it only waits');
});

test('every landing: a point for each, on its own scale, and never a figure for one that was not recorded', () => {
  const { chart } = landingsOf(youViews.full()), { points } = chart!;
  assert.equal(points.length, 40);
  const [byRate, nothing] = [points.at(-2)!, points.at(-12)!];
  assert.deepEqual([byRate.value, byRate.other], [null, true]);
  assert.match(byRate.said, /^\d+ \w+: \d+ ft\/min, in your band, G not recorded\.$/);
  assert.deepEqual([nothing.value, nothing.other, nothing.figure, nothing.usual], [null, undefined, 'Not recorded', null]);
  assert.match(nothing.said, /the landing was not recorded\.$/);
  for (const p of points) if (p.value !== null) assert.equal(p.inBand, p.value <= 1.5, p.said);
  assert.equal(points.filter((p) => p.best).length, 1);
  const half = landingsOf({ ...youViews.full(), withoutValues: 1 }).chart!.points;
  assert.deepEqual([half.length, half.filter((p) => p.usual)], [40, []], 'no usual line over half a book');
});

test('the usual line is the core\'s rule: the median of the last ten recorded, from the fifth on', () => {
  assert.deepEqual(rolling([1, 2, null, 3, 4, 9, 5]), [null, null, null, null, null, 3, 3.5]);
  assert.equal(rolling([100, ...Array(10).fill(1)]).at(-1), 1);
  const view = youViews['without G'](), { chart } = landingsOf(view);
  assert.deepEqual(chart!.points.flatMap((p) => (p.value === null ? [] : [p.usual?.value ?? null])), view.you.trend.points.map((p) => p.median));
});

test("today's sentences stand under every landing: the band, the goal, the pilot's own range and what has no rate", () => {
  const { rangeFrom, rangeTo } = youViews.full().you.rate;
  assert.deepEqual(landingsOf(youViews.full()).notes, [
    'Your band is 100 to 300 ft/min. Anywhere in it is fine; softer is not better.', 'Your goal is 120 to 200 ft/min.', `Your own range: ${Math.round(rangeFrom!)} to ${Math.round(rangeTo!)} ft/min, the middle half of your last 20.`, '1 landing without a landing rate.',
  ]);
  assert.equal(landingsOf(youViews['without G']()).notes[1], 'Your goal is the same band.');
  assert.equal(landingsOf(youViews.few()).notes.length, 1, 'under 20 there is no range');
  const byRate = landingsOf(youViews['without G']());
  assert.deepEqual([byRate.chart!.band, 'goal' in byRate.chart!], [{ from: 100, to: 300 }, false]);
  const { chart } = landingsOf(change('without G', (v) => { Object.assign(v.coaching.goals[0], { from: 120, to: 200 }); }));
  assert.deepEqual('goal' in chart! && chart.goal, { from: 120, to: 200 });
  assert.match(byRate.sub, /G was not recorded/);
});

test('few flights: no trend and no scores, with the sentence of today', () => {
  for (const name of ['few', 'first', 'not recorded'] as const) {
    const view = youViews[name]();
    assert.equal(landingsOf(view).chart, null);
    assert.equal(landingsOf(view).empty, 'A trend starts with your fifth flight and two landings that can be told.');
    assert.equal(scoresOf(view).chart, null);
    assert.equal(scoresOf(view).empty, `Trends after 5 flights. You have ${view.flights}.`);
  }
  assert.equal(scoresOf(change('no import', (v) => { v.home.scores = v.home.scores.map((s) => ({ ...s, landing: null })); })).empty, 'Scores start with your fourth flight on a type.');
  assert.equal(monthsOf(youViews.first()).chart, null);
  assert.equal(landingsOf(landed(change('without G', (v) => { v.logbook = v.logbook.map((r) => ({ ...r, rate: null })); }))).chart, null, 'no landing told');
});

test('the scores, the months and the firsts have the figures of today', () => {
  const view = youViews.full(), scores = scoresOf(view);
  assert.equal(scores.sub, 'Your last 20 flights. Each score comes from its parts; open a flight to see them.');
  assert.match(scores.chart!.points[8].said, /no landing score, no flight score\.$/);
  const months = monthsOf(view).chart!;
  assert.deepEqual(months.series, ['XTWN', 'XTRI', 'XQUD']);
  assert.equal(Math.round(months.columns.reduce((n, c) => n + c.value, 0)), Math.round(view.you.byAircraft.series.flatMap((s) => s.minutes).reduce((a, b) => a + b, 0) / 60));
  assert.deepEqual(monthsOf(change('full', (v) => { v.you.byAircraft.series[1].other = true; v.you.byAircraft.series[2].name = null; })).chart!.series, ['XTWN', 'Other types', 'Type not told']);
  assert.equal(monthsOf(change('full', (v) => { v.you.blockMinutes.counted = 38; })).note, '2 flights in your logbook have no block time that can be told.');
  const { rows, next, few } = milestonesOf(view);
  assert.equal(rows.length, view.you.milestones.length);
  assert.deepEqual(few, { count: 6, all: 'Show all 14' });
  assert.equal(milestonesOf(youViews.few()).few, null);
  assert.match(`${next!.name}, ${next!.when}`, /^\d+ hours, \d+ hours? to go$/);
});

test('landings whose place did not count beside ones whose place does are said where a best score or the median goes over both, and only there', () => {
  const says = 'Before 1.0.16 the place on the runway did not count in the landing score.', all = (v: Parameters<typeof scoresOf>[0]) => [scoresOf(v).sub, milestonesOf(v).sub, landingsOf(v).notes.join(' ')].map((s) => s.includes(says));
  assert.deepEqual(all(youViews.full()), [false, false, false]);
  assert.deepEqual(all(change('full', (v) => { v.home.scoresMixed = true; })), [true, false, false]);
  assert.deepEqual(all(change('full', (v) => { v.you.trend.bestMixed = true; })), [false, true, true]);
  assert.deepEqual(all(change('full', (v) => { v.you.trend.bestMixed = true; v.you.trend.points.forEach((p) => { p.best = false; }); v.you.milestones = v.you.milestones.filter((m) => m.kind !== 'bestScore'); })), [false, false, false], 'no best is shown');
});

test('the muted notes: the name, until when, and what is said after', () => {
  assert.deepEqual(mutedOf(youViews.full()).map((m) => [m.name, m.until]), [['Approach speed notes', 'Until 1 Feb'], ['Descent timing notes', 'For good']]);
  assert.equal(onAgain('slowEarlier'), 'Approach speed notes are on again.');
});

test('risk 4: with imports alone there are three figures, the calendar and the hours', () => {
  const you = youOf(youViews.imported());
  assert.equal(you.flown, null);
  assert.equal(you.top.title, '0 flights');
  assert.deepEqual(you.figures.map((f) => f.id), ['online', 'airports']);
  assert.equal(you.hours.none, null);
  assert.equal(youOf(loadInsights('full')).flown !== null, true);
});

test('without a chart nothing says that there are dots', () => {
  for (const [name, view] of Object.entries(youViews)) { const { sub, chart } = landingsOf(view()); assert.equal(sub === null, chart === null, name); }
});

test('two charts with the same pieces share one key', () => {
  const { byHour, byDay } = hoursOf(youViews.full());
  assert.deepEqual(byDay.series, byHour.series);
  assert.deepEqual([(byHour as { keyless?: boolean }).keyless, byDay.keyless], [undefined, true]);
});
