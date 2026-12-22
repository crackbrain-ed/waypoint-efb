import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import {
  airlineState, atcWords, eventsStates, firstMatching, networkFor, passLines, periodWords, readTime, relevant, rowBadges, servedAirports, startsWords, type AirlineEvent, type EventsAt, type EventsView,
  type NetworkEvent,
} from './events.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { act, close, render, window } from './testing/dom.ts';
import { entry, planned } from './testing/start.ts';
import { frameFor, landPath, project } from './worldMap.ts';

after(close);
const tick = () => act(async () => {});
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
  assert.equal(atcWords(['XEXA'], null), "ATC online: VATSIM's list could not be read.");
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

type Calls = NonNullable<Parameters<typeof render>[1]>['lists'];
let shown: Snapshot;
async function fly(events: EventsView | null, calls: Calls = {}, change: (s: Snapshot) => void = () => {}) {
  const lists = airlineView();
  lists.flights = [
    { ...lists.flights[0], to: 'XEXB', callsign: 'XAMPLE101', departs: '10:05', scheduledAt: '2026-01-10T10:05:00Z' },
    { ...lists.flights[1], to: 'XEXD', callsign: 'XAMPLE102', departs: '11:40', scheduledAt: '2026-01-10T11:40:00Z' },
  ];
  const snapshot: Snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  change(snapshot);
  shown = snapshot;
  const answered = async () => lists;
  const page = render(snapshot, {
    lists: { read: answered, view: answered, show: answered, choose: answered, events: async () => events ?? Promise.reject(new Error('no')), ...calls },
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
  assert.equal(lines[0], 'Event · Invented Horizons · +2500 points · 09:00–15:00Z');
  assert.ok(lines.some((l) => l === 'Event at XEXD · Invented 2 · 10:40–14:00Z'));
  // The panel: the airline's group, VATSIM's, the map with one dot per airport.
  assert.equal(page.text('.fx-events'), 'Events · 3');
  page.click('.fx-events');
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
    ['reading', "Reading Example Air's events in vAMSYS…", []],
    ['ready', 'Example Air has no events on now.', []],
    ['none', 'Not read yet.', ['read']],
    ['signedOut', "You're signed out of vAMSYS.", ['signIn']],
    ['unreadable', "wayPoint couldn't read the events page of vAMSYS.", ['again', 'open']],
    ['noAnswer', "vAMSYS didn't answer.", ['again']],
    ['chooseAirline', 'vAMSYS asks which airline.', ['window']],
    ['robotCheck', 'vAMSYS asks whether you are a person.', ['window']],
    ['noWindow', "wayPoint can't open its window on this PC, so it can't read your airline's events.", ['open']],
    ['notInUse', "Your airline's plugin does not work.", ['open']],
  ];
  for (const [at, words, presses] of all) assert.deepEqual(state({ at, ...none }), { words, presses, ...(at === 'reading' ? { reads: true } : {}) }, at);
  assert.equal(state({ at: 'ready', ...none }, { name: null })!.words, 'Your airline has no events on now.');
  assert.deepEqual(state({}, { connected: false }), { words: "Connect vAMSYS to see your airline's events.", presses: ['connect'] });
  assert.deepEqual(state({}, { reads: false })!.presses, ['flows']);
  assert.deepEqual(state({}, { flightOpen: true }), null);
  assert.deepEqual(state({ ...none }, { flightOpen: true }), { words: 'vAMSYS is read again after this flight.', presses: [] });
  // The list says it itself.
  assert.equal(state({}), null);
  // Held, and the new reading failed.
  assert.deepEqual(state({ at: 'noAnswer', readAt: '2026-01-10T09:02:00Z' }),
    { words: "Couldn't read again: vAMSYS didn't answer. Showing what was read 09:02Z.", presses: ['again'] });
  assert.deepEqual(state({ at: 'signedOut', readAt: '2026-01-09T22:10:00Z' }),
    { words: "Couldn't read again: you're signed out of vAMSYS. Showing what was read 9 Jan 22:10Z.", presses: ['signIn', 'again'] });
  // Its plugin is off: the core's sentence, and nothing that reads.
  const off = 'Example Air stopped answering. It is off until wayPoint restarts.';
  assert.deepEqual(state({ at: 'notInUse', off, ...none }), { words: off, presses: ['open'] });
  assert.deepEqual(state({ at: 'notInUse', off, readAt: '2026-01-10T09:02:00Z' }),
    { words: `Couldn't read again: ${off} Showing what was read 09:02Z.`, presses: ['open'] });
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

const again = () => [...window.document.querySelectorAll('.wp-events__head .wp-read-line__again')].map((b) => b.getAttribute('aria-label'));

test('the head says each reading with its Read again, a refusal says why, and the list stays', async () => {
  let refused = true;
  const page = await fly(view({ networkReadAt: '2026-01-09T22:10:00Z' }), {
    readEvents: (press) => (press && refused ? Promise.reject(new Error('The booking window is at work.')) : Promise.resolve()),
    readNetworkEvents: () => Promise.reject(new Error("VATSIM's events could not be read.")),
  });
  page.click('.fx-events');
  await tick();
  // Opened: wayPoint is asked once, without a press's urgency.
  assert.deepEqual(page.listed.filter(([name]) => name === 'readEvents'), [['readEvents', false]]);
  assert.deepEqual(page.all('.wp-events__head .wp-read-line').map((l) => l.textContent), ['Example Air:read 10:00ZRead again', 'VATSIM:read 9 Jan 22:10ZRead again']);
  assert.deepEqual(again(), ["Read again: Example Air's events", "Read again: VATSIM's events"]);
  assert.equal(page.all('.wp-events__state').length, 0);
  page.click(page.button("Read again: Example Air's events"));
  await tick();
  assert.equal(page.text('.wp-events__state p[role=status]'), 'The booking window is at work.');
  assert.ok(page.all('.wp-events__group')[0].querySelector('li'));
  refused = false;
  page.click(page.button('Read again'));
  await tick();
  assert.equal(page.all('.wp-events__state').length, 0);
  page.click(page.button("Read again: VATSIM's events"));
  await tick();
  assert.equal(page.text('.wp-events__state'), "VATSIM's events could not be read.Read again");
  page.unmount();
});

test('a sign-in while the panel is open reads the events; with the panel closed it reads nothing', async () => {
  const signedOut = () => view({ airline: { at: 'signedOut', readAt: null, events: [] } });
  const asked = (page: Awaited<ReturnType<typeof fly>>) => page.listed.filter(([name]) => name === 'readEvents');
  const signIn = async (page: Awaited<ReturnType<typeof fly>>) => {
    page.update({ ...shown, sessions: { vamsys: 'signedIn' } });
    await tick();
  };
  let page = await fly(signedOut(), {}, (s) => { s.sessions = { vamsys: 'signedOut' }; });
  page.click('.fx-events');
  await tick();
  page.click(page.all('.wp-events__acts button').find((b) => b.textContent === 'Sign in')!);
  assert.deepEqual([page.signIns, asked(page)], [['vamsys'], [['readEvents', false]]]);
  await signIn(page);
  assert.deepEqual(asked(page), [['readEvents', false], ['readEvents', false]]);
  page.unmount();
  page = await fly(signedOut(), {}, (s) => { s.sessions = { vamsys: 'signedOut' }; });
  await signIn(page);
  assert.deepEqual(asked(page), []);
  page.unmount();
});

test("VATSIM's events that nothing read yet say so, with Read now", async () => {
  const page = await fly(view({ networkAt: 'none', networkReadAt: null, network: [] }));
  page.click('.fx-events');
  await tick();
  const state = page.all('.wp-events__group')[1].querySelector('.wp-events__state')!;
  assert.equal(state.textContent, 'Not read yet.Read now');
  page.click(state.querySelector('button')!);
  assert.deepEqual(page.listed.at(-1), ['readNetworkEvents']);
  page.unmount();
});

test('an event and an airline named in markup stand there as letters', async () => {
  const evil = '<img src=x onerror=alert(1)>';
  const base = view();
  const page = await fly(view({
    airline: { at: 'ready', readAt: NOW, events: [own({ name: evil })] }, network: [{ ...base.network[0], name: evil, description: evil }],
  }), {}, (s) => { s.lists = { version: 'test', at: null }; });
  page.click('.fx-events');
  await tick();
  assert.equal(page.text('.wp-events').split(evil).length - 1 >= 2, true);
  assert.equal(page.all('.wp-events img').length, 0);
  page.unmount();
  const lists = airlineView();
  lists.airline = { ...lists.airline!, name: evil };
  const answered = async () => lists;
  const named = await fly(view({ airline: { at: 'ready', readAt: NOW, events: [] } }), { read: answered, view: answered });
  named.click('.fx-events');
  await tick();
  assert.equal(named.text('.wp-events__state'), `${evil} has no events on now.`);
  assert.equal(named.all('img[src=x]').length, 0);
  named.unmount();
});

test('a load that fails says so, is asked again after a minute, and reads nothing outside', async () => {
  const timers: [() => void, number | undefined][] = [];
  const real = window.setTimeout;
  let fails = true;
  const events = () => (fails ? Promise.reject(new Error('no')) : Promise.resolve(view()));
  window.setTimeout = ((run: () => void, ms?: number) => (timers.push([run, ms]), 0)) as unknown as typeof window.setTimeout;
  try {
    const page = await fly(null, { events });
    page.click('.fx-events');
    await tick();
    assert.equal(page.text('.wp-events__state'), "Couldn't read events.Try again");
    const asked = page.listed.length;
    fails = false;
    const retry = timers.filter(([, ms]) => ms === 60_000).at(-1)!;
    await act(async () => { retry[0](); });
    assert.equal(page.all('.wp-events__state').length, 0);
    assert.equal(page.listed.length, asked);
    page.unmount();
  } finally { window.setTimeout = real; }
});

test('when nothing can be read, Fly shows no badge, chip or line', async () => {
  const page = await fly(null);
  assert.equal(page.all('.wp-event-badge').length, 0);
  assert.equal(page.all('.fx-filters').length, 0);
  page.click(page.all<HTMLButtonElement>('.fx-row[role=radio]')[0]);
  assert.equal(page.all('.wp-pass-events').length, 0);
  page.unmount();
});
