import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { listCalls } from './answer.ts';
import type { EventsView } from './events.ts';
import { chainFor, chainProgress, durationWords, fitting, fleetGroups, flownMeta, hoursWords, isOf, nationalPrefix, ownGroups } from './flyModel.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { airport, network, routeOf, type } from './testing/airports.ts';
import { act, close, document, render, window, type Options, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const tick = () => act(async () => {});

const airlineView = (name: string): AirlineLists =>
  JSON.parse(readFileSync(new URL(`../../../tests/fixtures/airline/${name}.json`, import.meta.url), 'utf8'));

const dispatch = (page: Page) => page.find<HTMLButtonElement>('.fx-dispatch');
const ready = (page: Page) => dispatch(page).getAttribute('aria-disabled') === 'false';
const title = (page: Page) => page.text('.fx-go__title');
const chain = (page: Page) => page.all('.fx-pass .fx-chain > li .fx-chain__name').map((n) => n.textContent);
const rows = (page: Page, group: string) => page.all('.fx-group').find((g) => g.querySelector('.fx-cap')!.textContent!.startsWith(group));
const press = async (page: Page) => {
  page.click(dispatch(page));
  await tick();
  return page.started.at(-1)!;
};

/** Fly with SimBrief and VATSIM saved, the sim's aircraft scanned, and no airline. */
function own(offer: Partial<NonNullable<Snapshot['offer']>> = {}, setup: Partial<Snapshot['setup']> = {}, options: Options = {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, ...offer });
  snapshot.setup = { ...snapshot.setup, vatsim: 'saved', ...setup };
  return render(snapshot, options);
}

/** Fly with the airline's lists read: the core's view as a test file holds it. */
async function airline(view: AirlineLists, change: (s: Snapshot) => void = () => {}, calls: Options['lists'] = {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  change(snapshot);
  const answered = async () => view;
  const page = render(snapshot, {
    lists: {
      read: answered, view: answered, show: answered, choose: answered,
      aircraft: async (to, callsign, departs) => ({
        ...view,
        fleet: {
          flight: { to, callsign, departs }, at: 'ready', readAt: view.readAt, from: 'XEXA', figures: null,
          aircraft: [{ registration: 'X-EXMQ', typeName: 'Example Twinjet', bookedByAnother: false }],
        },
      }),
      ...calls,
    },
  });
  await tick();
  return page;
}

test('nothing picked: the pass names the one thing missing, its slot is the target, and Dispatch waits', () => {
  const page = own();
  assert.equal(page.text('.fx-pass__flight'), 'Your routetype it here, or pick on the left');
  assert.equal(title(page), 'One thing missing: where to');
  assert.equal(page.find('.wp-airport-field[data-missing] input').id, 'fly-to');
  assert.equal(ready(page), false);
  page.click(dispatch(page));
  assert.deepEqual(page.started, []);
  page.unmount();
});

test('SimBrief plans a typed route with the last aircraft, and the network switch decides what is done', async () => {
  const page = own({}, { featured: 'simbriefOffline' });
  airport(page, '#fly-to', 'xexb');
  assert.deepEqual(chain(page), ['Plan', 'Start']);
  assert.equal(page.text('.fx-facts .fx-chip'), 'X-EXMP XTWN');
  assert.ok(ready(page));
  assert.equal(title(page), 'Ready. Next: generate in SimBrief.');
  // VATSIM puts File and Connect in the chain; the pass only says it.
  network(page, 'SimBrief', 'VATSIM');
  assert.deepEqual(chain(page), ['Plan', 'File', 'Start', 'Connect']);
  assert.match(page.text('.fx-facts'), /NetworkVATSIM/);
  const posted = await press(page);
  assert.deepEqual([posted.scenario, posted.from, posted.to, posted.registration, posted.aircraftType, posted.departureTime],
    ['simbriefVatsim', 'XEXA', 'XEXB', 'X-EXMP', 'XTWN', '10:40']);
  page.unmount();
});

test('a free flight needs From only, and posts nothing of a plan', async () => {
  const page = own({ from: null });
  page.click(page.button('Free flight'));
  assert.equal(title(page), 'One thing missing: where from');
  airport(page, '#fly-from', 'XEXC');
  assert.ok(ready(page));
  assert.match(page.text('.fx-route'), /Anywhere/);
  assert.deepEqual(chain(page), ['Start', 'Track']);
  assert.equal(title(page), 'Ready. One press does it.');
  assert.equal(page.text('.fx-facts'), 'BookingNonePlanNoneNetworkNone');
  let posted = await press(page);
  assert.deepEqual(posted, { scenario: 'justFly', from: 'XEXC', to: '' });
  airport(page, '#fly-to', 'XEXB');
  posted = await press(page);
  assert.deepEqual(posted, { scenario: 'justFly', from: 'XEXC', to: 'XEXB' });
  page.unmount();
});

test('one aircraft chip: the sim and SimBrief in one list, an unknown type picked there, no separate type select', async () => {
  const page = own({
    aircraft: [entry('X-EXMP', 'XTWN'), entry('X-NEWT', null)],
    airframes: [{ id: 'a1', name: 'My twinjet', registration: 'X-SAVD', aircraftType: 'XTWN' }],
  });
  airport(page, '#fly-to', 'XEXB');
  assert.equal(page.all('#fly-type').length, 0);
  page.click(page.find('.fx-facts .fx-chip'));
  assert.deepEqual(page.all('.fx-acpick__group').map((g) => g.textContent), ['XTWN in your sim', 'Type not known in your sim', 'SimBrief airframes saved in SimBrief']);
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('X-NEWT'))!);
  assert.equal(title(page), 'One thing missing: the SimBrief type');
  page.click('#fly-type');
  page.click(page.all('[role=option]').find((o) => o.textContent === 'A320')!);
  assert.ok(ready(page));
  let posted = await press(page);
  assert.deepEqual([posted.registration, posted.aircraftType, posted.airframe], ['X-NEWT', 'A320', undefined]);
  // A saved airframe sets registration, type and its id in one pick.
  page.click(page.find('.fx-facts .fx-chip'));
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('X-SAVD'))!);
  posted = await press(page);
  assert.deepEqual([posted.registration, posted.aircraftType, posted.airframe], ['X-SAVD', 'XTWN', 'a1']);
  page.unmount();
});

