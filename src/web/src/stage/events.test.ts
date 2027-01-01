// What the page of the events says, by itself: every state of both lists against today's words, what counts for a flight, and the words of the link.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { airlineState, eventsStates, type EventsAt, type EventsFlight, type EventsView } from '../events.ts';
import type { Snapshot } from '../state.ts';
import { CHOSEN, eventsView, flying, net, own } from '../testing/eventsViews.ts';
import { before } from '../testing/beforeViews.ts';
import { dispatchViews } from '../testing/dispatchViews.ts';
import { load } from '../testing/snapshots.ts';
import { wholeCatalogue } from '../testing/plugins.ts';

/** What each press says. */
const pressWords = {
  connect: 'Connect vAMSYS', flows: 'Open Flows', read: 'Read now', again: 'Check again', signIn: 'Sign in', open: 'Open vAMSYS', window: 'Open the window', notices: 'Open the NOTAMs',
};
import { learn } from '../tools.ts';
import { eventNotes, eventsPage, flightNow, footEvents, goesTo, linkOf, linkWords, whenOf, type EventsTold } from './events.ts';

Object.assign(globalThis, { __TABLET__: false });
afterEach(() => learn(wholeCatalogue()));
const NOW = '2026-06-10T09:50:00Z', served = new Set(['XEXA', 'XEXB', 'XEXC', 'XEXD']), READ = '2026-06-10T09:46:00Z';
const told = (view: EventsView, more: Partial<EventsTold> = {}): EventsTold => ({
  s: before('vamsysVatsim').snapshot, view, flight: CHOSEN, served, airline: 'Example Air', connected: true, reads: true, flightOpen: false, signedIn: true, refused: { airline: null, network: null }, waits: { airline: null, network: null },
  networkReading: false, all: false, picked: null, infoOf: () => null, silent: false, ...more,
});
const states = Object.keys(eventsStates) as EventsAt[];

test("E13.5: every state of the airline's reading has today's sentence and presses, whatever stands around it", () => {
  let walked = 0;
  for (const at of states) for (const readAt of [null, READ]) for (const some of [true, false]) for (const flightOpen of [false, true]) for (const signedIn of [true, false]) for (const [connected, reads] of [[true, true], [true, false], [false, false]] as const)
    for (const refused of [null, 'It said no.']) for (const waits of [null, 'Check again at 09:58Z.']) for (const name of ['Example Air', null]) for (const off of [null, 'Its plugin does not work.']) {
      // What was read once is never "not read yet".
      if ((off && at !== 'notInUse') || (at === 'none' && readAt)) continue;
      const view = eventsView({ airline: { at, readAt, off, ...(!some && { events: [] }) } }), today = airlineState({ view, name, connected, reads, flightOpen, signedIn, refused, waits });
      const { state, read, again, beside } = eventsPage(told(view, { airline: name, connected, reads, flightOpen, signedIn, refused: { airline: refused, network: null }, waits: { airline: waits, network: null } })).airline;
      const say = JSON.stringify({ at, readAt, some, flightOpen, signedIn, connected, reads, refused, waits, name, off });
      assert.deepEqual(state && { words: state.text, reads: state.reads, presses: state.links.map((l) => l.text) }, today && { words: today.words, reads: !!today.reads, presses: today.presses.filter((p) => !(waits && connected && reads && (p === 'again' || p === 'read'))).map((p) => pressWords[p]) }, say);
      // One sentence and one press each: what stands in the state is not beside the time as well.
      assert.ok(!(again && state?.links.some((l) => l.text === again.text)), say);
      assert.ok(!(state && beside && state.text === beside.text), say);
      assert.equal(read, readAt && 'read 09:46Z', say);
      // Risk 6: while it is read, may not be read, or a flight is open, nothing reads it again.
      const reading = [...(again ? [again] : []), ...(state?.links ?? [])].filter((l) => l.does === 'again' || l.does === 'read');
      if (connected && reads && (at === 'reading' || waits || flightOpen) && !(at === 'reading' && refused && !waits && !readAt && !flightOpen)) assert.equal(reading.length, 0, say);
      if (waits && readAt && connected && reads && !flightOpen && at !== 'reading') assert.equal(beside?.text, waits, say);
      if (flightOpen && readAt && connected && reads) assert.equal(beside?.text, 'vAMSYS is read again after this flight.', say);
      // V1e: signed out it can't be read: the sign-in is the one way on, and it is there.
      if (at === 'signedOut' && !signedIn && connected && reads && !flightOpen) { assert.equal(reading.length, 0, say); assert.deepEqual(state?.links.map((l) => l.does), ['signIn'], say); }
      // The head has the time of the reading: nothing says it once more.
      assert.doesNotMatch(state?.text ?? '', /09:46Z/, say);
      walked++;
    }
  assert.ok(walked > 2000, `${walked}`);
});

