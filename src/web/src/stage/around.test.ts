// The lines about wayPoint itself: what is said when, in which order, and which press goes with it.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { crashed, changed, closing, damaged, failed, leftOpen, newer, noBackup, notThrough, installing, ready, byHand, start, working } from '../testing/standing.ts';
import { unsaved } from '../testing/missingViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import type { PluginCatalogue, Snapshot } from '../state.ts';
import { learn } from '../tools.ts';
import { closingBanner } from '../viewModel.ts';
import { close } from '../testing/dom.ts';
import { after } from 'node:test';
import { lineText, linesOf, type AroundPage } from './around.ts';

after(close);
afterEach(() => learn(wholeCatalogue()));
const pc: AroundPage = { lost: false, place: 'pc', page: 'start' };
const told = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => linesOf(start(more), { ...pc, ...at });
const ids = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => told(more, at).map((l) => l.id);
const presses = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => told(more, at).flatMap((l) => l.actions.map((a) => [a.press, a.args ?? null]));

const all = { ...changed, ...noBackup, ...closing('closing', working), ...newer, ...crashed };

test('the countdown is first, what needs an answer is next, and the news come last', () => {
  assert.deepEqual(ids(all), ['app', 'backup', 'closing', 'update', 'crash']);
  assert.deepEqual(ids({ ...all, ...closing('countdown', [], 8) }), ['count', 'app', 'backup', 'update', 'crash']);
  // Only Start asks about the news, and a backup never comes between the pilot and the flight.
  assert.deepEqual(ids(all, { page: 'settings' }), ['app', 'backup', 'closing', 'update']);
  assert.deepEqual(ids(all, { page: 'flight' }), ['app', 'closing']);
  assert.deepEqual(ids(all, { page: 'firstRun' }), []);
  assert.deepEqual(ids({}), []);
});