test('the departure chip opens one time field; By SimBrief opens the rest, with the callsign', async () => {
  const page = own();
  airport(page, '#fly-to', 'XEXB');
  assert.match(page.text('.fx-facts > div:nth-child(3) .fx-chip'), /^10:40Z in 40 min$/);
  page.click(page.find('.fx-facts > div:nth-child(3) .fx-chip'));
  type(page, '#fly-departure', '11:05');
  page.click(page.button('Load, level, fuel'));
  assert.deepEqual(page.all('.fx-by dt').map((d) => d.textContent), ['Passengers', 'Level', 'Alternate', 'Fuel']);
  type(page, '#fly-callsign', 'xmp12');
  const posted = await press(page);
  assert.deepEqual([posted.departureTime, posted.callsign], ['11:05', 'XMP12']);
  page.unmount();
});

test('the SimBrief plan already made is a card, and a route flown before fills From and To', async () => {
  const page = own({
    plan: { id: '900000007', from: 'XEXA', to: 'XEXD', madeAt: '2026-01-10T09:52:00Z', callsign: 'XMP77', aircraftIcao: 'XTWN', registration: 'X-EXMP', departs: '2026-01-10T10:30:00Z', blockMinutes: 95 },
    flown: [{ from: 'XEXA', to: 'XEXC', times: 4, last: '2025-12-12', blockMinutes: 85 }, { from: 'XEXA', to: 'XEXE', times: 1, last: '2025-12-02', blockMinutes: null }],
  }, { featured: 'simbriefOffline' });
  assert.equal(page.text('.fx-plan .fx-row__meta'), 'Made 09:52Z · X-EXMP XTWN');
  assert.deepEqual([...rows(page, 'Flown before')!.querySelectorAll('.fx-row__meta')].map((m) => m.textContent), ['4 times · last 12 Dec', 'Once · 2 Dec']);
  page.click(rows(page, 'Flown before')!.querySelector('[role="radio"]')!);
  assert.equal(page.text('.fx-route__dur'), '1 h 25');
  let posted = await press(page);
  assert.deepEqual([posted.scenario, posted.to], ['simbriefOffline', 'XEXC']);
  page.click(page.button('Use this plan'));
  assert.equal(page.text('.fx-pass__flight b'), 'XMP77');
  assert.equal(page.text('.fx-route__dur'), '1 h 35');
  posted = await press(page);
  assert.deepEqual([posted.from, posted.to, posted.callsign, posted.registration, posted.planId], ['XEXA', 'XEXD', 'XMP77', 'X-EXMP', '900000007']);
  page.unmount();
});

