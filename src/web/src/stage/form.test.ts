// The form before a flight without its page: what it says of the line, the foot and the light, and what it does with odd answers.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { emptyDraft, neverByItself, withRoute } from '../startFields.ts';
import { loadSetup } from '../testing/snapshots.ts';
import { planned } from '../testing/start.ts';
import type { FleetRow, FlightRow } from '../state.ts';
import { entry } from '../testing/start.ts';
import { jumpseatRow } from './beforeCases.ts';
import { airlineFrom } from '../flyModel.ts';
import { formOf, keptOpen, type FormBox, type FormTold } from './form.ts';
import { aroundForm, fromSetup } from './formLine.ts';

const told = (now = '2026-06-10T09:50:00Z') => { const s = planned({}); s.now = now; if (s.values) Object.assign(s.values, { simTime: undefined }); return s; };
const fly = { kind: 'planned', airline: false, online: false, scenario: 'simbriefOffline', type: 'XTWN', plan: null, hhmm: '00:10', callsign: 'XAMPLE1', row: null, identity: null, fleetEntry: null } as never;
const form = (more = {}) => ({ from: 'XEXA', to: 'XEXB', nets: { value: 'offline' }, minutes: 40, ...more }) as never;
const at = (lat: number, lon: number) => ({ lat, lon });

test('the line has the stops of the way that is chosen, and off blocks last', () => {
  const stops = (kind: string, online: boolean) => aroundForm({ s: told(), fly: { ...(fly as object), kind, online, airline: kind === 'airline' } as never, form: form(), apps: 4, ends: { from: null, to: null } as never, town: () => null }).line.nodes.map((n) => n.id);
  assert.deepEqual(stops('airline', true), ['book', 'plan', 'file', 'start', 'connect', 'off']);
  assert.deepEqual(stops('planned', false), ['plan', 'start', 'off']);
  assert.deepEqual(stops('free', false), ['start', 'off']);
});

test('how many apps start is said, and not when it is not known', () => {
  const note = (apps: number | null) => aroundForm({ s: told(), fly, form: form(), apps, ends: { from: null, to: null } as never, town: () => null }).line.nodes.find((n) => n.id === 'start')!.note;
  assert.deepEqual([null, 0, 1, 4].map(note), ['your apps', 'no apps', '1 app', '4 apps']);
});

test('off blocks on the line says "about" while nobody chose the time, and not with the time of a plan', () => {
  const note = (more: object) => aroundForm({ s: told(), fly: { ...(fly as object), ...more } as never, form: form(), apps: null, ends: { from: null, to: null } as never, town: () => null }).line.nodes.find((n) => n.id === 'off')!.note;
  assert.deepEqual([{ soon: true }, { soon: false }, { soon: true, plan: {} }].map(note), ['about 00:10Z', '00:10Z', '00:10Z']);
});

test('the remembered type draws the aircraft of the line, and the head does not say it', () => {
  const { type, line, head } = aroundForm({ s: told(), fly: { ...(fly as object), kind: 'free' } as never, form: form({ from: null, to: null }), apps: null, ends: { from: null, to: null } as never, town: () => null });
  assert.deepEqual([type, line.aircraft?.type, head], ['XTWN', 'XTWN', { callsign: null, from: null, to: null, free: null, meta: '' }]);
});

test('no weather is claimed before a flight, and an airport that is not whole is not drawn', () => {
  const foot = (more = {}) => aroundForm({ s: told(), fly, form: form(more), apps: null, ends: { from: null, to: null } as never, town: () => 'Town' }).foot;
  assert.deepEqual(foot().map((a) => [a.icao, a.word, a.none, a.sent, a.city]), [['XEXA', 'Town', 'Weather comes after Dispatch', null, 'dim'], ['XEXB', 'Town', null, null, 'dim']]);
  assert.deepEqual(foot({ from: null }).map((a) => [a.icao, a.none]), [['XEXB', 'Weather comes after Dispatch']]);
  assert.deepEqual(foot({ from: 'XE', to: null }), []);
});

