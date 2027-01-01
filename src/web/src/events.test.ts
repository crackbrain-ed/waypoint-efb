import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import {
  airlineState, atcWords, eventsStates, firstMatching, networkFor, passLines, periodWords, readTime, relevant, rowBadges, servedAirports, startsWords, type AirlineEvent, type EventsAt, type EventsView,
  type NetworkEvent,
} from './events.ts';
import './testing/plugins.ts';

Object.assign(globalThis, { __TABLET__: false });
const NOW = '2026-01-10T10:00:00Z';

const net = (id: number, airports: string[], start: string, end: string): NetworkEvent => ({
  id, type: 'Event', name: `Invented ${id}`, link: `https://events.example.com/${id}`, airports, routes: [], start, end, description: null,
});
const own = (patch: Partial<AirlineEvent>): AirlineEvent => ({
  id: '1', name: 'Invented Horizons', kind: 'event', points: 2500, start: '2026-01-10T09:00:00Z', end: '2026-01-10T15:00:00Z',
  airports: ['XEXD'], connected: [], networks: [], flightTime: null, link: null, vatsimRequired: false, ...patch,
});
const view = (patch: Partial<EventsView> = {}): EventsView => ({
  now: NOW,
  airline: { at: 'ready', readAt: NOW, events: [own({}), own({ id: '2', name: 'Focus on Example Harbour', kind: 'focus', points: 100, airports: ['XEXB'], connected: ['XEXA'], start: '2026-01-01T00:00:00Z', end: '2026-02-01T00:00:00Z' })] },
  networkAt: 'ready', networkReadAt: NOW,
  network: [net(1, ['XEXB'], '2026-01-10T09:00:00Z', '2026-01-10T13:00:00Z'), net(2, ['XEXD'], '2026-01-10T10:40:00Z', '2026-01-10T14:00:00Z'),
    net(3, ['XQQA'], '2026-01-10T10:30:00Z', '2026-01-10T12:00:00Z')],
  atc: { XEXA: ['TWR', 'APP'] },
  places: { XEXA: [-35, -25], XEXB: [-30.5, -17] },
  ...patch,
});
const served = new Set(['XEXA', 'XEXB', 'XEXD']);

test('a VATSIM event counts when it is on now or starts within two hours', () => {
  assert.equal(relevant(net(1, [], '2026-01-10T12:00:00Z', '2026-01-10T13:00:00Z'), NOW), true);
  assert.equal(relevant(net(1, [], '2026-01-10T12:01:00Z', '2026-01-10T13:00:00Z'), NOW), false);
  assert.equal(relevant(net(1, [], '2026-01-10T08:00:00Z', '2026-01-10T09:59:00Z'), NOW), false);
  assert.equal(startsWords({ start: '2026-01-10T10:40:00Z', end: null }, NOW), 'starts in 40 min');
  assert.equal(startsWords({ start: '2026-01-10T09:00:00Z', end: '2026-01-10T13:00:00Z' }, NOW), 'on now');
  assert.equal(periodWords({ start: '2026-01-10T17:00:00Z', end: '2026-01-10T21:00:00Z' }), '17:00–21:00Z');
  assert.equal(periodWords({ start: '2026-01-01T00:00:00Z', end: '2026-02-01T00:00:00Z' }), '1 Jan – 1 Feb');
  assert.equal(periodWords({ start: null, end: null }), null);
});

test('only the events at an airport the airline serves matter, unless all are asked for', () => {
  assert.deepEqual(networkFor(view(), served, false).map((e) => e.id), [1, 2]);
  assert.deepEqual(networkFor(view(), served, true).map((e) => e.id), [1, 2, 3]);
  // Without an airline: the logbook's and the plan's airports.
  const fallback = servedAirports([], null, [{ from: 'XQQB', to: 'XQQA' } as never], null);
  assert.deepEqual(networkFor(view(), fallback, false).map((e) => e.id), [3]);
  assert.deepEqual(networkFor(null, served, true), []);
});