test("an airline's flight: the airline's name on each row and on the pass, the aircraft read once for the flight picked, and Dispatch books it", async () => {
  const page = await airline(airlineView('ready'));
  assert.equal(page.text('.fx-here__cap'), 'Example Air has you at');
  assert.equal(page.text('.fx-group__head .fx-cap'), 'Flights from XEXA');
  assert.deepEqual(page.all('.fx-row__meta').slice(0, 2).map((m) => m.textContent), ['XAMPLE101 · Example Air · XTWN', 'XAMPLE102 · Example Air · XTWN']);
  page.click(page.all('.fx-row[role="radio"]')[1]);
  assert.equal(page.text('.fx-pass__flight'), 'XAMPLE102Example Air');
  assert.deepEqual(chain(page), ['Book', 'Plan', 'File', 'Start', 'Connect']);
  assert.deepEqual(page.all('.fx-chain__tool').slice(0, 3).map((t) => t.textContent), ['vAMSYS', 'with the booking', 'VATSIM']);
  assert.equal(title(page), 'One thing missing: the aircraft');
  await tick();
  page.click(page.find('.fx-facts .fx-chip'));
  await tick();
  assert.deepEqual(page.listed.filter((l) => l[0] === 'aircraft'), [['aircraft', 'XEXB', 'XAMPLE102', '20:30', 'example-version']]);
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('X-EXMQ'))!);
  assert.equal(page.text('.fx-facts .fx-chip'), 'X-EXMQ Example Twinjet');
  assert.equal(title(page), 'Ready. One press does all five.');
  const posted = await press(page);
  assert.deepEqual([posted.scenario, posted.from, posted.to, posted.registration, posted.row, posted.departureAt],
    ['vamsysVatsim', 'XEXA', 'XEXB', 'X-EXMQ', { callsign: 'XAMPLE102', departs: '20:30' }, '2026-01-10T20:30:00.000Z']);
  page.unmount();
});

test("the allowed fleet: grouped by type, the last aircraft first, one booked by another pilot can't be picked", async () => {
  const page = await airline(airlineView('ready'), (s) => { s.offer!.lastFlown = 'X-EXMP'; });
  page.click(page.all('.fx-row[role="radio"]')[0]);
  page.click(page.find('.fx-facts .fx-chip'));
  const held = page.all('.fx-ac').find((b) => b.textContent!.includes('X-OTHR'))!;
  assert.equal(held.getAttribute('aria-disabled'), 'true');
  assert.match(held.textContent!, /booked by another pilot/);
  page.click(held);
  assert.equal(page.all('.fx-ac[aria-checked="true"]').map((b) => b.querySelector('b')!.textContent).join(), 'X-EXMP');
  assert.match(page.text('.fx-acpick__note:last-child'), /The aircraft Example Air allows on XAMPLE101/);
  page.click(page.all('.fx-ac')[0]);
  // The airline's figures: "By the airline".
  assert.equal(page.text('.fx-facts > div:nth-child(3) .fx-chip'), '120 pax · FL340');
  page.unmount();
  assert.deepEqual(fleetGroups([
    { registration: 'X-B', typeName: 'B', bookedByAnother: false }, { registration: 'X-A', typeName: 'A', bookedByAnother: false },
    { registration: 'X-C', typeName: 'A', bookedByAnother: true }, { registration: 'X-D', typeName: 'A', bookedByAnother: false },
  ], [entry('X-Z', 'A')], 'X-D').map((g) => [g.title, g.note, g.choices.map((c) => c.registration)]),
  [['A', 'in your sim', ['X-D', 'X-A', 'X-C']], ['B', 'not in your sim', ['X-B']]]);
});

