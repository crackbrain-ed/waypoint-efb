import assert from 'node:assert/strict';
import { test } from 'node:test';
import { overFlight } from './planScreen.ts';
import { load } from './testing/snapshots.ts';

test('nothing stands over a flight whose plan is as typed, or that has none', () => {
  for (const name of ['plan-make', 'plan-picked', 'plan-ready', 'plan-cruise', 'prepare'] as const) assert.equal(overFlight(load(name)), null, name);
});

test('the line says where Open vAMSYS goes, also once wayPoint has booked', () => {
  const s = load('vamsys-aircraft-differs');
  s.flight!.checks = [{ id: 'tonights', state: 'differs', note: null, distanceNm: null }];
  s.flight!.plan!.from = 'XEXC';
  for (const window of [undefined, 'booked' as const]) {
    for (const a of s.flight!.asks ?? []) if (a.id === 'makePlan') a.window = window;
    assert.match(overFlight(s)!.line, /takes you back to your airline's site/);
  }
});

test('what differs is shown with both values, and with its one-press way out', () => {
  const to = overFlight(load('plan-differs'))!;
  assert.match(to.title, /Plan goes to XEXD\. You typed XEXB\./);
  assert.deepEqual(to.sides.map((s) => s.code), ['XEXD', 'XEXB']);
  const away = overFlight(load('plan-wrong-airport'))!;
  assert.match(away.title, /^Your aircraft is 148 nm from XEXA/);
  // Whatever SimBrief made since.
  const s = load('plan-differs');
  s.flight!.planRead!.latest = { ...s.flight!.planRead!.latest!, requestId: '900000077' };
  assert.ok(overFlight(s)!.actions.some((a) => a.what === 'useAirports'));
});