test('the light is that of the time that is chosen, also past midnight, and of nothing where no place is known', () => {
  const heights = (hhmm: string | null, now?: string) => aroundForm({ s: told(now), fly: { ...(fly as object), hhmm } as never, form: form(), apps: null, ends: { from: at(47, 8), to: at(50, 8) } as never, town: () => null }).heights!;
  const noon = JSON.stringify(heights('11:30')), night = JSON.stringify(heights('00:10', '2026-06-10T23:50:00Z'));
  assert.notEqual(noon, night);
  assert.equal(JSON.stringify(heights('00:10', '2026-06-11T00:05:00Z')), night);
  assert.equal(aroundForm({ s: told(), fly, form: form(), apps: null, ends: { from: null, to: null } as never, town: () => null }).heights, null);
});

test('risk 8: the model holds no name on a device, even if the setup had one', () => {
  const view = loadSetup('apps');
  view.callMe = 'Captain';
  assert.equal(fromSetup(view, 'pc').name, 'Captain');
  assert.equal(fromSetup(view, 'device').name, null);
  assert.deepEqual(fromSetup(null, 'pc'), { name: null, apps: null });
});

test('risk 2: before the first flight the network is Offline until it is chosen; after one the draft is as it was', () => {
  const both = { airline: true, planned: true }, nets = (draft: object, featured: string | null) => { const d = neverByItself({ ...emptyDraft, ...draft } as never, featured, both); return [d.nets?.airline, d.nets?.planned]; };
  assert.deepEqual(nets({}, null), [false, false]);
  // Chosen for one way, it is the choice for the other too.
  assert.deepEqual(nets({ nets: { planned: true } }, null), [true, true]);
  assert.deepEqual(nets({}, 'vamsysVatsim'), [undefined, undefined]);
});

test('an idea of Insights is filled in where nothing is, and never over what the pilot or a cancelled flight left', () => {
  const setup = (featured: string) => ({ featured, airline: 'saved', simbrief: 'saved', vatsim: 'saved' }) as never, idea = { from: 'XEXA', to: 'XEXB' }, { airline, planned, free } = emptyDraft;
  const into = (draft: object, featured = 'simbriefVatsim', plans = true) => { const d = withRoute({ ...emptyDraft, ...draft }, setup(featured), idea, plans); return d && [d.scenario, ...(d.planned.to ? ['planned', d.planned.from, d.planned.to] : ['free', d.free.from, d.free.to])]; };
  // The airline's flights come from its list: the route is one of the pilot's own.
  for (const [draft, featured, plans, there] of [
    [{}, 'simbriefVatsim', true, [null, 'planned', 'XEXA', 'XEXB']], [{}, 'justFly', true, [null, 'free', 'XEXA', 'XEXB']], [{}, 'vamsysVatsim', true, ['simbriefVatsim', 'planned', 'XEXA', 'XEXB']], [{}, 'vamsysVatsim', false, ['justFly', 'free', 'XEXA', 'XEXB']],
    // An idea from before makes room, and an aircraft that was picked stays.
    [{ planned: { ...planned, from: 'XEXA', to: 'XEXC', fromBy: 'idea', toBy: 'idea', airframe: 'a1' } }, 'simbriefVatsim', true, [null, 'planned', 'XEXA', 'XEXB']],
    [{ planned: { ...planned, to: 'XEXC', toBy: 'typed' } }, 'simbriefVatsim', true, null], [{ planned: { ...planned, from: 'XEXD', fromBy: 'typed' } }, 'vamsysVatsim', true, null], [{ planned: { ...planned, planId: 'p1' } }, 'simbriefVatsim', true, null],
    [{ free: { ...free, from: 'XEXD', to: 'XEXC', fromBy: 'kept', toBy: 'kept' } }, 'justFly', true, null], [{ airline: { ...airline, row: { to: 'XEXC', callsign: null, departs: null } } }, 'vamsysVatsim', true, null],
  ] as const) assert.deepEqual(into(draft, featured, plans), there, JSON.stringify(draft) + featured);
  assert.equal(withRoute({ ...emptyDraft, planned: { ...planned, airframe: 'a1' } }, setup('simbriefVatsim'), idea, true)!.planned.airframe, 'a1');
});