test("the airline's name: your airline when nothing says it, never a guess; several airlines offer a pick list", async () => {
  const view = airlineView('ready');
  view.flights = view.flights.map((f) => ({ ...f, operator: null }));
  let page = await airline({ ...view, airline: { name: null, from: null, choices: null } });
  assert.equal(page.text('.fx-here__cap'), 'Your airline has you at');
  assert.equal(page.text('.fx-row__meta'), 'XAMPLE101 · your airline · XTWN');
  page.unmount();
  page = await airline({ ...view, airline: { name: 'Sample Air', from: 'select', choices: 2, list: [
    { id: '901', name: 'Example Air', prefix: 'XEXA', current: false }, { id: '902', name: 'Sample Air', prefix: 'XEXB', current: true }] } });
  assert.equal(page.text('#fly-airline-v'), 'Sample Air · XEXB');
  assert.equal(page.all('button').filter((b) => b.textContent === 'Change airline').length, 0);
  page.unmount();
});

const onEvent: EventsView = {
  now: '2026-01-10T10:00:00Z', networkAt: 'ready', networkReadAt: '2026-01-10T10:00:00Z', network: [], atc: null, places: {},
  airline: {
    at: 'ready', readAt: '2026-01-10T10:00:00Z', events: [{
      id: '1', name: 'Invented', kind: 'event', points: null, start: '2026-01-10T09:00:00Z', end: '2026-01-10T15:00:00Z',
      airports: ['XQQA'], connected: [], networks: [], flightTime: null, link: null, vatsimRequired: false,
    }],
  },
};

test('the Events button is there in every scenario, before anything was read, and opens the panel', async () => {
  const page = own();
  for (const scenario of ['vAMSYS', 'SimBrief', 'Free flight']) {
    page.click(page.button(scenario));
    assert.equal(page.text('.fx-events'), 'Events');
    page.click('.fx-events');
    assert.ok(page.find('.wp-events[role=dialog] [role=status]'));
    // No airline here: nothing is read in vAMSYS.
    assert.deepEqual(page.listed.filter(([name]) => name === 'readEvents'), []);
    page.click(page.button('Close the events'));
  }
  page.unmount();
  const own2 = await airline(airlineView('ready'));
  assert.equal(own2.text('.fx-events'), 'Events');
  own2.unmount();
});

test('an event airport with no flight to it: all flights, or SimBrief with it filled in', async () => {
  const open = async () => {
    const page = await airline(airlineView('ready'), undefined, { events: async () => onEvent });
    await tick();
    page.click('.fx-events');
    await tick();
    page.click(page.button('XQQA'));
    return page;
  };
  let page = await open();
  assert.ok(page.text('.fx-list').includes('Example Air has no flight between XEXA and XQQA.'));
  page.click(page.button('Show all flights'));
  assert.ok(page.all('.fx-list .fx-row[role=radio]').length > 0);
  page.unmount();
  page = await open();
  page.click(page.button('Fly it with SimBrief'));
  assert.equal(page.find<HTMLInputElement>('#fly-to').value, 'XQQA');
  assert.equal(page.find<HTMLInputElement>('#fly-from').value, 'XEXA');
  page.unmount();
});