test('a row gets the airline’s badges first, then VATSIM’s, by ICAO and the departure', () => {
  const toB = rowBadges('XEXA', 'XEXB', '2026-01-10T10:05:00Z', view(), true, served);
  assert.deepEqual(toB.map((b) => [b.kind, b.words]), [['focus', 'Focus +100'], ['vatsim', 'VATSIM event']]);
  assert.match(toB[1].title, /Invented 1 · 09:00–13:00Z/);
  const toD = rowBadges('XEXA', 'XEXD', '2026-01-10T11:40:00Z', view(), true, served);
  assert.deepEqual(toD.map((b) => b.kind), ['event', 'focus', 'vatsim'].filter((k) => k !== 'focus'));
  // Offline: no VATSIM badge; after the event's period, no event badge.
  assert.deepEqual(rowBadges('XEXA', 'XEXD', '2026-01-10T16:00:00Z', view(), false, served), []);
  // A period that can't be read gives no badge: never a guess.
  const unread = view({ airline: { at: 'ready', readAt: NOW, events: [own({ start: null, end: null })] } });
  assert.deepEqual(rowBadges('XEXA', 'XEXD', NOW, unread, false, served), []);
});

test('the chips put the matching flights first and keep the rest in order', () => {
  const rows = ['XEXB', 'XEXC', 'XEXD'];
  const badges = (to: string) => rowBadges('XEXA', to, NOW, view(), true, served);
  assert.deepEqual(firstMatching(rows, badges, 'events'), ['XEXD', 'XEXB', 'XEXC']);
  assert.deepEqual(firstMatching(rows, badges, 'focus'), ['XEXB', 'XEXC', 'XEXD']);
  assert.deepEqual(firstMatching(rows, badges, null), rows);
});

test('the pass says the airline’s event, its restriction offline, the VATSIM event and ATC', () => {
  const online = passLines('XEXA', 'XEXD', '2026-01-10T11:40:00Z', view({ airline: { at: 'ready', readAt: NOW, events: [own({ vatsimRequired: true, networks: ['VATSIM'] })] } }), true, served);
  assert.deepEqual(online.map((l) => l.words), [
    'Event · Invented Horizons · +2500 points · VATSIM required · 09:00–15:00Z',
    'Event at XEXD · Invented 2 · 10:40–14:00Z',
    'ATC online: XEXA TWR, APP · XEXD none',
  ]);
  const offline = passLines('XEXA', 'XEXD', '2026-01-10T11:40:00Z', view({ airline: { at: 'ready', readAt: NOW, events: [own({ vatsimRequired: true })] } }), false, served);
  assert.deepEqual(offline.map((l) => l.kind), ['airline', 'restriction']);
  assert.equal(offline[1].words, 'Counts for Invented Horizons only on VATSIM');
  assert.equal(atcWords(['XEXA'], null), 'No connection to VATSIM.');
  assert.deepEqual(passLines('XEXA', 'XEXD', NOW, null, true, served), []);
});

const state = (patch: Partial<EventsView['airline']>, more: Partial<Parameters<typeof airlineState>[0]> = {}) => airlineState({
  view: view({ airline: { ...view().airline, ...patch } }), name: 'Example Air', connected: true, reads: true, flightOpen: false, signedIn: false, refused: null, ...more,
});

test("every state of a reading in the core has its words, and only a reading that worked says there are none", () => {
  const source = readFileSync(new URL('../../WayPoint.Core/Events/NetworkEvents.cs', import.meta.url), 'utf8');
  const names = source.match(/enum EventsAt\s*\{([^}]*)\}/)![1].split(',').map((n) => n.trim()).filter(Boolean).map((n) => n[0].toLowerCase() + n.slice(1));
  assert.ok(names.length >= 8);
  assert.deepEqual(Object.keys(eventsStates).sort(), [...names].sort());
  for (const at of names as EventsAt[]) {
    const said = state({ at, readAt: null, events: [] })!;
    assert.ok(said.words.length > 0, at);
    assert.equal(/no events/.test(said.words), at === 'ready', at);
    assert.doesNotMatch(said.words, /can.t tell/i);
    // Each failed state has a press; while it reads, or has read, there is none.
    assert.equal(said.presses.length > 0, at !== 'reading' && at !== 'ready', at);
  }
});

