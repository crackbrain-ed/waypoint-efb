import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import {
  atcWords, firstMatching, networkFor, passLines, periodWords, relevant, rowBadges, servedAirports, startsWords, type AirlineEvent, type EventsView,
  type NetworkEvent,
} from './events.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import { entry, planned } from './testing/start.ts';
import { frameFor, landPath, project } from './worldMap.ts';

after(close);
const tick = () => act(async () => {});
const NOW = '2026-01-10T10:00:00Z';

const net = (id: number, airports: string[], start: string, end: string): NetworkEvent => ({
  id, type: 'Event', name: `Invented ${id}`, link: `https://events.example.com/${id}`, airports, routes: [], start, end, description: null,
});
const own = (patch: Partial<AirlineEvent>): AirlineEvent => ({
  id: '1', name: 'Nordic Horizons', kind: 'event', points: 2500, start: '2026-01-10T09:00:00Z', end: '2026-01-10T15:00:00Z',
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
    'Event · Nordic Horizons · +2500 points · VATSIM required · 09:00–15:00Z',
    'Event at XEXD · Invented 2 · 10:40–14:00Z',
    'ATC online: XEXA TWR, APP · XEXD none',
  ]);
  const offline = passLines('XEXA', 'XEXD', '2026-01-10T11:40:00Z', view({ airline: { at: 'ready', readAt: NOW, events: [own({ vatsimRequired: true })] } }), false, served);
  assert.deepEqual(offline.map((l) => l.kind), ['airline', 'restriction']);
  assert.equal(offline[1].words, 'Counts for Nordic Horizons only on VATSIM');
  assert.equal(atcWords(['XEXA'], null), 'ATC online: can’t tell');
  assert.deepEqual(passLines('XEXA', 'XEXD', NOW, null, true, served), []);
});

test('the map projects degrees and frames the dots', () => {
  assert.deepEqual(project(0, 0), { x: 180, y: 80 });
  assert.ok(landPath.startsWith('M') && landPath.includes('Z'));
  const frame = frameFor([project(50, 8), project(52, 13)]);
  assert.ok(frame.w < 360 && frame.x <= 188 && frame.x + frame.w >= 193);
  assert.deepEqual(frameFor([]), { x: 0, y: 0, w: 360, h: 136 });
});

const airlineView = (): AirlineLists =>
  JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

async function fly(events: EventsView | null) {
  const lists = airlineView();
  lists.flights = [
    { ...lists.flights[0], to: 'XEXB', callsign: 'XAMPLE101', departs: '10:05', scheduledAt: '2026-01-10T10:05:00Z' },
    { ...lists.flights[1], to: 'XEXD', callsign: 'XAMPLE102', departs: '11:40', scheduledAt: '2026-01-10T11:40:00Z' },
  ];
  const snapshot: Snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  const answered = async () => lists;
  const page = render(snapshot, {
    lists: { read: answered, view: answered, show: answered, choose: answered, events: async () => events ?? Promise.reject(new Error('no')) },
  });
  await tick();
  await tick();
  return page;
}

test('Fly shows the badges, the chips, the pass lines and the events panel', async () => {
  const page = await fly(view());
  const badges = page.all('.fx-row .wp-event-badge').map((b) => b.textContent);
  assert.deepEqual(badges, ['Focus +100', 'VATSIM event', 'Event', 'VATSIM event']);
  assert.deepEqual(page.all('.fx-filters .fx-chip').map((c) => c.textContent), ['Focus', 'Events', 'Event + focus', 'Events now']);
  // "Events" puts XEXD first.
  page.click(page.all<HTMLButtonElement>('.fx-filters .fx-chip')[1]);
  assert.equal(page.all('.fx-row[role=radio] .fx-row__name b')[0].textContent, 'XEXD');
  page.click(page.all<HTMLButtonElement>('.fx-row[role=radio]')[0]);
  const lines = page.all('.wp-pass-events__line').map((l) => l.textContent);
  assert.equal(lines[0], 'Event · Nordic Horizons · +2500 points · 09:00–15:00Z');
  assert.ok(lines.some((l) => l === 'Event at XEXD · Invented 2 · 10:40–14:00Z'));
  // The panel: the airline's group, VATSIM's, the map with one dot per airport.
  page.click(page.find<HTMLButtonElement>('.fx-filters__open'));
  assert.ok(page.find('.wp-events[role=dialog]'));
  assert.deepEqual(page.all('.wp-events__group .fx-cap').map((c) => c.textContent), ['Example Air events', 'VATSIM events now']);
  assert.equal(page.all('.wp-events__spot').length, 1);
  assert.match(page.text('.wp-events'), /Not on the map: XEXD/);
  // An airport pressed filters the flights to and from it and closes the panel.
  page.click(page.all<HTMLButtonElement>('.wp-event-airport').find((b) => b.textContent === 'XEXB')!);
  assert.equal(page.all('.wp-events').length, 0);
  assert.deepEqual(page.all('.fx-list .fx-row[role=radio] .fx-row__name b').map((b) => b.textContent), ['XEXB']);
  page.unmount();
});

test('when nothing can be read, Fly shows no badge, chip or line', async () => {
  const page = await fly(null);
  assert.equal(page.all('.wp-event-badge').length, 0);
  assert.equal(page.all('.fx-filters').length, 0);
  page.click(page.all<HTMLButtonElement>('.fx-row[role=radio]')[0]);
  assert.equal(page.all('.wp-pass-events').length, 0);
  page.unmount();
});