test('vAMSYS not read: the row says so and reads it', async () => {
  const unread = { ...airlineView('ready'), at: 'none' as const, from: null, readAt: null, flights: [] };
  const page = await airline(unread);
  assert.match(page.text('.fx-here'), /^vAMSYS has not been read yet, so wayPoint doesn't know where you are\.Read now$/);
  page.click(page.button('Read now'));
  assert.deepEqual(page.listed.at(-1), ['read', true]);
  page.unmount();
});

test('an aircraft list that could not be read never says that no aircraft matches', async () => {
  for (const [at, words, press] of [['signedOut', "You're signed out of vAMSYS.", 'Sign in'], ['noAnswer', null, 'Read again']] as const) {
    const view = airlineView('ready');
    const page = await airline(view, undefined, {
      aircraft: async (to, callsign, departs) => ({ ...view, fleet: { flight: { to, callsign, departs }, at, readAt: null, from: 'XEXA', figures: null, aircraft: [] } }),
    });
    page.click(page.all('.fx-row[role="radio"]')[0]);
    await tick();
    page.click(page.find('.fx-facts .fx-chip'));
    const shown = page.text('.fx-acpick');
    assert.doesNotMatch(shown, /No aircraft matches/, at);
    if (words) assert.ok(shown.includes(words));
    assert.ok(page.button(press));
    page.unmount();
  }
});

test("the events presses post wayPoint's own fixed routes, without an address", async () => {
  const posted: [string, string | undefined][] = [];
  const real = globalThis.fetch;
  globalThis.fetch = (async (path: string, init?: RequestInit) => {
    posted.push([path, init?.body as string | undefined]);
    return new Response('{}', { status: 200, headers: { 'Content-Type': 'application/json' } });
  }) as typeof fetch;
  try {
    await listCalls.readEvents!(true);
    await listCalls.readNetworkEvents!();
    await listCalls.open!();
  } finally { globalThis.fetch = real; }
  assert.deepEqual(posted.map(([path]) => path), ['/api/airline/events/read', '/api/events/read', '/api/airline/open']);
  for (const [, body] of posted) assert.doesNotMatch(body ?? '', /:\/\/|host|url/);
  assert.equal(posted[0][1], '{"again":true}');
});

test('Connect vAMSYS: signed out it signs in, without a site it leads to Settings, and the other scenarios go on', async () => {
  let page = await airline(airlineView('signed-out'), (s) => { s.sessions = { vamsys: 'signedOut' }; });
  assert.match(page.text(), /Connect vAMSYS/);
  assert.equal(title(page), 'One thing missing: vAMSYS is not connected');
  assert.equal(page.text('.fx-go__sub'), 'Connect it on the left, or choose SimBrief or Free flight above.');
  assert.equal(page.all('.fx-here').length, 0);
  page.click(page.button('Connect vAMSYS'));
  await tick();
  assert.deepEqual(page.signIns, ['vamsys']);
  page.unmount();
  page = own();
  page.click(page.button('vAMSYS'));
  assert.match(page.text(), /Connect vAMSYS/);
  page.click(page.button('SimBrief'));
  airport(page, '#fly-to', 'XEXB');
  assert.ok(ready(page));
  page.click(page.button('vAMSYS'));
  page.click(page.button('Connect vAMSYS'));
  assert.equal(page.text('h1'), 'Settings');
  page.unmount();
});

test('a refused Dispatch says why and keeps the pick; a lost connection holds Dispatch', async () => {
  const page = own({}, {}, { start: async () => { throw new Error('A flight is already open.'); } });
  airport(page, '#fly-to', 'XEXB');
  await press(page);
  assert.match(page.text('.wp-banner'), /A flight is already open\./);
  assert.ok(ready(page));
  page.update(planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' } }), true);
  assert.equal(ready(page), false);
  page.unmount();
});

test('while Dispatch is under way the list is locked and the chain is the progress', async () => {
  const page = own({}, {}, { start: () => new Promise(() => {}) });
  airport(page, '#fly-to', 'XEXB');
  page.click(dispatch(page));
  await tick();
  assert.ok(page.find('.fx-split__pick.fx-locked'));
  assert.equal(page.find('.fx-chain > li').getAttribute('data-state'), 'working');
  assert.match(title(page), /^Dispatching · 1 of \d$/);
  page.unmount();
});

test('after Dispatch the pass stays on the flight page: the chain is the progress, with Stop, and the real flight is said on it', async () => {
  const page = render(load('twin-found'));
  await tick();
  assert.ok(page.find('.fx-pass--flight'));
  assert.match(page.text('.fx-pass__twin'), /Real flight today: XX972/);
  // A whole time is shown as the clock, never as the core's ISO text.
  assert.doesNotMatch(page.text('.fx-pass--flight'), /\d{4}-\d\d-\d\dT/);
  assert.equal(page.all('.wp-flight-header__twin').length, 0);
  page.click(page.button('Stop'));
  assert.ok(page.find('.wp-dialog'));
  page.unmount();
  const taxi = render(load('twin-taxi-out'));
  await tick();
  assert.equal(taxi.all('.fx-pass--flight').length, 0);
  taxi.unmount();
});

test('the chain follows the flight: booking, plan, filing, starting and connect, each from what the flight says', () => {
  for (const [name, states] of [
    ['vamsys-window-working', ['working', 'waiting']],
    ['vamsys-window-stopped', ['needs', 'waiting']],
    ['vamsys-window-booked', ['done', 'working']],
  ] as const) {
    const s = load(name);
    assert.deepEqual(chainProgress(s, 'Sim').slice(0, 2).map((step) => step.state), states, name);
  }
  assert.deepEqual(chainFor('vamsysOffline', 'Sim').map((s) => s.id), ['book', 'plan', 'start']);
  assert.deepEqual(chainFor('justFly', 'Sim').map((s) => s.id), ['start', 'record']);
  assert.equal(durationWords('2:09'), '2 h 09');
  assert.equal(durationWords('about two hours'), 'about two hours');
  assert.equal(hoursWords(null), null);
  assert.equal(flownMeta({ from: 'A', to: 'B', times: 1, last: '2025-12-02', blockMinutes: null }), 'Once · 2 Dec');
});

// Invented: XMP is registered in X- and Y7, YMP elsewhere.
const livery = (registration: string, airlineCode?: string, flownFor?: string[]) =>
  ({ ...entry(registration, 'XTWN'), ...(airlineCode ? { airlineCode } : {}), ...(flownFor ? { flownFor } : {}) });

test('a registration has a national part, with or without a hyphen', () => {
  assert.deepEqual(['X-EXMP', 'Y7123AB', 'YY-ABC', '123'].map(nationalPrefix), ['X', 'Y', 'YY', null]);
});

test('an aircraft is the airline\u2019s by its livery code, then by the flights before; else nothing is said', () => {
  assert.equal(isOf(livery('X-EXMP', 'XMP'), 'XMP'), true);
  assert.equal(isOf(livery('X-EXMP', 'YMP', ['XMP']), 'XMP'), false);
  assert.equal(isOf(livery('X-EXMP', undefined, ['XMP']), 'XMP'), true);
  assert.equal(isOf(livery('X-EXMP', undefined, ['YMP']), 'XMP'), null);
  assert.equal(isOf(livery('X-EXMP'), 'XMP'), null);
  assert.equal(isOf(livery('X-EXMP', 'YMP'), null), null);
});

test('the airline\u2019s own aircraft come first, then those of its country, then the others', () => {
  const list = [livery('Y-AAAA', 'YMP'), livery('X-NONE'), livery('X-OWNA', 'XMP'), livery('X-OWNB', 'XMP'), livery('Z-LEAS', 'XMP'), livery('Z-NONE')];
  assert.deepEqual(fitting(list, 'XMP').near.map((a) => a.registration), ['X-NONE']);
  const groups = ownGroups(planned({ aircraft: list }).offer, 'XMP');
  assert.deepEqual(groups.map((g) => [g.title, g.choices.map((c) => c.registration)]),
    [['Fits XMP', ['X-OWNA', 'X-OWNB', 'Z-LEAS', 'X-NONE']], ['Other aircraft', ['Y-AAAA', 'Z-NONE']]]);
  // Nothing tells: the list is by type, as without a callsign.
  assert.deepEqual(ownGroups(planned({ aircraft: list }).offer, 'ZMP').map((g) => g.title), ['XTWN']);
  assert.deepEqual(ownGroups(planned({ aircraft: list }).offer).map((g) => g.title), ['XTWN']);
});

test('the last aircraft is not chosen when its livery is another airline\u2019s, and picking it is said but not held back', async () => {
  const page = own({ aircraft: [livery('Y-LAST', 'YMP'), livery('X-OWNA', 'XMP')], lastFlown: 'Y-LAST', callsign: 'XMP12' });
  airport(page, '#fly-to', 'XEXB');
  assert.equal(page.text('.fx-facts .fx-chip'), 'Pick the aircraft');
  assert.equal(ready(page), false);
  page.click(page.find('.fx-facts .fx-chip'));
  assert.deepEqual(page.all('.fx-acpick__group').map((g) => g.textContent), ['Fits XMP in your sim', 'Other aircraft in your sim']);
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('Y-LAST'))!);
  assert.equal(page.text('.fx-fact__note'), 'This livery is YMP’s. Your callsign is XMP’s.');
  assert.ok(ready(page));
  assert.equal((await press(page)).registration, 'Y-LAST');
  page.unmount();
});