test('the words of the airline’s events are the plan’s', () => {
  const none = { readAt: null, events: [] };
  const all: [EventsAt, string, string[]][] = [
    ['reading', "Reading Example Air's events in vAMSYS", []],
    ['ready', 'Example Air has no events on now.', []],
    ['none', 'Not read yet.', ['read']],
    ['signedOut', "You're signed out of vAMSYS.", ['signIn']],
    ['unreadable', "vAMSYS's events were not read.", ['again', 'open']],
    ['noAnswer', "vAMSYS didn't answer.", ['again']],
    ['chooseAirline', 'vAMSYS asks which airline.', ['window']],
    ['robotCheck', 'vAMSYS asks whether you are a person.', ['window']],
    ['noticesFirst', 'vAMSYS has NOTAMs you must read first.', ['notices']],
    ['noWindow', "wayPoint can't open its own window on this PC. Your airline's events are not read.", ['open']],
    ['notInUse', "Your airline's plugin is not working.", ['open']],
  ];
  for (const [at, words, presses] of all) assert.deepEqual(state({ at, ...none }), { words, presses, ...(at === 'reading' ? { reads: true } : {}) }, at);
  for (const readAt of [null, '2026-01-10T09:02:00Z']) for (const [notices, many] of [[3, '3 NOTAMs'], [1, '1 NOTAM'], [undefined, 'NOTAMs']] as const)
    assert.equal(state({ at: 'noticesFirst', readAt, events: [] }, { notices })!.words, `${readAt ? 'No newer list: ' : ''}vAMSYS has ${many} you must read first.`);
  assert.equal(state({ at: 'ready', ...none }, { name: null })!.words, 'Your airline has no events on now.');
  assert.deepEqual(state({}, { connected: false }), { words: "Connect vAMSYS to see your airline's events.", presses: ['connect'] });
  assert.deepEqual(state({}, { reads: false })!.presses, ['flows']);
  assert.deepEqual(state({}, { flightOpen: true }), null);
  assert.deepEqual(state({ ...none }, { flightOpen: true }), { words: 'vAMSYS is read again after this flight.', presses: [] });
  // The list says it itself.
  assert.equal(state({}), null);
  // Held, and the new reading failed.
  assert.deepEqual(state({ at: 'noAnswer', readAt: '2026-01-10T09:02:00Z' }),
    { words: "No newer list: vAMSYS didn't answer.", presses: ['again'] });
  assert.deepEqual(state({ at: 'signedOut', readAt: '2026-01-09T22:10:00Z' }),
    { words: "No newer list: you're signed out of vAMSYS.", presses: ['signIn'] });
  assert.deepEqual(state({ at: 'unreadable', readAt: '2026-01-10T09:02:00Z' }),
    { words: "No newer list: wayPoint doesn't know this page of vAMSYS.", presses: ['again', 'open'] });
  assert.equal(state({ at: 'noWindow', readAt: '2026-01-10T09:02:00Z' })!.words, "No newer list: wayPoint can't open its own window on this PC.");
  // Its plugin is off: the core's sentence, and nothing that reads.
  const off = 'Example Air stopped answering. It is off until wayPoint restarts.';
  assert.deepEqual(state({ at: 'notInUse', off, ...none }), { words: off, presses: ['open'] });
  assert.deepEqual(state({ at: 'notInUse', off, readAt: '2026-01-10T09:02:00Z' }),
    { words: off, presses: ['open'] });
  // Signed in since.
  assert.deepEqual(state({ at: 'signedOut', ...none }, { signedIn: true })!.presses, ['read']);
  const limit = 'wayPoint stopped at its own limit for vAMSYS. It can read the rest at 11:00Z.';
  // Nothing was read: the wait stands here, and nothing to press until the time. Read before: it stands in the read line alone.
  assert.deepEqual(state({ at: 'limited', limit, ...none }, { waits: limit }), { words: limit, presses: [] });
  assert.deepEqual(state({ at: 'unreadable', ...none }, { waits: limit })!.presses, ['open']);
  assert.deepEqual(state({ at: 'limited', limit, ...none }), { words: 'Not read yet.', presses: ['read'] });
  assert.equal(state({ at: 'limited', limit }, { waits: limit }), null);
  assert.equal(state({ at: 'reading' }), null);
});

test('a reading of another day is said with its date', () => {
  assert.equal(readTime('2026-01-10T00:01:00Z', NOW), '00:01Z');
  assert.equal(readTime('2025-12-19T22:10:00Z', NOW), '19 Dec 22:10Z');
});