test("E13.5: every state of the network's reading has today's sentence and press", () => {
  for (const at of states) for (const readAt of [null, READ]) for (const reading of [false, true]) for (const refused of [null, 'It said no.']) for (const waits of [null, 'Check again at 09:58Z.']) {
    const view = eventsView({ networkAt: at, networkReadAt: readAt }), { state, again, beside, none } = eventsPage(told(view, { networkReading: reading, refused: { airline: null, network: refused }, waits: { airline: null, network: waits } })).network, say = JSON.stringify({ at, readAt, reading, refused, waits });
    if (at === 'notInUse') { assert.deepEqual([state!.text, state!.links.map((l) => l.text), again], ['Plugin off.', ['Go to Plugins'], null], say); continue; }
    // As the page before said it.
    const today = readAt && (reading || waits) ? null : reading ? "Reading VATSIM's events" : waits ?? refused ?? (at === 'noAnswer' ? (readAt ? "No newer list: VATSIM didn't answer." : "VATSIM's events were not read.") : at === 'none' ? 'Not read yet.' : null);
    assert.equal(state?.text ?? null, today, say);
    assert.deepEqual(state?.links.map((l) => l.text) ?? [], today === null || reading || waits ? [] : [at === 'none' && !refused ? 'Read now' : 'Check again'], say);
    assert.equal(beside?.text ?? null, !readAt ? null : reading ? "Reading VATSIM's events" : waits, say);
    if (reading || waits) assert.equal(again, null, say);
    assert.equal(none, null, say);
  }
});

test("the network's list: all or only the pilot's airports, with today's sentences for none and for more", () => {
  const far = [1, 2].map((id) => net(id, `Far ${id}`, { airports: ['XEXE'] })), list = (network: EventsView['network'], all: boolean) => { const { rows, none, more } = eventsPage(told(eventsView({ network }), { all })).network; return [rows.map((r) => r.name), none, more]; };
  assert.deepEqual(list([], true), [[], 'None on now or within 2 hours.', null]);
  assert.deepEqual(list([], false), [[], "None at your airline's airports, on now or within 2 hours.", null]);
  assert.deepEqual(list(far.slice(1), false), [[], "None at your airline's airports, on now or within 2 hours.", 'One more elsewhere.']);
  assert.deepEqual(list(far, false), [[], "None at your airline's airports, on now or within 2 hours.", '2 more elsewhere.']);
  assert.deepEqual(list(far, true), [['Far 1', 'Far 2'], null, null]);
});

test('an event that counts for the flight is listed under "Only my airports" too: by its route alone, and hours before it is on', () => {
  const cross = net(1, 'Cross', { airports: ['XEXE'], routes: [{ from: 'XEXE', to: 'XEXB' }] }), late = net(2, 'Late', { start: '2026-06-10T14:00:00Z', end: '2026-06-10T18:00:00Z' }), far = net(3, 'Far', { airports: ['XEXE'] });
  const page = (more: Partial<EventsFlight>) => { const flight = { ...CHOSEN, ...more }, view = eventsView({ network: [cross, late, far], airline: { events: [] } }), { network: { rows, more: hidden } } = eventsPage(told(view, { flight })); return [footEvents(view, flight, null).to?.name ?? null, rows.map((r) => r.name), hidden]; };
  assert.deepEqual(page({}), ['Cross', ['Cross'], 'One more elsewhere.']);
  assert.deepEqual(page({ lands: '2026-06-10T15:00:00Z' }), ['Late', ['Late'], '2 more elsewhere.']);
  // Offline none of them counts.
  assert.deepEqual(page({ online: false }), [null, [], '2 more elsewhere.']);
});

