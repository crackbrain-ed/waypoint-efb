// The Logbook's sentences: each with the case it is said in and the one it must not be said in (F2 risk 1).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { LogRow } from '../state.ts';
import { airports, historyAt, previewOf, twenty } from '../testing/logbookViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { loadInsights } from '../testing/snapshots.ts';
import { learn } from '../tools.ts';
import { broughtIn, offerOf, removal } from './history.ts';
import { landingSay, limitSay, runText, touchOf } from './insights/touch.ts';
import { chosenOf, countSay, flightRows, importedRows, landingsOf, leftOut } from './logbook.ts';

learn(wholeCatalogue());
const nameOf = (code: string) => airports.find((a) => a.icao === code)?.city ?? null;
const band = { from: 100, to: 300 }, touch = (g: number | null, word: LogRow['word'], rate: number | null) => touchOf({ g, word, rate }, band);

test('risk 1: a landing is said as it was recorded', () => {
  assert.equal(landingSay(touch(1.24, 'good', 150)!), 'Good, 150 ft/min.');
  assert.equal(landingSay(touch(1.24, 'good', null)!), 'Good.');
  assert.equal(landingSay(touch(null, null, 220)!), 'In your band.');
  assert.equal(landingSay(touch(null, null, 420)!), 'Outside your band.');
  assert.equal(touch(null, null, null), null);
  // A G without the core's word leads with nothing of its own.
  assert.equal(touch(1.24, null, 150)!.unit, 'ft/min');
  assert.deepEqual([['soft', true], ['good', true], ['firm', false], ['hard', false]].map(([w]) => touch(1.3, w as LogRow['word'], 1)!.held), [true, true, false, false]);
});

test('risk 1: a run is said from three on, of a soft or good landing, and only with the newest', () => {
  assert.equal(runText({ now: 3, longest: 9 }), 'Soft or good 3 times in a row.');
  assert.equal(runText({ now: 9, longest: 9 }), "Soft or good 9 times in a row. That's your longest run.");
  for (const run of [null, { now: 0, longest: 9 }, { now: 2, longest: 2 }]) assert.equal(runText(run), null);
  const run = { now: 5, longest: 9 };
  assert.match(landingSay(touch(1.24, 'good', 150)!, run), /5 times in a row/);
  assert.doesNotMatch(landingSay(touch(1.6, 'firm', 150)!, run), /in a row/);
  assert.doesNotMatch(landingSay(touch(null, null, 150)!, run), /in a row/);
  const view = twenty();
  assert.match(chosenOf(view, 'f0').say!, /5 times in a row/);
  assert.doesNotMatch(chosenOf(view, 'f1').say!, /in a row/);
});

test('the line: the last 20, the oldest first, the newest recorded one chosen', () => {
  const view = twenty(), line = landingsOf(view)!;
  assert.equal(line.points.length, 20);
  assert.deepEqual([line.points[0].id, line.points[19].id, line.first], ['f19', 'f0', 'f0']);
  const of = (id: string) => line.points.find((p) => p.id === id)!;
  assert.deepEqual([of('f18').value, of('f18').other, of('f18').figure], [null, true, '220 ft/min'], 'without a G it stands with its rate');
  assert.deepEqual([of('f8').value, of('f8').other, of('f8').figure], [null, undefined, 'Not recorded']);
  const more = twenty();
  more.logbook = [...more.logbook, ...more.logbook.map((r) => ({ ...r, id: `x${r.id}` }))];
  assert.equal(landingsOf(more)!.points.length, 20);
  view.logbook[0] = { ...view.logbook[0], g: null, word: null, rate: null };
  assert.equal(landingsOf(view)!.first, 'f1');
  assert.deepEqual(chosenOf(view, 'f0'), { label: 'Landing', figure: null, sign: 'Not recorded', say: null });
});

test('under two landings with a G there is no line', () => {
  for (const [name, has] of [['none', false], ['one', false], ['imported', false]] as const) assert.equal(!!landingsOf(loadInsights(name)), has, name);
  const view = twenty();
  view.logbook = view.logbook.map((r, i) => (i === 0 ? r : { ...r, g: null, word: null }));
  assert.equal(landingsOf(view), null);
});

test('the rows keep every column of today, and say what was not recorded', () => {
  const rows = flightRows(twenty(), nameOf);
  assert.deepEqual(rows[0], { id: 'f0', route: 'XEXB to XEXA', names: 'Sampleville to Exampleton', date: '10 Jan', aircraft: 'XTWN', figure: '1.24 G', rate: '150 ft/min, good', recorded: true, under: { date: '52 min', aircraft: 'XX-AAA, XAMPLE1', figure: 'Score 92 of 100' }, opens: true });
  assert.deepEqual([rows[2].aircraft, rows[2].under!.date, rows[2].under!.aircraft], ['Type not told', 'Block time not recorded', 'XAMPLE1']);
  assert.equal(rows[3].under!.figure, 'Parts scored, no total');
  assert.equal(rows[4].route, 'XEXB to no airport');
  assert.deepEqual([rows[8].figure, rows[8].recorded, rows[8].under!.figure], ['Not recorded', false, 'No score']);
  const bare = (more: Partial<LogRow>) => flightRows({ ...twenty(), logbook: [{ ...twenty().logbook[0], ...more }] }, nameOf)[0].route;
  assert.deepEqual([bare({ to: null, toReason: 'notRecorded' }), bare({ from: null }), bare({ from: null, to: null })], ['From XEXB', 'To XEXA', 'Route not recorded']);
});