test('while the airline is being switched its sentence is a wait beside the ring, and a switch that ended is none', () => {
  const list = [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }];
  const said = (at: string) => formOf({
    s: told(), lost: false, name: null, asked: null, typed: '', unknown: null, place: () => ({ line: null, town: null, find: '' }), far: () => null, jumpseat: { opened: false, to: '' }, act: {},
    fly: {
      ...(fly as object), accounts: { airline: true, planner: true, inBrowser: false, generates: false }, lists: { view: null }, waits: {}, profiles: { view: null }, fields: {}, typed: { departure: null }, served: new Set(), badgesOf: () => [], simElsewhere: () => null,
      from: 'XEXA', to: 'XEXB', departureAt: '', registration: '', identity: { name: 'Example Air', from: 'select', choices: 2, list, switch: { at, name: 'Sample Wings' } },
    },
  } as unknown as FormTold).sentence;
  assert.deepEqual([said('working')?.tone, said('working')?.text], ['working', 'Switching to Sample Wings']);
  for (const at of ['done', 'notPressed', 'signedOut']) assert.notEqual(said(at)?.tone, 'working', at);
});

const row = (callsign: string, departs: string | null, more: Partial<FlightRow> = {}): FlightRow => ({ to: 'XEXB', from: 'XEXA', callsign, operator: null, types: ['XTWN'], departs, arrives: null, duration: '0:40', days: 'Daily', today: true, scheduledAt: departs && `2026-06-10T${departs}:00Z`, ...more });
const craft = (registration: string, typeName: string | null = 'XTWN', bookedByAnother = false): FleetRow => ({ registration, typeName, bookedByAnother });
let last: ReturnType<typeof formOf>;
const formAt = (told: FormTold) => (last = formOf(told));
/** A box of a flight of the airline. */
const boxOf = (id: 'flight' | 'craft', { now, flights = [row('XAMPLE1', '10:03')], fleet = [], sim = [entry('XX-AAA', 'XTWN')], scan = 'read', lastFlown = null, asked = null, ...more }: { now?: string; flights?: FlightRow[]; fleet?: FleetRow[]; sim?: object[]; scan?: string; lastFlown?: string | null; asked?: string | null } & Record<string, unknown> = {}): FormBox => {
  const s = told(now);
  Object.assign(s.offer!, { aircraft: sim, scan });
  return formAt({
    s, lost: false, name: null, asked, typed: '', unknown: null, place: () => ({ line: null, town: 'Exampleton (Old Town, North)', find: '' }), far: () => 240, jumpseat: { opened: false, to: '' }, act: {},
    fly: {
      ...(fly as object), kind: 'airline', airline: true, scenario: 'vamsysOffline', accounts: { airline: true, planner: true, inBrowser: false, generates: false }, waits: {}, profiles: { view: null }, fields: {}, served: new Set(), badgesOf: () => [], simElsewhere: () => null,
      from: 'XEXA', to: 'XEXB', leaves: 'XEXA', listed: true, at: 'ready', departureAt: '', registration: '', identity: { name: 'Example Air', from: 'select', choices: 1 }, row: flights[0], lastFlown,
      lists: { view: { at: 'ready', readAt: null, from: 'XEXA', cut: false, flights } }, fleet: { at: 'ready', aircraft: fleet }, ...more,
    },
  } as unknown as FormTold).boxes.find((b) => b.id === id)!;
};

