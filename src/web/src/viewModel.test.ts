import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Interruption, Snapshot, StageId, Value } from './state.ts';
import {
  closingBanner,
  altitudeText, ask, banners, cantTell, durationText, formatAge, formatTime, navFoot, positionText, recorderLine, stageRail, staleWords,
  verticalSpeedText, windText, stageName } from './viewModel.ts';

const now = '2026-01-10T11:00:00+00:00';
const ok = (value: Value['value'], state: Value['state'] = 'ok'): Value => ({ value, state, at: '2026-01-10T10:59:58+00:00', reason: null });

function snapshot(change: Partial<Snapshot> = {}): Snapshot {
  return {
    now,
    source: 'real',
    sim: { state: 'running', name: 'MSFS 2024', since: now, lastSampleAt: now, flightLoaded: true, mainMenu: false },
    stage: { id: 'climb', since: '2026-01-10T10:20:00Z', reason: null },
    flight: {
      id: 'a', status: 'open', startedAt: now, endedAt: null, interruption: null,
      figures: {
        readable: true, offBlocksAt: null, takeOffAt: null, landedAt: null, onBlocksAt: null, distanceNm: null,
        trackDeg: null, approachLowestFt: null, touchdown: null, fuelUsedKg: null,
      },
      profile: { points: [], gaps: [] },
      stages: [
        { id: 'prepare', at: null, repeat: false },
        { id: 'climb', at: '2026-01-10T10:20:00Z', repeat: false },
      ],
    },
    values: { altitude: ok(12000), pressureAltitude: ok(12000) },
    recorder: { state: 'recording', lastSavedAt: '2026-01-10T10:59:57+00:00', problem: null },
    ...change,
  };
}

const interrupted = (change: Partial<Interruption> = {}) =>
  snapshot({
    flight: {
      ...snapshot().flight!, status: 'interrupted',
      interruption: {
        cause: 'simClosed', at: '2026-01-10T10:46:00Z', recordingSince: null, stageBefore: 'cruise',
        resumeWaiting: false, onEnd: 'nothing', keptSince: null, keptFlights: 0, droppedSince: null, lastSeen: null, ...change,
      },
    },
  });

const off = () =>
  snapshot({
    sim: { state: 'off', name: null, since: now, lastSampleAt: null, flightLoaded: false, mainMenu: false },
    stage: { id: null, since: null, reason: 'simOff' },
    flight: null,
    values: { altitude: { value: null, state: 'unavailable', at: null, reason: 'simOff' } },
    recorder: { state: 'idle', lastSavedAt: null, problem: null },
  });

test('rail: done, never seen, current and upcoming', () => {
  const rail = stageRail(snapshot());
  assert.deepEqual(rail.slice(0, 4).map((e) => [e.state, e.fact]), [
    ['done', 'Time not recorded'],
    ['gap', 'Not recorded'],
    ['current', 'Since 10:20Z'],
    ['upcoming', null],
  ]);
});

test('rail: a climb after a go-around is not Take-off', () => {
  const s = snapshot({ stage: { id: 'cruise', since: null, reason: null } });
  s.flight!.stages = [{ id: 'approach', at: now, repeat: false }, { id: 'climb', at: now, repeat: true }, { id: 'cruise', at: null, repeat: false }];
  const rail = stageRail(s);
  assert.equal(rail[2].fact, 'Started 11:00Z');
  assert.deepEqual([rail[5].state, rail[5].fact], ['done', 'Below 3,000 ft 11:00Z']);
});

test('rail: stages flown before a go-around stay done, unflown ones upcoming', () => {
  const s = snapshot({ stage: { id: 'climb', since: now, reason: null } });
  s.flight!.stages = (['cruise', 'descent', 'approach', 'climb'] as const).map((id) => ({ id, at: now, repeat: false }));
  assert.deepEqual(stageRail(s).slice(3).map((e) => [e.id, e.state]), [
    ['cruise', 'done'], ['descent', 'done'], ['approach', 'done'], ['taxiIn', 'upcoming'], ['onStand', 'upcoming'],
  ]);
});

