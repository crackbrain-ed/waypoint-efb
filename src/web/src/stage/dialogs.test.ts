// The model of "More" and of its two dialogs, and the lines that name a product: with the shipped catalogue they read as on the page of today.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { PluginCatalogue } from '../state.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { booked } from '../testing/moreViews.ts';
import { load } from '../testing/snapshots.ts';
import { learn } from '../tools.ts';
import { answers } from '../testing/wire.ts';
import type { Snapshot, StageId } from '../state.ts';
import { countdownOf, endingOf, moreOf, questionOf } from './dialogs.ts';

learn(wholeCatalogue());
after(() => learn(wholeCatalogue()));
const end = (s = booked()) => questionOf(s, { kind: 'end', flight: s.flight!.id }).limits.at(-1)!.text;
const named = () => [end()];

test('risk 3: with the shipped catalogue the line reads as before, letter for letter', () => {
  assert.equal(end(), 'MSFS, vPilot and Pegasus. wayPoint presses nothing there: disconnect and end the flight there yourself.');
});

test('without an airline no tracker is named, and offline no client', () => {
  assert.equal(end(load('vatsim-cruise')), 'MSFS and vPilot. wayPoint presses nothing there: disconnect there yourself.');
  assert.equal(end(load('climb-by-itself')), 'MSFS and vPilot. wayPoint presses nothing there: disconnect there yourself.');
  assert.equal(end(load('plan-cruise')), 'MSFS. wayPoint presses nothing there.');
});

test('risk 3: no catalogue, an empty one, and one without a plugin leave plain words, never a gap', () => {
  const empty = { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } } as unknown as PluginCatalogue;
  for (const catalogue of [null, empty]) {
    learn(catalogue);
    for (const line of named()) assert.doesNotMatch(line, /undefined|null|[{}]|vPilot|Pegasus|VATSIM|SimBrief|vAMSYS|  /, line);
  }
  const whole = wholeCatalogue(), id = whole.page!.about.find((a) => a.role === 'tracker')!.id;
  learn({ plugins: whole.plugins.filter((p) => p.id !== id), page: { ...whole.page!, about: whole.page!.about.filter((a) => a.id !== id) } });
  assert.match(end(), /^MSFS, vPilot and (?!Pegasus)\S+/);
  learn(wholeCatalogue());
});

test('one way out of a flight at a time, and none once it is over', () => {
  let cancels = 0, ends = 0;
  for (const [name, body] of answers().live) {
    const s = body as Snapshot, way = endingOf(s);
    if (way?.kind === 'cancel') { cancels++; assert.equal(s.flight!.canCancel, true, name); }
    assert.equal(way?.kind === 'tonight', !!s.flight?.atGate && s.flight.status === 'open', name);
    if (way?.kind === 'end') { ends++; assert.ok(s.flight!.status === 'open' && !s.flight!.canCancel, name); }
    if (!way && s.flight) assert.notEqual(s.flight.status, 'open', name);
    // It reads every answer of the core, and nothing in it is a word of the program.
    assert.doesNotMatch(JSON.stringify(moreOf(s, false)), /undefined|NaN|Invalid/, name);
  }
  assert.ok(cancels > 3 && ends > 3);
  assert.equal(moreOf(load('vatsim-cruise'), true).ending, null, 'not while the core is lost');
});

test('a flight that was put away is in nothing of "More"', () => {
  const s = booked(), flight = s.flight!;
  Object.assign(flight, { status: 'completed', closed: false });
  const none = moreOf({ ...s, flight: null }, false);
  assert.notDeepEqual(moreOf(s, false), none);
  flight.closed = true;
  assert.deepEqual(moreOf(s, false), none);
});

test('a closed ask says whether it was done or skipped, and when', () => {
  const s = load('vatsim-cruise'), [first, second, third] = s.flight!.asks!;
  Object.assign(first, { state: 'skipped', closedAt: '2026-01-10T10:01:00Z' });
  Object.assign(second, { state: 'done', closedAt: '2026-01-10T10:02:00Z' });
  Object.assign(third, { state: 'seen', closedAt: '2026-01-10T10:03:00Z' });
  assert.deepEqual(moreOf(s, false).asks!.rows.slice(0, 3).map((r) => r.text), ['Skipped 10:01Z', 'Done 10:02Z', 'Seen by wayPoint 10:03Z']);
});