test('flights kept from before are offered, and no sentence says that a flight or the pilot is not there', () => {
  const view = (kept?: true) => ({ view: { at: 'none', readAt: '2026-06-10T09:00:00Z', from: 'XEXA', cut: false, flights: [row('XAMPLE1', '10:03')], kept } });
  const flight = (kept?: true, more = {}) => boxOf('flight', { at: 'none', lists: view(kept), ...more });
  assert.deepEqual([flight(true).options.length, flight(true).again?.text], [1, 'Read 09:00Z.']);
  assert.deepEqual([flight(true).explain, flight().explain], [undefined, 'The flights Example Air lists from XEXA.'], 'not as if it was read now');
  const pressed = { chips: [['focus', 'Focus']], eventFilter: 'focus' };
  assert.deepEqual([flight(true, pressed).options[0].group, flight(undefined, pressed).options[0].group], [undefined, 'None fits, so all flights']);
  const note = (kept?: true) => { flight(kept); return last.boxes.find((b) => b.id === 'way')!.options.find((o) => o.id === 'airline')!.note; };
  assert.deepEqual([note(true), note()], [undefined, '1 flight from XEXA'], 'nor how many');
  assert.deepEqual(boxOf('flight', { at: 'none', flights: [], lists: { view: { ...view().view, readAt: null, from: null, flights: [] } } }).failed, { text: 'Not read yet.', again: 'Check again', press: 'fly.lists.read' });
  assert.deepEqual([flight(true, { eventAirport: 'XEXD' }).empty, flight(undefined, { eventAirport: 'XEXD' }).empty], ['Not read yet.', 'Example Air has no flight between XEXA and XEXD.']);
  const said = (kept?: true) => { boxOf('flight', { at: 'none', lists: view(kept), row: null, to: '', asked: 'XEXC' }); return last.sentence?.text; };
  assert.equal(said(), 'Example Air has no flight from XEXA to XEXC.');
  assert.doesNotMatch(said(true) ?? '', /no flight/);
  const s = Object.assign(told(), { airlineAirport: { icao: 'XEXC', at: '2026-06-10T09:00:00Z' } });
  const here = (kept?: true) => jumpseatRow(s, { ...(fly as object), airline: true, listed: true, at: 'none', lists: view(kept) } as never, false).here;
  assert.deepEqual([here(), here(true)], ['XEXA', 'XEXC']);
  assert.deepEqual([airlineFrom('Example Air', true, null, s.airlineAirport), airlineFrom('Example Air', false, 'XEXA', s.airlineAirport), airlineFrom('Example Air', false, 'XEXC', s.airlineAirport)], ['where Example Air has you', null, 'Your airport in vAMSYS, read 10 Jun 09:00Z']);
});
const shown = (box: FormBox) => box.options.map((o) => [o.group, o.text, o.disabled ?? o.note]);

test('risk 1: an aircraft booked by another pilot is never among those that can be taken, whatever else is known of it', () => {
  const fleet = [craft('XX-AAB', 'XTWN', true), craft('XX-AAE'), craft('XX-AAC'), craft('XX-AAA')], sim = ['XX-AAB', 'XXAAC', 'XX-AAA'].map((r) => entry(r, 'XTWN'));
  assert.deepEqual(shown(boxOf('craft', { fleet, sim, lastFlown: 'XX-AAC' })), [
    ['In your sim', 'XX-AAC', 'flown last'], ['In your sim', 'XX-AAA', undefined], ['Not in your sim', 'XX-AAE', undefined], ['Booked by another pilot', 'XX-AAB', 'booked by another pilot']]);
  // Flown last and in the sim, it is still the other pilot's; alone it has its heading too.
  assert.deepEqual(shown(boxOf('craft', { fleet: fleet.slice(0, 1), sim, lastFlown: 'XX-AAB' })), [['Booked by another pilot', 'XX-AAB', 'booked by another pilot']]);
  // Booked while the list is open, it stays in its place and can't be taken; given free, it waits for the next opening.
  const open = boxOf('craft', { fleet, sim }), later = boxOf('craft', { fleet: fleet.map((f) => ({ ...f, bookedByAnother: f.registration === 'XX-AAA' })), sim });
  assert.deepEqual(keptOpen(open, later).options.map((o) => [o.text, o.group, !!o.disabled]), [['XX-AAA', 'In your sim', true], ['XX-AAC', 'In your sim', false], ['XX-AAE', 'Not in your sim', false], ['XX-AAB', 'Booked by another pilot', true]]);
});