test('the only aircraft is not chosen either when it is another airline\u2019s; one that can\u2019t be told is, with nothing said', () => {
  let page = own({ aircraft: [livery('Y-LAST', 'YMP')], lastFlown: 'Y-LAST', callsign: 'XMP12' });
  assert.equal(page.text('.fx-facts .fx-chip'), 'Pick the aircraft');
  page.unmount();
  for (const callsign of ['XMP12', 'XMPAB', null]) {
    page = own({ aircraft: [callsign === 'XMP12' ? livery('Y-LAST') : livery('Y-LAST', 'YMP')], lastFlown: 'Y-LAST', callsign });
    assert.match(page.text('.fx-facts .fx-chip'), /^Y-LAST/);
    assert.equal(page.all('.fx-fact__note').length, 0);
    page.unmount();
  }
});

test('Fly in front of the pilot with vAMSYS kept from the last flight: the flights are read once, without a press', async () => {
  const focus = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(document), 'hasFocus') ?? null;
  let front = false;
  Object.defineProperty(document, 'hasFocus', { value: () => front, configurable: true });
  const reads: boolean[] = [];
  const view = { ...airlineView('ready'), at: 'none', flights: [] } as AirlineLists;
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')] });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  const answered = async () => view;
  const lists = { read: async (again: boolean) => { reads.push(again); return view; }, view: answered, show: answered, choose: answered, aircraft: answered };
  const page = render(snapshot, { lists });
  await tick();
  assert.deepEqual(reads, [], 'behind another window nothing is read');
  front = true;
  await act(async () => { window.dispatchEvent(new window.Event('focus')); });
  await act(async () => { window.dispatchEvent(new window.Event('focus')); });
  assert.deepEqual(reads, [false], 'once, and a held reading may serve');
  page.unmount();
  // With the switch off, and with another way to fly chosen, vAMSYS is left alone.
  for (const setup of [{ bookForMe: false }, { featured: 'simbriefVatsim' }]) {
    const other = render({ ...snapshot, setup: { ...snapshot.setup, ...setup } }, { lists });
    await tick();
    other.unmount();
  }
  assert.equal(reads.length, 1);
  delete (document as unknown as Record<string, unknown>).hasFocus;
  assert.ok(focus);
});

test('a flight that needs a plugin that is off says so, and promises no plan', async () => {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, vatsim: 'saved', makePlan: true, featured: 'simbriefOffline' };
  snapshot.needs = { simbriefOffline: ['simbrief'], simbriefVatsim: ['simbrief', 'vatsim'] };
  const page = render(snapshot);
  airport(page, '#fly-to', 'XEXB');
  await tick();
  assert.match(page.text(), /SimBrief is off in Settings, Plugins: that part of the flight is yours\./);
  assert.ok(!/wayPoint makes the plan|Generate there/.test(page.text()));
  page.unmount();
});