test('the record has each stage ahead when the line expects it: the plan\'s before its off blocks, about and as late as the flight after that', () => {
  const ahead = (name: 'vatsim-ready' | 'vatsim-taxi-out' | 'vatsim-cruise', now: string, off?: string) => { const s = load(name); s.now = `2026-01-10T${now}:00Z`; s.flight!.weather!.arrival!.atLanding = undefined; if (off) s.flight!.figures.offBlocksAt = `2026-01-10T${off}:00Z`; return moreOf(s, false).record!.rows.flatMap((r) => (/Z$/.test(r.text ?? '') && /, (plan|about) /.test(r.text!) ? [r.text] : [])); };
  assert.deepEqual(ahead('vatsim-ready', '10:01'), ['Off blocks, plan 10:03Z', 'Take-off, plan 10:08Z', 'Top of climb, plan 10:20Z', 'Top of descent, plan 10:28Z', 'Landing, plan 10:43Z', 'On blocks, plan 10:47Z']);
  assert.deepEqual(ahead('vatsim-ready', '10:33'), ['Off blocks, plan 10:03Z', 'Take-off, about 10:38Z', 'Top of climb, about 10:50Z', 'Top of descent, about 10:58Z', 'Landing, about 11:13Z', 'On blocks, about 11:17Z']);
  assert.deepEqual(ahead('vatsim-taxi-out', '10:34', '10:33'), ['Take-off, about 10:38Z', 'Top of climb, about 10:50Z', 'Top of descent, about 10:58Z', 'Landing, about 11:13Z', 'On blocks, about 11:17Z']);
  assert.deepEqual(ahead('vatsim-cruise', '10:24'), ['Top of descent, about 10:28Z', 'Landing, about 10:43Z', 'On blocks, about 10:47Z']);
});

test('the list of asks says which quiet it is', () => {
  const why = (name: 'vatsim-taxi-out' | 'vatsim-ready' | 'vatsim-cruise', running: boolean, rejected = running) => {
    const s = load(name);
    Object.assign(s.flight!, { quiet: true, ...(running && { afterRejected: true }), ...(rejected && { rejected: { began: null, ended: new Date(Date.parse(s.now) - (running ? 1 : 60) * 60000).toISOString() } }) });
    return moreOf(s, false).asks!.why;
  };
  const roll = 'Asks wait from lining up to 10,000 ft.', after = 'Asks wait for 5 minutes after a rejected take-off.';
  assert.deepEqual([why('vatsim-taxi-out', true), why('vatsim-ready', true), why('vatsim-cruise', true, false)], [after, after, after]);
  // The rejection stays told in the taxi out, its minutes do not.
  assert.deepEqual([why('vatsim-taxi-out', false, true), why('vatsim-taxi-out', false), why('vatsim-ready', false)], [roll, roll, roll]);
  const air = (id: StageId | null, before: StageId, minutes = 1) => {
    const s = load('vatsim-climb');
    s.stage.id = id;
    Object.assign(s.flight!, { quiet: true, stages: [{ id: before, at: null, repeat: false }, { id: 'climb', at: new Date(Date.parse(s.now) - minutes * 60000).toISOString(), repeat: true }] });
    return moreOf(s, false).asks!.why;
  };
  assert.deepEqual([air('climb', 'taxiOut'), air('climb', 'approach'), air('climb', 'approach', 5), air('cruise', 'approach'), air('cruise', 'taxiOut'), air('descent', 'taxiOut'), air(null, 'taxiOut')],
    [roll, 'Asks wait for 5 minutes after a go-around.', roll, 'Asks wait for 5 minutes after a go-around.', 'Asks wait below 3,000 ft.', 'Asks wait from 10,000 ft until off the runway.', undefined]);
});

test('the countdown names its press and what it is sent with', () => {
  const s = load('closing-countdown'), count = countdownOf(s, false)!;
  assert.equal(count.press, 'close.keep');
  assert.equal(typeof (count.args as { round: number }).round, 'number');
  assert.equal(countdownOf(load('vatsim-cruise'), false), null);
});
