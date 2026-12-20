import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightScreen } from './flightScreen.ts';
import { fixItems } from './planScreen.ts';
import type { RoutePlace } from './state.ts';
import { load } from './testing/snapshots.ts';

test('nothing stands over a flight whose plan is as typed, or that has none', () => {
  for (const name of ['plan-make', 'plan-picked', 'plan-ready', 'plan-cruise', 'prepare'] as const) assert.equal(flightScreen(load(name)).section, null, name);
});

test('the line says where Open vAMSYS goes, also once wayPoint has booked', () => {
  const s = load('vamsys-aircraft-differs');
  s.flight!.checks = [{ id: 'tonights', state: 'differs', note: null, distanceNm: null }];
  s.flight!.plan!.from = 'XEXC';
  for (const window of [undefined, 'booked' as const]) {
    for (const a of s.flight!.asks ?? []) if (a.id === 'makePlan') a.window = window;
    assert.match(flightScreen(s).section!.line, /takes you back to your airline's site/);
  }
});

test('what differs is shown with both values, and with its one-press way out', () => {
  const to = flightScreen(load('plan-differs')).section!;
  assert.match(to.title, /Plan goes to XEXD\. You typed XEXB\./);
  assert.deepEqual(to.sides.map((s) => s.code), ['XEXD', 'XEXB']);
  const away = flightScreen(load('plan-wrong-airport')).section!;
  assert.match(away.title, /^Your aircraft is 148 nm from XEXA/);
  // Whatever SimBrief made since.
  const s = load('plan-differs');
  s.flight!.planRead!.latest = { ...s.flight!.planRead!.latest!, requestId: '900000077' };
  assert.ok(flightScreen(s).section!.actions.some((a) => a.what === 'useAirports'));
});

test('the waypoints as rows: the tops by name, without a time no minutes', () => {
  const fix = { ident: 'XAAAC', altitudeFt: 25000, distanceNm: 56.2, minutes: 9.4 };
  const items = fixItems({ upcoming: [fix, { ...fix, ident: 'TOD', altitudeFt: null, minutes: null }] } as unknown as RoutePlace);
  assert.deepEqual(items.map((i) => [i.name, i.note, i.when, i.min]), [['XAAAC', 'Plan FL250', '56 nm', '9 min'], ['Top of descent', 'On the plan route', '56 nm', undefined]]);
});