test('a lost core: only that is said, and at a flight its own sentence says it', () => {
  const [only, ...rest] = told(all, { lost: true });
  assert.match(lineText(only), /^wayPoint isn't answering\./);
  assert.deepEqual([only.actions, rest], [[], []]);
  assert.deepEqual(ids(all, { lost: true, page: 'flight' }), []);
});

test('B1-R1: a lost core that could not save the flight says so once, after that what stands there may be old', () => {
  const old = "wayPoint isn't answering. What you see may be old.";
  for (const [problem, says] of [
    ['', "wayPoint can't save the flight. It keeps trying."], ['store-unreadable', "wayPoint can't use the flight file. Nothing is being saved."],
    ['backups-unavailable', "wayPoint can't read your backups. Your flights file is missing, and nothing is being saved. Another program may be holding the backups. Close it, or restart wayPoint."],
  ] as const) for (const page of ['start', 'flows', 'logbook', 'settings', 'events'] as const) {
    // Its backup has no line without the core, so it takes nothing away here.
    const said = linesOf(unsaved(start({ ...all, ...damaged }), problem), { ...pc, page, lost: true }).map(lineText);
    assert.deepEqual(said, [`${old} ${says}`], `${page}, ${problem}`);
  }
  for (const page of ['start', 'flows', 'logbook', 'settings', 'events', 'debrief'] as const) assert.deepEqual(told({}, { page, lost: true }).map(lineText), [old], page);
  // The sentence of a flight and of a debrief says it there.
  assert.deepEqual(linesOf(unsaved(start()), { ...pc, page: 'debrief', lost: true }).map(lineText), [old]);
  assert.deepEqual(linesOf(unsaved(load('vatsim-cruise')), { ...pc, page: 'flight', lost: true }), []);
});

test('risk 2: on a phone and in the tablet an app, a backup and an update have no press', () => {
  assert.deepEqual(presses({ ...changed, ...noBackup, ...newer }), [
    ['app.answer', { key: 'n1', start: true }], ['app.answer', { key: 'n1', start: false }], ['set.backup.again', null], ['set.backup.leave', null], ['update.press', { press: 'install' }], ['update.press', { press: 'later' }],
  ]);
  for (const page of ['start', 'settings', 'flows', 'logbook', 'debrief'] as const) assert.deepEqual(presses({ ...changed, ...noBackup, ...newer }, { place: 'device', page }), []);
  assert.deepEqual(presses({ ...failed, ...damaged }, { place: 'device' }), []);
  for (const line of told({ ...changed, ...noBackup }, { place: 'device' })) assert.match(lineText(line), /Answer on the PC\.$/);
  assert.deepEqual(told(newer, { place: 'device' }).map((l) => [l.id, l.actions]), [['update', []]]);
});

test('the update: newer, by hand, not gone through, on its way and ready', () => {
  const [line] = told(notThrough);
  assert.deepEqual([line.tone, /It could not be put in from here\./.test(lineText(line))], ['caution', true]);
  const [work] = told(installing);
  assert.deepEqual([work.act, work.work, work.actions], ['act.update', true, []]);
  assert.deepEqual(presses(ready), [['update.press', { press: 'install' }]]);
  assert.match(told(byHand)[0].actions[0].href!, /^https:\/\/github\.com\/.*\/releases\/latest$/);
});

test('a newer wayPoint is named in Flows, the Logbook and Settings without a press, and not while a flight is open', () => {
  for (const page of ['flows', 'logbook', 'settings'] as const) for (const [update, says] of [[newer, /^wayPoint .* is out$/], [ready, /^Version .* is ready$/]] as const) {
    const [line, ...rest] = told(update, { page });
    assert.match(lineText(line), says);
    assert.deepEqual([line.actions, rest], [[], []]);
  }
  assert.deepEqual(ids(installing, { page: 'settings' }), []);
  assert.deepEqual(ids(newer, { page: 'debrief' }), []);
  assert.deepEqual(linesOf({ ...load('vatsim-cruise'), ...newer } as Snapshot, { ...pc, page: 'logbook' }).filter((l) => l.id === 'update'), []);
});

test('a flight that was interrupted says that it can not be saved, an open one has its own sentence for it', () => {
  const failing = (s: Snapshot, problem: string | null): Snapshot => ({ ...s, backup: { state: 'replacing' }, recorder: { ...s.recorder, state: 'failed', problem } }) as Snapshot, flight = { ...pc, page: 'flight' } as const;
  for (const [problem, says] of [[null, /can't save the flight/], ['store-unreadable', /can't use the flight file/], ['backups-unavailable', /can't read your backups/]] as const) {
    assert.match(linesOf(failing(load('interrupted-restart'), problem), flight).map(lineText).join(), says);
    assert.deepEqual(linesOf(failing(load('vatsim-cruise'), problem), flight).filter((l) => l.id === 'recorder'), []);
  }
});

test('closing: only what the core tells, and each app with its own state and why', () => {
  const [line] = told(closing('closing', working));
  assert.deepEqual([line.act, line.work, line.apps], ['act.closing', true, [{ label: 'Example Tracker', text: 'Closing' }, { label: 'Example Weather', text: "Waits: its flight isn't reported yet" }]]);
  assert.deepEqual(told(closing('left', leftOpen))[0].title, 'Still open: Example Weather.');
  assert.deepEqual(presses(closing('held')), [['close.keep', { round: 3 }]]);
  assert.deepEqual(presses(closing('flightCantTell')), []);
});

test('risk 4: names come from the catalogue, else a plain word stands there, and a name is text', () => {
  const left = load('closing-left-open'), title = () => linesOf(left, { ...pc, page: 'settings' })[0].title;
  // The shipped catalogue: what today's line says.
  assert.equal(title().replace(/\.$/, ''), closingBanner(left, false, () => {})!.title.replace(/\.$/, ''));
  const shipped = wholeCatalogue(), page = shipped.page!;
  const invented: PluginCatalogue = { ...shipped, plugins: shipped.plugins.map((p) => ({ ...p, name: `Example ${p.id}` })) };
  learn(invented);
  assert.equal(title(), 'Still open: Example pegasus, Example activeSky.');
  learn({ plugins: shipped.plugins.filter((p) => p.id !== 'activeSky'), page: { ...page, tiles: page.tiles.filter((t) => t.id !== 'activeSky'), about: page.about.filter((a) => a.id !== 'activeSky') } });
  assert.doesNotMatch(title(), /activeSky|undefined|null/);
  assert.match(title(), /, an? \w+\.$/);
  for (const none of [null, { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } as never }]) {
    learn(none);
    assert.doesNotMatch(title(), /pegasus|activeSky|undefined|null/i);
    assert.match(linesOf(left, pc)[0].apps![0].label, /^\p{Lu}/u);
  }
});