test('risk 2: around midnight a flight stands on the right side of now, and without a day or a time it is not within the hour', () => {
  const late = row('XLATE', '23:40'), early = row('XEARLY', '00:10'), near = (now: string, flights: FlightRow[]) => boxOf('flight', { now, flights: [...flights, row('XNOON', '12:00')] }).options.filter((o) => o.group === 'Within an hour').map((o) => [o.text, o.note]);
  const NEXT = { late: [['XLATE', '23:40Z, 10 min ago, 240 NM'], ['XEARLY', '00:10Z, in 20 min, 240 NM']], early: [['XEARLY', '00:10Z, in 5 min, 240 NM'], ['XLATE', '23:40Z, 25 min ago, 240 NM']] };
  assert.deepEqual(near('2026-06-10T23:50:00Z', [early, late]), NEXT.late);
  // Read before midnight or after it, the same is said.
  const after = [late, early].map((r) => ({ ...r, scheduledAt: r.scheduledAt!.replace('06-10', '06-11') }));
  for (const flights of [[late, early], after]) assert.deepEqual(near('2026-06-11T00:05:00Z', flights), NEXT.early);
  // 10 June 2026 is a Wednesday: what flies on one of the two days only is there on that day only.
  const on = (days: string, r: FlightRow, today: boolean) => ({ ...r, days, today, scheduledAt: today ? r.scheduledAt : null });
  assert.deepEqual(near('2026-06-10T23:50:00Z', [on('Thu', early, false), on('Wed', late, true)]), NEXT.late);
  assert.deepEqual(near('2026-06-10T23:50:00Z', [on('Wed', early, true), on('Thu', late, false)]), []);
  assert.deepEqual(near('2026-06-10T23:50:00Z', [{ ...late, days: null, today: null, scheduledAt: null }, row('XANY', null), { ...late, days: 'some days', today: null }]), []);
  // A list in the airline's own time zone.
  assert.match(near('2026-06-10T22:55:00Z', [{ ...early, scheduledAt: '2026-06-09T23:10:00Z' }])[0][1]!, /, in 15 min,/);
  // The limits, and one group alone.
  assert.deepEqual(near('2026-06-10T11:00:00Z', [row('XPAST', '09:59'), row('XJUST', '10:00')]).map(([call]) => call), ['XJUST', 'XNOON']);
  assert.deepEqual(boxOf('flight').options.map((o) => [o.group, o.second]), [[undefined, 'XEXA to XEXB, Exampleton, XTWN']]);
});

test('an airport the pilot asked for and an event that was chosen go before the hour', () => {
  const flights = [row('XAMPLE1', '10:03'), row('XAMPLE3', '12:00', { to: 'XEXC' }), row('XAMPLE5', '13:00')], groups = (more: object) => boxOf('flight', { flights, ...more }).options.map((o) => [o.group, o.text]);
  assert.deepEqual(groups({ asked: 'XEXC' }), [['To XEXC', 'XAMPLE3'], ['Within an hour', 'XAMPLE1'], ['Today', 'XAMPLE5']]);
  const badge = [{ kind: 'focus', now: true }], chips = [['focus', 'Focus']], picked = { chips, eventFilter: 'focus' };
  assert.deepEqual(groups({ ...picked, badgesOf: (r: FlightRow) => (r.to === 'XEXC' ? badge : []) }), [['Focus', 'XAMPLE3'], ['Within an hour', 'XAMPLE1'], ['Today', 'XAMPLE5']]);
});