test('risk 2: an event counts by the real times of the flight, never by the sim, and not once it is over', () => {
  const at = (view: EventsView, f: EventsFlight | null) => { const { from, to } = footEvents(view, f, 'Example Air'); return [from?.name ?? null, to?.name ?? null]; };
  const lands = '2026-06-10T10:43:00Z', one = (start: string, end: string) => eventsView({ network: [net(1, 'Example Morning', { start, end })], airline: { events: [] } });
  assert.deepEqual(at(one('2026-06-10T10:42:00Z', '2026-06-10T10:44:00Z'), { ...CHOSEN, lands }), [null, 'Example Morning']);
  // It ends a minute before the landing, or begins a minute after it.
  assert.deepEqual(at(one('2026-06-10T10:00:00Z', '2026-06-10T10:42:00Z'), { ...CHOSEN, lands }), [null, null]);
  assert.deepEqual(at(one('2026-06-10T10:44:00Z', '2026-06-10T12:00:00Z'), { ...CHOSEN, lands }), [null, null]);
  // Nobody knows when it lands: then it is not said to be on.
  assert.deepEqual(at(one('2026-06-10T00:00:00Z', '2026-06-10T23:00:00Z'), { ...CHOSEN, lands: null }), [null, null]);
  // It has landed.
  assert.deepEqual(at(one('2026-06-10T00:00:00Z', '2026-06-10T23:00:00Z'), { ...CHOSEN, lands, landed: true }), [null, null]);
  // The departure's: by the planned time, by now where there is none, and gone when it is over by now.
  const here = (start: string, end: string, now = NOW) => eventsView({ now, network: [net(1, 'Example Morning', { airports: ['XEXA'], start, end })], airline: { events: [] } });
  assert.deepEqual(at(here('2026-06-10T10:00:00Z', '2026-06-10T11:00:00Z'), CHOSEN), ['Example Morning', null]);
  assert.deepEqual(at(here('2026-06-10T10:00:00Z', '2026-06-10T11:00:00Z'), { ...CHOSEN, departs: null }), [null, null]);
  assert.deepEqual(at(here('2026-06-10T09:00:00Z', '2026-06-10T11:00:00Z'), { ...CHOSEN, departs: null }), ['Example Morning', null]);
  assert.deepEqual(at(here('2026-06-10T10:00:00Z', '2026-06-10T11:00:00Z', '2026-06-10T11:01:00Z'), CHOSEN), [null, null]);
  // One without a period can't be told.
  assert.deepEqual(at(eventsView({ network: [], airline: { events: [own('e', 'No end', { airports: ['XEXB'], end: null })] } }), CHOSEN), [null, null]);
});

test('risk 2: the open flight gives its real landing time, with the clock of the sim 9 hours off, and nothing after it has landed', () => {
  const s = load('vatsim-cruise'), was = flightNow(s, 'cruise')!, off = structuredClone(s), values = off.values as Record<string, { value: unknown }>;
  assert.ok(was.lands && was.online && was.left && !was.landed, JSON.stringify(was));
  let moved = 0;
  for (const [name, v] of Object.entries(values)) if (/time|clock|zulu/i.test(name)) { moved++; v.value = typeof v.value === 'number' ? v.value + 9 * 3600 : '2026-01-10T19:24:10+00:00'; }
  Object.assign(off, { simTime: '2026-01-10T19:24:10+00:00' });
  assert.deepEqual(flightNow(off, 'cruise'), was, `${moved}`);
  for (const stage of ['taxiIn', 'onStand'] as const) assert.equal(flightNow(s, stage)!.landed, true);
});