test('rail: a finished approach, and on stand when the sim has closed', () => {
  const done = snapshot({ stage: { id: 'taxiIn', since: now, reason: null } });
  done.flight!.stages = [{ id: 'approach', at: now, repeat: false }];
  assert.equal(stageRail(done)[5].fact, 'Below 3,000 ft 11:00Z');
  const parked = off();
  parked.flight = { ...snapshot().flight!, status: 'completed', stages: [{ id: 'onStand', at: now, repeat: false }] };
  assert.deepEqual([stageRail(parked, 'onStand')[7].state, stageRail(parked, 'onStand')[7].fact], ['current', 'Since 11:00Z']);
});

test('rail: on stand reads Since, and can\'t tell has no current entry', () => {
  assert.equal(stageRail(snapshot({ stage: { id: 'onStand', since: now, reason: null } }))[7].fact, 'Since 11:00Z');
  assert.ok(stageRail(off()).every((e) => e.state === 'upcoming'));
  assert.equal(cantTell(off()), "Stage not known · MSFS isn't running");
  assert.equal(cantTell(snapshot()), null);
});

test('formats', () => {
  assert.equal(formatTime('2026-01-10T20:46:59+00:00'), '20:46Z');
  assert.equal(formatAge('2026-01-10T10:20:00Z', now), '40 min ago');
  assert.equal(formatAge('2026-01-10T08:30:00Z', now), '2 h ago');
  assert.equal(formatAge('2026-01-08T21:14:00Z', now), '8 Jan, 21:14Z');
  assert.equal(formatAge('2026-01-10T11:00:30Z', now), 'just now');
  // N3.1: under a minute nothing counts up.
  assert.deepEqual(['2026-01-10T10:59:01Z', '2026-01-10T10:59:00Z'].map((at) => formatAge(at, now)), ['just now', '1 min ago']);
  assert.deepEqual(altitudeText(35000, 35210), { text: 'FL350', unit: '' });
  assert.deepEqual(altitudeText(17999, 17999), { text: '17,999', unit: 'ft' });
  assert.deepEqual(altitudeText(null, -50), { text: '50', unit: 'ft below sea level' });
  assert.deepEqual(verticalSpeedText(-1820), { word: 'Descending', text: '1,800', unit: 'ft/min' });
  assert.equal(verticalSpeedText(99).word, 'Level');
  assert.equal(windText(250, 8), '250° 8 kt');
  assert.deepEqual([durationText(42 * 60000), durationText(65 * 60000)], ['42 min', '1 h 05 min']);
  assert.deepEqual([staleWords('Stale', 59), staleWords('Stale', 60), staleWords('Paused', 360)], ['Stale', 'Stale, 1 min', 'Paused, 6 min']);
  assert.equal(positionText(48.2067, 14.085), 'N48°12.4′ E014°05.1′');
  assert.equal(positionText(-35, -25.99999), 'S35°00.0′ W026°00.0′');
});

test('sim foot and recorder line', () => {
  assert.equal(navFoot(off()).state, 'Off');
  assert.equal(navFoot(snapshot()).state, 'Running');
  const sim = (change: Partial<Snapshot['sim']>) => navFoot(snapshot({ sim: { ...snapshot().sim, ...change } }));
  assert.equal(sim({ flightLoaded: false }).state, 'Running');
  assert.deepEqual([sim({ flightLoaded: false, mainMenu: true }).state, sim({ mainMenu: true }).status], ['Main menu', 'idle']);
  assert.equal(sim({ state: 'noData' }).status, 'stale');
  assert.equal(navFoot(snapshot({ sim: { ...snapshot().sim, state: 'paused' } })).state, 'Paused');
  assert.equal(recorderLine(snapshot()), 'Tracking · saved just now');
  assert.equal(recorderLine(snapshot({ recorder: { state: 'waiting', lastSavedAt: '2026-01-10T10:46:00Z', problem: null } })),
    'Waiting for sim data · saved to 10:46Z');
  assert.equal(recorderLine(snapshot({ recorder: { state: 'failed', lastSavedAt: null, problem: null } })), 'Not saving');
});