test('risk 3: while a list is open no row moves or changes its words, over the hour and when it is read again', () => {
  const flights = [row('XAMPLE1', '10:03'), row('XAMPLE2', '10:45'), row('XAMPLE3', '11:20')], open = boxOf('flight', { flights });
  const hour = boxOf('flight', { flights, now: '2026-06-10T10:50:00Z' }), read = boxOf('flight', { flights: [row('XAMPLE9', '09:51'), flights[2], flights[0]] });
  assert.notDeepEqual(hour.options, open.options);
  assert.deepEqual(keptOpen(open, hour).options.map((o) => ({ ...o, disabled: undefined })), open.options.map((o) => ({ ...o, disabled: undefined })));
  assert.deepEqual(keptOpen(open, read).options.map((o) => [o.text, o.disabled]), [['XAMPLE1', undefined], ['XAMPLE2', 'no longer listed'], ['XAMPLE3', undefined]]);
  // The events come while it is open: no row moves, and the ways to sort stay away until it is opened again.
  const ways = [{ id: 'now', text: 'Events now', on: false, press: 'x' }], events = keptOpen(open, { ...hour, first: { label: 'First', ways } });
  assert.deepEqual([shown(events), events.first], [shown(open), undefined]);
  // The sim is read to its end meanwhile: neither the rows nor the words over them move.
  const fleet = [craft('XX-AAE'), craft('XX-AAA')], craftOpen = boxOf('craft', { fleet, scan: 'looking' }), done = keptOpen(craftOpen, boxOf('craft', { fleet }));
  assert.deepEqual([shown(done), done.explain], [shown(craftOpen), craftOpen.explain]);
  // Opened again, or sorted by the pilot's own press, it is the new one.
  assert.ok(keptOpen(null, hour) === hour);
  const sorted = { ...read, first: { label: 'First', ways: [{ id: 'now', text: 'Events now', on: true, press: 'x' }] } };
  assert.ok(keptOpen(open, sorted) === sorted);
});

test('risk 3: an open list goes to that of another airport at once, and only a whole list of its own airport says that a flight is gone', () => {
  const list = (from: string, calls: string[], more = {}) => { const flights = calls.map((c) => row(c, '11:20', { from })), at = 'kept' in more ? 'none' : 'ready'; return boxOf('flight', { at, leaves: from, lists: { view: { at, readAt: '2026-06-10T09:00:00Z', from, cut: false, flights, ...more } } }); };
  const rows = (box: FormBox) => box.options.map((o) => [o.text, o.disabled]), kept = list('XEXA', ['XAMPLE1', 'XAMPLE2'], { kept: true });
  const other = keptOpen(kept, list('XEXD', ['XAMPLE4']));
  assert.deepEqual([rows(other), other.explain], [[['XAMPLE4', undefined]], 'The flights Example Air lists from XEXD.']);
  assert.deepEqual(rows(keptOpen(kept, list('XEXA', ['XAMPLE2']))), [['XAMPLE1', 'no longer listed'], ['XAMPLE2', undefined]]);
  assert.deepEqual(rows(keptOpen(kept, list('XEXA', ['XAMPLE2'], { cut: true }))), [['XAMPLE1', undefined], ['XAMPLE2', undefined]], 'the list is longer');
  // Another kept list under the hand: the rows stay, each can be taken, and their own time with them.
  const under = keptOpen(kept, list('XEXD', ['XAMPLE4'], { kept: true, readAt: '2026-06-09T08:00:00Z' }));
  assert.deepEqual([rows(under), under.again?.text], [[['XAMPLE1', undefined], ['XAMPLE2', undefined]], 'Read 09:00Z.']);
  assert.deepEqual(rows(keptOpen(under, list('XEXD', ['XAMPLE4']))), [['XAMPLE4', undefined]]);
  const two = list('XEXA', ['XAMPLE9'], { kept: true, keptAirline: 'Example Two' });
  assert.ok(keptOpen(kept, { ...two, reading: { ...two.reading!, airline: 'Example Two' } }).options[0].text === 'XAMPLE9', 'of another airline none stays');
  assert.equal(list('XEXA', ['XAMPLE1'], { kept: true, keptAirline: 'Example Two' }).reading!.airline, 'Example Two', 'also once the airline of now is known');
});