test('risk 2: late, an event counts when the flight really leaves and lands, not by the plan', () => {
  const flight = (stage: 'vatsim-ready' | 'vatsim-taxi-out', change: (s: Snapshot) => void) => { const s = load(stage); s.now = '2026-01-10T10:33:00Z'; change(s); return [s, flightNow(s, stage === 'vatsim-ready' ? 'prepare' : 'taxiOut')!] as const; };
  const there = ([s, f]: ReturnType<typeof flight>, start: string, end: string) => { const day = (t: string) => `2026-01-10T${t}:00Z`, { from, to } = footEvents(eventsView({ now: s.now, network: [net(1, 'Morning', { airports: [f.from!, f.to!], start: day(start), end: day(end) })], airline: { events: [] } }), { ...f, online: true }, null); return [!!from, !!to]; };
  const gate = flight('vatsim-ready', (s) => { s.flight!.weather!.arrival!.atLanding!.for = '2026-01-10T11:13:00Z'; }), taxi = flight('vatsim-taxi-out', (s) => { s.flight!.figures.offBlocksAt = s.now; delete s.flight!.weather!.arrival!.atLanding; });
  for (const f of [gate, taxi]) {
    // On at the planned landing, and over at the real one.
    assert.deepEqual(there(f, '10:00', '11:00'), [true, false]);
    // Begun after the planned times, and on at the real ones.
    assert.deepEqual([there(f, '10:20', '12:00'), there(f, '11:00', '12:00')], [[true, true], [false, true]]);
  }
  const hour = flight('vatsim-ready', (s) => { s.now = '2026-01-10T11:03:00Z'; delete s.flight!.weather!.arrival!.atLanding; });
  assert.deepEqual([there(hour, '10:00', '11:30'), there(hour, '11:35', '12:00')], [[true, false], [false, true]]);
  assert.equal(flight('vatsim-ready', (s) => { s.now = '2026-01-10T09:50:00Z'; })[1].departs, load('vatsim-ready').flight!.plan!.times.offBlocks);
});

test('risk 2: once the planned departure has gone by the notes of Dispatch go by now: one that was on then and is over is not told, one that began since is', () => {
  const s = dispatchViews.file()[0], planned = new Date(Date.parse(s.now) - 30 * 60000).toISOString();
  Object.assign(s.flight!.values!.departureTime!, { value: planned });
  const ago = (minutes: number) => new Date(Date.parse(s.now) - minutes * 60000).toISOString(), of = (start: number, end: number, name: string) => own(name, name, { airports: [flightNow(s, 'prepare')!.to!], start: ago(start), end: ago(end) });
  const told = eventNotes(s, eventsView({ now: s.now, network: [], airline: { events: [of(60, 10, 'Over'), of(20, -60, 'Begun')] } }), 'prepare', true).map((n) => n.text).join();
  assert.ok(!told.includes('Over') && told.includes('Begun'), told);
});

test('EV5: a focus airport counts at itself, any other event at the airports it goes to as well, and the network only online', () => {
  const at = (view: EventsView, more: Partial<EventsFlight> = {}) => footEvents(view, { ...CHOSEN, ...more }, 'Example Air').to?.name ?? null, airline = (e: ReturnType<typeof own>) => eventsView({ network: [], airline: { events: [e] } });
  assert.equal(at(airline(own('e', 'Focus', { kind: 'focus', connected: ['XEXB'] }))), null);
  assert.equal(at(airline(own('e', 'Focus', { kind: 'focus', airports: ['XEXB'] }))), 'Focus');
  assert.equal(at(airline(own('e', 'Event', { connected: ['XEXB'] }))), 'Event');
  assert.equal(at(airline(own('e', 'No kind', { kind: null, airports: ['XEXB'] }))), null);
  const route = eventsView({ airline: { events: [] }, network: [net(1, 'Cross', { airports: ['XEXE'], routes: [{ from: 'XEXE', to: 'XEXB' }] })] });
  assert.equal(at(route), 'Cross');
  assert.equal(at(route, { online: false }), null);
});