test('at most two banners', () => {
  const s = snapshot({ sim: { ...snapshot().sim, state: 'noData' }, recorder: { state: 'failed', lastSavedAt: null, problem: null } });
  assert.equal(banners(s, false).length, 2);
  assert.equal(banners(s, true)[0].title, "wayPoint isn't answering");
});

test('the question: title per cause, waiting line and what End does', () => {
  assert.equal(ask(interrupted())!.title, 'MSFS stopped at 10:46Z');
  assert.equal(ask(interrupted({ cause: 'coreRestart' }))!.title, 'wayPoint was closed at 10:46Z');
  assert.equal(ask(interrupted({ cause: 'flightReplaced' }))!.title, 'The flight in MSFS changed at 10:46Z');
  const since = '2026-01-10T10:55:00Z';
  assert.deepEqual(ask(interrupted())!.consequences, []);
  assert.deepEqual(ask(interrupted({ recordingSince: since, onEnd: 'dropped' }))!.consequences,
    ['What was recorded since 10:55Z is dropped.']);
  assert.deepEqual(ask(interrupted({ recordingSince: since, onEnd: 'newFlight', keptSince: since, keptFlights: 1 }))!.consequences,
    ['What was recorded since 10:55Z stays as a new flight.']);
  assert.equal(ask(snapshot()), null);
});

test('no dash or minus sign in any text', () => {
  const samples = [snapshot(), off(), interrupted({ recordingSince: now, onEnd: 'newFlight' })];
  samples[0].values = { altitude: ok(-20), pressureAltitude: ok(-20), verticalSpeed: ok(-900), fuel: ok(5000), heading: ok(-10) };
  const text = JSON.stringify(samples.map((s) => [
    stageRail(s).map((e) => [e.name, e.fact]), navFoot(s), recorderLine(s), banners(s, true), ask(s), cantTell(s),
  ]));
  assert.doesNotMatch(text, /[–—−]| - |-\d/);
});

test('the confirm names every new flight and what is dropped', () => {
  const consequences = ask(interrupted({
    recordingSince: '2026-01-10T10:50:00Z', onEnd: 'newFlight', keptSince: '2026-01-10T10:55:00Z', keptFlights: 2,
    droppedSince: '2026-01-10T10:50:00Z',
  }))!.consequences;
  assert.match(consequences.join(' '), /since 10:55Z stays as 2 new flights\. The rest recorded since 10:50Z is dropped\./);
});

test('a flight file that cannot be used is not said to be retried', () => {
  for (const problem of ['store-newer', 'store-unreadable']) {
    const [banner] = banners(snapshot({ recorder: { state: 'failed', lastSavedAt: null, problem } }), false);
    assert.equal(banner.body, 'Nothing is being saved.');
    assert.equal(banner.title, "wayPoint can't use the flight file");
  }
  const [busy] = banners(snapshot({ recorder: { state: 'failed', lastSavedAt: null, problem: 'store-unavailable' } }), false);
  assert.equal(busy.body, 'It keeps trying.');
});

test('a stage the page does not know has no name', () => {
  assert.equal(stageName('x' as StageId), null);
});

test("an app left open is named by its own name, not by a tool's", () => {
  const closing = { state: 'left' as const, round: 1, secondsLeft: null, tools: [{ id: 'x-1', name: 'Example Tool', state: 'leftOpen' as const, why: 'noWindow' as const }] };
  const line = closingBanner({ closing } as unknown as Snapshot, false, () => {})!;
  assert.equal(line.title, 'Still open: Example Tool');
  assert.match(line.body, /^Example Tool: has no window/);
});