test('the aircraft of a flight that the list there does not have: when they come, and a press that helps', () => {
  const box = (more = {}, jump?: object) => { const s = told(); return formOf({ s: Object.assign(s, { jumpseat: jump }), lost: false, name: null, asked: null, typed: '', unknown: null, place: () => ({ line: null, town: null, find: '' }), far: () => null, jumpseat: { opened: false, to: '' }, act: { steps: [], done: ['done', 'alreadyThere'], yours: [], failed: [], stopped: [], moves: 'nothing' }, fly: offFly(more) } as unknown as FormTold).boxes.find((b) => b.id === 'craft')!; };
  const offFly = (more: object) => ({ ...(fly as object), kind: 'airline', airline: true, scenario: 'vamsysOffline', accounts: { airline: true, planner: true }, waits: {}, profiles: { view: null }, fields: {}, served: new Set(), badgesOf: () => [], simElsewhere: () => null, from: 'XEXA', to: 'XEXB', leaves: 'XEXD', listed: true, at: 'ready', departureAt: '', registration: '', row: row('XAMPLE1', '10:03'), offList: true, fleet: null, lists: { view: { at: 'ready', readAt: null, from: 'XEXD', cut: false, flights: [row('XAMPLE4', '10:40', { from: 'XEXD' })] } }, ...more });
  const text = 'They come once the flights from XEXA are read.', choose = { text, again: 'Choose another flight', leaves: true, press: 'fly.lists.aircraft' };
  assert.deepEqual(box().failed, { text, again: 'Check again', press: 'fly.lists.read' });
  assert.deepEqual(box({ waits: { flights: 'Ask again at 10:05Z.' } }).failed, choose, 'it may not be read now');
  for (const at of ['done', 'alreadyThere']) assert.deepEqual(box({}, { at, icao: 'XEXD' }).failed, choose, 'the pilot went there');
});

test('risk 4: "Not in your sim" is said only where the name of the type has a code of the sim, and nothing of the sim while it is not read', () => {
  const fleet = [craft('XX-AAC', 'Example Twinjet XTWN-200'), craft('XX-AAD', 'Example Jet 700'), craft('XX-AAE', null), craft('XX-AAF', 'XTWNX'), craft('XX-AAB', 'XTWN', true), craft('XX-AAA')];
  const read = boxOf('craft', { fleet });
  assert.deepEqual(read.options.map((o) => [o.group, o.text]), [['In your sim', 'XX-AAA'], ['Not in your sim', 'XX-AAC'], ['Not known', 'XX-AAD'], ['Not known', 'XX-AAE'], ['Not known', 'XX-AAF'], ['Booked by another pilot', 'XX-AAB']]);
  assert.match(read.explain!, / wayPoint could not match some types with your sim\.$/);
  assert.match(boxOf('craft', { fleet: fleet.slice(1, 2) }).explain!, / Not known: wayPoint could not match the type with your sim\.$/);
  // Flown last is not yet in the sim.
  const last = { ...entry('XX-AAA', 'XTWN', 'remembered'), source: 'last' };
  assert.deepEqual(boxOf('craft', { fleet, sim: [last] }).options.map((o) => o.group).slice(0, 5), Array(5).fill('Not known'));
  for (const [scan, why] of [['looking', /still looking for the aircraft in your sim/], ['notFound', /No aircraft was found in your sim/], ['cantTell', /doesn't know which aircraft your sim has/]] as const) {
    const box = boxOf('craft', { fleet, scan, lastFlown: 'XX-AAE' });
    assert.match(box.explain!, why);
    assert.deepEqual(box.options.map((o) => [o.group, o.text, !!o.disabled]), ['XX-AAE', 'XX-AAA', 'XX-AAC', 'XX-AAD', 'XX-AAF', 'XX-AAB'].map((r) => [undefined, r, r === 'XX-AAB']));
  }
});