test('a route has the names of its airports; a code without one stands for itself, and no name is made up', () => {
  const rows = flightRows(twenty(), nameOf);
  assert.equal(rows[1].names, 'Exampleton to Testford upon Example');
  assert.equal(rows[3].names, 'XEXD to Sampleville');
  assert.equal(rows[4].names, 'Sampleville', 'it ended at no airport');
  assert.equal(flightRows(twenty(), () => null)[0].names, undefined);
  const { imported, today } = loadInsights('imported');
  assert.deepEqual(importedRows(imported!.rows, today, nameOf).map((r) => r.names), [undefined, 'Exampleton to Sampleville', 'Sampleville to XHAA', undefined]);
});

test('the counts, for one and for more; nothing is said when every flight could be read', () => {
  const view = twenty();
  assert.equal(countSay(view), '20 flights. Newest first; a row opens its debrief.');
  assert.equal(countSay({ ...view, flights: 1 }), '1 flight. Newest first; a row opens its debrief.');
  assert.deepEqual([0, 1, 3].map((unreadable) => leftOut({ ...view, unreadable })), [null, "1 flight can't be read and is left out.", "3 flights can't be read and are left out."]);
});

test('risk 6: an imported session has its mark and its route as filed, and no figure of a landing', () => {
  const { imported, today } = loadInsights('imported'), rows = importedRows(imported!.rows, today, nameOf);
  assert.deepEqual(rows[0], { id: 'imported-0', route: 'XQAB to XQAA, filed', names: undefined, date: '9 Jan', aircraft: '', figure: '', recorded: false, opens: false, mark: 'Imported from VATSIM', under: { date: '2 h 15 min online' } });
  assert.equal(rows[3].route, 'No route: no flight plan');
  assert.ok(rows.every((r) => r.mark && !r.figure && !r.opens));
});

test('risk 1: the limit of a type says where it is from', () => {
  assert.equal(limitSay('XTWN', { g: 2, source: 'Example source', quality: 'official', general: false }), 'XTWN: hard from 2 G (Example source, an official source).');
  assert.match(limitSay('XTWN', { g: 1.75, source: 'Example source', quality: 'general', general: true }), /a general limit, as wayPoint has no figure for this type/);
});

test('risk 1: the preview says what is missing, and not what is not', () => {
  const said = (more: Parameters<typeof previewOf>[0]) => offerOf(historyAt({ state: 'preview', preview: previewOf(more) }));
  const whole = said({ controllers: 0, unfinished: 0 });
  assert.deepEqual(whole.lines, ["Last session 8 Jan. VATSIM's total for you: 402 h."]);
  assert.equal(whole.alert, undefined);
  assert.deepEqual(said({ controllers: 2, unreadable: 3 }).lines[1], "Left out: 2 controller sessions, 1 not finished, 3 that can't be read.");
  assert.equal(said({ incomplete: 'This is not all of it.' }).alert, 'This is not all of it.');
  assert.match(said({ pilotHours: null }).lines[0], /total for you: not in VATSIM's history\.$/);
  const nothing = said({ new: 0, controllers: 0, unfinished: 0 });
  assert.equal(nothing.lines[1], 'Nothing new: all of it is already here.');
  assert.equal(nothing.main, undefined);
  assert.equal(said({ new: 0, gainRoute: 1 }).lines.at(-1), 'Nothing new, but 1 session gets its route.');
  assert.equal(said({ new: 0, gainRoute: 40 }).main!.press, 'hist.bring');
  const none = said({ sessions: 0, new: 0, first: null, last: null });
  assert.deepEqual([none.lines, none.facts, none.main, none.leave!.text], [['VATSIM publishes no past sessions for this ID.'], undefined, undefined, 'Not now']);
});

test('risk 1: what was brought in names the part that counts elsewhere, and only where there is one', () => {
  const { imported, now } = loadInsights('imported'), of = (more: object, at = now) => broughtIn({ ...imported!, ...more }, at, null).lines;
  assert.equal(of({ alsoRecorded: 0, noRoute: 0 }).length, 1);
  assert.match(of({})[0], /^Brought in at 09:00Z\./);
  assert.match(of({}, '2026-01-12T09:00:00+00:00')[0], /^Brought in on 10 Jan at 09:00Z\./);
  assert.deepEqual(of({ alsoRecorded: 1, noRoute: 2 }).slice(1), ['1 more is a flight wayPoint recorded; it counts there, once.', '2 sessions have no flight plan, so no route. They count for hours and days, not for airports.']);
  assert.equal(of({ alsoRecorded: 3, noRoute: 1 })[1], '3 more are flights wayPoint recorded; they count there, once.');
  // V1e: the question names all that goes, in the figures of the page, and says what stays.
  const asks = ([sessions, alsoRecorded]: number[]) => removal.body({ ...imported!, sessions, alsoRecorded });
  assert.deepEqual([[3, 1], [3, 0], [1, 2], [0, 1]].map(asks), ['3 sessions, and 1 of a flight wayPoint recorded too', '3 sessions', '1 session, and 2 of flights wayPoint recorded too', '1 session of a flight wayPoint recorded too']
    .map((what) => `It takes out everything brought in: ${what}. The flights wayPoint recorded stay.`));
  assert.equal(broughtIn({ ...imported!, sessions: 4, alsoRecorded: 1 }, now, null).facts[0].figure, '4');
  assert.equal(removal.title, `${removal.ask}?`);
});