test('V1e: "All events" stands only over a list that was read, and one that was not has its own way on', () => {
  for (const at of states) for (const readAt of [null, READ]) for (const all of [false, true]) {
    const { whose, network } = eventsPage(told(eventsView({ networkAt: at, networkReadAt: readAt }), { all })), say = `${at} ${readAt} ${all}`;
    assert.deepEqual(whose, readAt && at !== 'notInUse' ? { all } : null, say);
    if (!whose && ['none', 'noAnswer', 'notInUse'].includes(at)) assert.equal(network.state?.links.length, 1, say);
  }
});

test('EV3 and EV11: the link in its three wordings', () => {
  const view = eventsView();
  assert.equal(linkWords(view, served, CHOSEN), 'Event at XEXB, 2 more');
  assert.equal(linkWords(eventsView({ airline: { events: [] } }), served, CHOSEN), 'Event at XEXB');
  assert.equal(linkWords(eventsView({ network: [net(1, 'On', { airports: ['XEXD'], start: '2026-06-10T09:00:00Z' })] }), served, { ...CHOSEN, from: 'XEXB', to: 'XEXE' }), '3 events');
  assert.equal(linkWords(eventsView({ network: [], airline: { events: [own('e', 'One')] } }), served, CHOSEN), '1 event');
  for (const [v, f] of [[view, null], [null, CHOSEN], [eventsView({ network: [], airline: { events: [] } }), CHOSEN]] as const) assert.equal(linkWords(v, served, f), 'Events');
  // What a line says already is not said again, and the way to the page stays.
  const all = ['Event at XEXB, Example Morning, 10:00 to 13:00Z', 'Tour, Example Summer Tour, 1 Jun to 31 Jul'];
  assert.deepEqual([all.slice(0, 1), all, ['Tour, Example Summer', 'Example Morning'], [...all, 'Event, Example Autumn Tour']].map((lines) => linkWords(view, served, CHOSEN, lines)), ['Events, 2 more', 'Events, 1 more', 'Event at XEXB, 2 more', 'Events, 1 more']);
});

test('what the page says of an event: its kind, points, what it asks for, its period and when it starts; a part not given is left out', () => {
  const page = eventsPage(told(eventsView())), rows = [...page.airline.rows, ...page.network.rows];
  assert.deepEqual(rows.map((r) => [r.name, r.when, r.note]), [
    ['Example Bonus Field', 'until 24 Jun', 'Focus airport, 50 points more'], ['Example Summer Tour', 'until 31 Jul', 'Tour, VATSIM needed, on when you leave'], ['Example Morning', 'today, 10:00Z to 13:00Z', 'starts in 10 min, on when you land'],
  ]);
  assert.deepEqual(page.way, [{ id: 'to', name: 'Example Morning', where: 'at XEXB, on when you land' }, { id: 'from', name: 'Example Summer Tour', where: 'at XEXA, on when you leave' }]);
  // Once it is in the air, what is on where it began is not on its way.
  assert.deepEqual(eventsPage(told(eventsView(), { flight: { ...CHOSEN, left: true } })).way.map((w) => w.id), ['to']);
  const plain = eventsPage(told(eventsView({ network: [], airline: { events: [own('e', 'Bare', { kind: null, start: null, end: null, airports: [], link: null }), own('s', 'Soon', { start: '2026-06-10T10:30:00Z' })] } }), { flight: null })).airline.rows;
  assert.deepEqual(plain.map((r) => [r.when, r.note, r.link]), [['', undefined, null], ['10 Jun to 30 Jun', 'Event, starts in 40 min', 'https://example.test/s']]);
  assert.deepEqual([[null, '2026-06-30T10:00:00Z'], ['2026-07-01T10:00:00Z', null], ['2026-07-01T00:00:00Z', '2026-07-09T00:00:00Z'], ['2026-06-10T23:00:00Z', '2026-06-11T01:00:00Z']].map(([start, end]) => whenOf({ start, end }, NOW)),
    ['until 30 Jun', 'from 1 Jul', '1 Jul to 9 Jul', 'today, 23:00Z to 11 Jun, 01:00Z']);
});

test('risk 1: only an address of the web is a link', () => {
  for (const bad of ['javascript:alert(1)', ' javascript:alert(1)', 'JAVASCRIPT:alert(1)', 'data:text/html,<b>', 'file:///C:/x', '//example.test', 'vbscript:x', '', null]) assert.equal(linkOf(bad), null, `${bad}`);
  for (const good of ['https://example.test/1', 'HTTP://example.test']) assert.equal(linkOf(good), good);
});

test('the globe has every airport and line of the events that are listed, each kind once, and names those without a place', () => {
  const g = eventsPage(told(eventsView(), { all: true })).globe!;
  assert.deepEqual(g.places.map((p) => p.code).sort(), ['XEXA', 'XEXB', 'XEXC', 'XEXD', 'XEXE', 'XEXF', 'XTWB']);
  // The airline's own mark lies over the network's.
  assert.deepEqual(Object.fromEntries(g.kinds.map((k) => [k.code, k.kind])), { XEXA: 'tour', XEXB: 'network', XEXC: 'focus', XEXD: 'tour', XEXE: 'network', XEXF: 'tour' });
  assert.deepEqual(g.lines.map((l) => [l.a, l.b, !!l.dash]), [['XEXE', 'XTWB', false], ['XEXC', 'XEXA', true], ['XEXC', 'XEXB', true]]);
  assert.deepEqual([g.value, g.missing], ['XEXB', 'Not on the map: XEXF.']);
  assert.match(eventsPage(told(eventsView(), { picked: 'XEXC' })).globe!.said, /^XEXC: Example Morning, today, 10:00Z to 13:00Z\. Example Bonus Field, until 24 Jun\.$/);
  // One that is not of these events is not chosen.
  assert.equal(eventsPage(told(eventsView(), { picked: 'XEXE' })).globe!.value, 'XEXB');
  assert.equal(eventsPage(told(eventsView({ network: [], airline: { events: [] } }))).globe, null);
});

test('E13.9: with a plugin off its list says so, leads to Plugins, and nothing reads it', () => {
  const s = before('vamsysVatsim').snapshot, without = (...ids: string[]): Snapshot => ({ ...s, plugins: s.plugins!.map((p) => ({ ...p, on: p.on && !ids.includes(p.id) })) });
  const page = eventsPage(told(eventsView(), { s: without('vamsys', 'vatsim'), waits: { airline: 'Wait.', network: 'Wait.' }, networkReading: true }));
  for (const part of [page.airline, page.network]) assert.deepEqual([part.state!.text, part.state!.links.map((l) => l.text), part.again, part.beside], ['Plugin off.', ['Go to Plugins'], null, null]);
  assert.deepEqual([page.airline.state!.links[0].plugin, page.network.state!.links[0].plugin, page.whose, page.network.rows], ['vamsys', 'vatsim', null, []]);
  assert.equal(eventsPage(told(eventsView(), { s: without('vatsim') })).airline.state, null);
});

test('E13.6: "Flights to" filters with the airline\'s list, is where to in a free flight, and is not there during a flight', () => {
  const all = { airline: true, planner: true, network: true }, v = before('vamsysVatsim'), held = v.lists!;
  assert.equal(goesTo(v.snapshot, all, 'vamsysVatsim', held), 'flights');
  assert.equal(goesTo(v.snapshot, all, 'vamsysVatsim', { ...held, flights: [] }), null);
  assert.equal(goesTo(v.snapshot, { ...all, network: false }, 'vamsysVatsim', held), null);
  assert.equal(goesTo(v.snapshot, all, 'simbriefVatsim', null), 'to');
  assert.equal(goesTo(v.snapshot, { ...all, planner: false }, 'simbriefVatsim', null), null);
  assert.equal(goesTo(v.snapshot, { airline: false, planner: false, network: false }, 'justFly', null), 'to');
  assert.equal(goesTo(flying(), all, 'vamsysVatsim', held), null);
});
