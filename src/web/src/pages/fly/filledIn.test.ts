// After a flight the page before the next one fills in the way back: what stands there, what is sent, and that nothing of the pilot's is written over.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { AirlineLists, Suggestion } from '../../state.ts';
import { airlineLists, before, foundViews, switchedOff, type BeforeView } from '../../testing/beforeViews.ts';
import { act, close, document, window } from '../../testing/dom.ts';
import { tick } from '../../testing/line.ts';
import { openBefore as opened, write } from '../../testing/openBefore.ts';

after(close);
type Open = Awaited<ReturnType<typeof opened>>;
let left: (() => void) | null = null;
afterEach(() => { left?.(); facing(false); });
async function openBefore(view: BeforeView): Promise<Open> {
  const b = await opened(view), end = left = () => { if (left === end) left = null; b.end(); };
  return { ...b, end };
}
const way: Suggestion = { kind: 'wayBack', from: 'XEXA', to: 'XEXB', why: null, bookings: 'notOpen', scenario: 'vamsysVatsim', airline: 'XEA', registration: 'XX-AAA', aircraftType: 'XTWN' };
const none: Suggestion = { ...way, kind: 'none', from: null, to: null, why: 'placeUnknown' };
const suggests = (view: BeforeView, suggestion: Suggestion = way): BeforeView => { view.snapshot.suggestion = suggestion; return view; };
/** The aircraft flown last is XX-AAA. */
const back = (lists: Partial<AirlineLists> = {}, scenario: Parameters<typeof before>[0] = 'vamsysVatsim', suggestion = way, lastFlown = 'XX-AAA') => suggests({ ...before(scenario, null, { lastFlown }), lists: airlineLists(lists) }, suggestion);
const unread: Partial<AirlineLists> = { at: 'reading', readAt: null, from: null, flights: [], fleet: null };
/** The core tells more: another list, another suggestion. */
async function tells(b: Open, view: BeforeView, version: string, { lists = view.lists, suggestion = view.snapshot.suggestion }: { lists?: AirlineLists; suggestion?: Suggestion } = {}) {
  view.lists = { ...lists!, version };
  act(() => b.page.update({ ...view.snapshot, suggestion, found: undefined, lists: { version, at: view.lists!.at } } as never));
  for (let i = 0; i < 5; i++) await tick();
}
const FLIGHT = 'fly.lists.aircraft', CRAFT = 'fly.pick.craft';
const shown = (b: Open) => [b.value(FLIGHT), b.value(CRAFT).slice(0, 6)], stage = (b: Open) => b.page.find('.wl-app-shell__stage').textContent!;
const press = async (b: Open) => { for (const go of b.page.all<HTMLButtonElement>('[data-press="fly.dispatch"]')) b.page.click(go); await tick(); };
/** What went out beside the look at the sign-ins and the list every opening of Fly reads. */
const more = (b: Open) => b.asked().filter((u) => !['/api/sessions/check', '/api/airline/read'].includes(u));

test('the way back stands there with its flight and the same aircraft, nothing is sent for it, and Dispatch sends what is shown', async () => {
  const b = await openBefore(back());
  assert.deepEqual([...shown(b), b.value('fly.pick.time')], ['XAMPLE1', 'XX-AAA', '10:00Z']);
  assert.deepEqual(more(b), []);
  await press(b);
  assert.deepEqual(b.starts(), [{ scenario: 'vamsysVatsim', from: 'XEXA', to: 'XEXB', asks: true, registration: 'XX-AAA', row: { callsign: 'XAMPLE1', departs: '10:03' }, soon: true }]);
  b.end();
});

test('without an airline the two airports and the same aircraft stand there', async () => {
  for (const scenario of ['simbriefOffline', 'justFly'] as const) {
    const b = await openBefore(back({}, scenario));
    assert.deepEqual([b.value('fly.pick.from'), b.value('fly.pick.to')], ['XEXA', 'XEXB'], scenario);
    assert.doesNotMatch(b.page.find('.wl-page-before__under').textContent!, /typed by you/);
    assert.deepEqual(more(b), []);
    await press(b);
    const [{ from, to, registration }] = b.starts();
    assert.deepEqual([from, to, registration], ['XEXA', 'XEXB', scenario === 'justFly' ? undefined : 'XX-AAA'], scenario);
    b.end();
  }
});

test('risk 2: an open booking from here goes by "Fly this booking" alone, and after "Another flight" nothing is filled in', async () => {
  for (const suggestion of [{ ...way, kind: 'booking', bookings: 'one' } as const, way]) {
    const view = suggests(foundViews.noPlan(), suggestion), b = await openBefore(view);
    assert.match(stage(b), /You have a booking, XEXA to XEXB\./);
    assert.equal(b.page.all('[data-press="fly.dispatch"], [data-press="fly.missing"]').length, 0);
    b.page.click(b.of('found.fly'));
    await tick();
    assert.deepEqual(more(b), ['/api/found/fly']);
    b.end();
  }
  const view = suggests(foundViews.noPlan(), { ...way, kind: 'booking', bookings: 'one' }), b = await openBefore(view);
  b.page.click(b.of('found.other'));
  await tick();
  await tells(b, view, 'v2', { lists: airlineLists(), suggestion: { ...way, bookings: 'notKnown' } });
  assert.equal(b.value(FLIGHT), 'Choose');
  assert.deepEqual(b.starts(), []);
  b.end();
});

test('risk 5: a list that comes late fills the form, and never over what was typed or taken out', async () => {
  for (const typed of [null, 'XEX', '']) {
    const view = back(unread), b = await openBefore(view), field = () => b.of('fly.pick.where') as HTMLInputElement;
    assert.equal(field().value, 'XEXB', 'while it is read the airport stands there');
    assert.doesNotMatch(stage(b), /no flight/);
    if (typed !== null) write(field(), typed);
    assert.match(b.page.find('.wl-where-to__route').textContent!, /^XEXA to/);
    await tells(b, view, 'v2', { lists: airlineLists() });
    assert.equal(b.value(FLIGHT), typed === null ? 'XAMPLE1' : 'Choose', `${typed}`);
    if (typed !== null) assert.equal(field().value, typed);
    b.end();
  }
});

test('risk 5: a suggestion that comes late, or changes, leaves each choice of the pilot as it is', async () => {
  for (const [box, take, flight, craft] of [[FLIGHT, 'XAMPLE3', 'XAMPLE3', 'Readin'], [CRAFT, 'XX-AAC', 'XAMPLE1', 'XX-AAC'], ['fly.pick.time', '10:20 Z', 'XAMPLE1', 'XX-AAA']]) {
    const view = back(), b = await openBefore(view);
    await b.take(box, take);
    for (const [version, suggestion] of [['v2', { ...way, to: 'XEXC' }], ['v3', none], ['v4', way]] as const) {
      await tells(b, view, version, { suggestion });
      assert.deepEqual(shown(b), [flight, craft], `${box}, ${version}`);
    }
    b.end();
  }
  const view = back({}, 'simbriefOffline', none), b = await openBefore(view);
  write(b.of('fly.pick.where') as HTMLInputElement, 'XE');
  await tells(b, view, 'v2', { suggestion: way });
  assert.equal((b.of('fly.pick.where') as HTMLInputElement).value, 'XE');
  b.end();
});

test('a form nobody touched goes with the suggestion: an aircraft that was moved leaves no old flight there', async () => {
  const view = back(), b = await openBefore(view);
  await tells(b, view, 'v2', { suggestion: none });
  assert.equal(b.value(FLIGHT), 'Choose');
  await tells(b, view, 'v3', { suggestion: { ...way, to: 'XEXC' } });
  assert.equal(b.value(FLIGHT), 'XAMPLE3');
  b.end();
});

test('a suggestion that changes once Dispatch was pressed changes neither what was sent nor the form', async () => {
  const view = back(), b = await openBefore(view);
  await press(b);
  await tells(b, view, 'v2', { suggestion: none });
  await press(b);
  assert.deepEqual(b.starts().map((s) => s.to), ['XEXB']);
  await b.sent.find((x) => x.url === '/api/flights')!.answer({ error: { message: 'Not now.', code: 'x' } }, 409);
  await tells(b, view, 'v3', { suggestion: { ...way, to: 'XEXC' } });
  assert.equal(b.value(FLIGHT), 'XAMPLE1');
  b.end();
});

test('a flight that is gone from the list can not be sent, and no other takes its place', async () => {
  const view = back(), b = await openBefore(view), [first, ...rest] = airlineLists().flights;
  assert.equal(b.value(FLIGHT), 'XAMPLE1');
  await tells(b, view, 'v2', { lists: airlineLists({ flights: [{ ...first, callsign: 'XAMPLE9' }, ...rest] }) });
  assert.equal(b.value(FLIGHT), 'Choose');
  await press(b);
  assert.deepEqual(b.starts(), []);
  b.end();
});

test('risk 4: no flight there fills none in, and a list that was not read is never said to have none', async () => {
  const other = await openBefore(back({ flights: airlineLists().flights.slice(1) }));
  assert.deepEqual([other.value(FLIGHT), (other.of('fly.pick.where') as HTMLInputElement).value], ['Choose', '']);
  other.end();
  const out = await openBefore(back({ ...unread, at: 'signedOut' }));
  assert.match(stage(out), /XEXA to XEXB/);
  assert.match(stage(out), /You're signed out of vAMSYS\./);
  assert.doesNotMatch(stage(out), /no flight/);
  out.end();
});

test('risk 7: an aircraft the airline does not offer for that flight is not filled in', async () => {
  for (const last of ['XX-AAB', 'XX-ZZZ']) {
    const b = await openBefore(back({}, 'vamsysVatsim', { ...way, registration: last }, last));
    assert.deepEqual(shown(b), ['XAMPLE1', 'Choose'], last);
    await press(b);
    assert.deepEqual(b.starts(), [], last);
    b.end();
  }
});

test('risk 4: without a flight to take the way stands there with the reason, and none is said to be missing', async () => {
  const [first, ...rest] = airlineLists().flights, limit = { at: 'limited', limit: 'Ask again at 10:05Z.', limitSeconds: 600 };
  for (const [what, lists, says] of [
    ['limit, no list', { ...unread, ...limit }, /Ask again at 10:05Z/], ['no answer, no list', { ...unread, at: 'noAnswer' }, /vAMSYS didn't answer/],
    ['limit, older flights', { ...limit, flights: rest }, /Ask again at 10:05Z/], ['no answer, older flights', { at: 'noAnswer', flights: rest }, /vAMSYS didn't answer/],
    ['another day', { flights: [{ ...first, today: false }, ...rest] }, /./],
  ] as [string, Partial<AirlineLists>, RegExp][]) {
    const b = await openBefore(back({ fleet: null, ...lists })), field = b.page.all<HTMLInputElement>('[data-press="fly.pick.where"]')[0];
    assert.match(stage(b), field ? /XEXA to/ : /XEXA to XEXB/, what);
    if (field) assert.deepEqual([field.value, b.value(FLIGHT)], ['XEXB', 'Choose'], what);
    assert.match(stage(b), says, what);
    assert.doesNotMatch(stage(b), /no flight/, what);
    b.end();
  }
});

test('another airline takes its own flight for the way, or none, and never one of the airline before', async () => {
  const view = back(), b = await openBefore(view), [first, ...rest] = airlineLists().flights, other = { name: 'Example Two', from: 'select', choices: 2 } as const;
  assert.equal(b.value(FLIGHT), 'XAMPLE1');
  await tells(b, view, 'v2', { lists: airlineLists({ airline: other, fleet: null, flights: [{ ...first, callsign: 'XOTHER1' }, ...rest] }) });
  assert.equal(b.value(FLIGHT), 'XOTHER1');
  await tells(b, view, 'v3', { lists: airlineLists({ fleet: null, flights: rest }), suggestion: none });
  assert.equal(b.value(FLIGHT), 'Choose');
  await press(b);
  assert.deepEqual(b.starts(), []);
  b.end();
});

const CRAFTS = '/api/airline/aircraft', loads = (b: Open) => b.asked().filter((u) => u === CRAFTS).length;
/** The list each opening of Fly asks for is answered, as the core does: with the list it holds while that is young. */
async function read(b: Open, view: BeforeView) { for (const x of b.sent.filter((s) => s.url === '/api/airline/read')) await x.answer(structuredClone(view.lists)); await tick(); }
/** The aircraft asked for are answered with the list the core holds by now. */
async function aircraft(b: Open, view: BeforeView) { for (const x of b.sent.filter((s) => s.url === CRAFTS)) await x.answer(structuredClone(view.lists)); await tick(); }
const facing = (on: boolean) => Object.defineProperty(document, 'hasFocus', { value: () => on, configurable: true });
const front = async () => { act(() => { window.dispatchEvent(new window.Event('focus')); }); await tick(); };
/** Fly as it stands in front of the pilot, with its list answered. */
async function inFront(view: BeforeView, change?: (b: Open) => Promise<unknown>): Promise<Open> { facing(true); const b = await openBefore(view); await change?.(b); await read(b, view); return b; }

test('risk 1: the aircraft of the flight are read once: not again in front, on a new list or for a second device', async () => {
  const fleet = airlineLists().fleet, view = back({ fleet: null }), b = await openBefore(view);
  facing(true);
  await front();
  assert.equal(loads(b), 0, 'the list this opening asked for is not answered');
  facing(false);
  await read(b, view);
  await front();
  assert.equal(loads(b), 0, 'behind another window');
  await tells(b, view, 'v1b', { lists: { ...view.lists!, at: 'limited' } });
  facing(true);
  await front();
  assert.equal(loads(b), 0, 'at its limit by now');
  await tells(b, view, 'v1', { lists: { ...view.lists!, at: 'ready' } });
  assert.deepEqual(b.sent.filter((x) => x.url === CRAFTS).map((x) => x.body), [{ to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03', version: 'v1' }]);
  view.lists = airlineLists({ version: 'v2', fleet });
  await b.sent.find((x) => x.url === CRAFTS)!.answer(structuredClone(view.lists));
  assert.deepEqual(shown(b), ['XAMPLE1', 'XX-AAA']);
  await front();
  await tells(b, view, 'v3', { lists: airlineLists({ fleet: null }) });
  await front();
  assert.equal(loads(b), 1);
  b.end();
  for (const at of ['ready', 'reading', 'none'] as const) {
    const again = await inFront(back({ fleet: { ...fleet!, at } }));
    assert.equal(loads(again), 0, `opened again, or on a second device: ${at}`);
    again.end();
  }
});

test('risk 1: nothing is read for a kept list, a booking, no suggestion, or while the site is down, at its limit or asks for something', async () => {
  const asks = (more: Partial<AirlineLists>) => back({ fleet: null, ...more });
  const signedOut = asks({});
  signedOut.snapshot.sessions = { ...signedOut.snapshot.sessions, vamsys: 'signedOut' };
  const cases: [string, BeforeView][] = [
    ['kept', asks({ kept: true })], ['open booking', asks({ open: { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXA' } })],
    ['booking', back({ fleet: null }, 'vamsysVatsim', { ...way, kind: 'booking', bookings: 'one' })], ['no suggestion', back({ fleet: null }, 'vamsysVatsim', none)], ['signed out', signedOut],
    ...(['signedOut', 'noAnswer', 'siteDown', 'limited', 'noticesFirst', 'robotCheck', 'reading'] as const).map((at): [string, BeforeView] => [at, asks({ at })]),
  ];
  const told = (more: Partial<BeforeView['snapshot']>) => { const view = asks({}); Object.assign(view.snapshot, more); return view; }, jump = (at: 'working' | 'done' | 'alreadyThere') => told({ jumpseat: { at, icao: 'XEXA' } });
  cases.push(['a limit on a list that was read', asks({ limit: 'Ask again at 10:05Z.', limitSeconds: 600 } as Partial<AirlineLists>)], ['a jumpseat under way', jump('working')], ['still checking', told({ sessions: { ...asks({}).snapshot.sessions, vamsys: 'checking' } })]);
  for (const [what, view, times = 0] of [...cases, ['a jumpseat that is over', jump('done'), 1], ['already there', jump('alreadyThere'), 1]] as [string, BeforeView, number?][]) {
    const b = await inFront(view);
    assert.equal(loads(b), times, what);
    b.end();
  }
});

test('risk 5: another flight the pilot takes meanwhile wins over the aircraft that come late', async () => {
  const view = back({ fleet: null }), b = await inFront(view);
  await b.take(FLIGHT, 'XAMPLE3');
  assert.deepEqual(b.sent.filter((x) => x.url === CRAFTS).map((x) => (x.body as { to: string }).to), ['XEXB', 'XEXC']);
  await b.sent.find((x) => x.url === CRAFTS)!.answer(airlineLists({ version: 'v2' }));
  assert.deepEqual(shown(b), ['XAMPLE3', 'Readin']);
  b.end();
});

test('a reading that was refused says nothing and is not tried again by itself; the box reads once it is opened', async () => {
  const view = back({ fleet: null }), b = await inFront(view);
  await b.sent.find((x) => x.url === CRAFTS)!.answer({ error: { message: 'Not now.', code: 'x' } }, 409);
  await front();
  assert.deepEqual([...shown(b), loads(b)], ['XAMPLE1', 'Choose', 1]);
  assert.doesNotMatch(document.body.textContent!, /Not now\./);
  for (let i = 0; i < 3; i++) { b.page.click(b.boxOf(CRAFT)); await tick(); }
  assert.equal(loads(b), 2);
  b.end();
});

test('bookings that were not read, and a kept list, are never said to be no booking, and Dispatch asks the core to look', async () => {
  const b = await openBefore(back({ kept: true, at: 'none' }, 'vamsysVatsim', { ...way, bookings: 'notKnown' }));
  assert.deepEqual(shown(b), ['XAMPLE1', 'XX-AAA']);
  assert.doesNotMatch(stage(b), /no booking/i);
  await press(b);
  assert.deepEqual(b.starts().map((s) => s.asks), [true]);
  b.end();
});

const kept: Partial<AirlineLists> = { at: 'none', kept: true, fleet: null, keptAirline: 'Example Air', airline: { name: null, from: null, choices: null } as never };
const notBack: Suggestion = { ...none, from: 'XEXA', why: 'noWayBack' };
/** What the airline lists once it is read: it has the pilot at XEXD. */
const there = () => airlineLists({ from: 'XEXD', fleet: null, flights: [{ ...airlineLists().flights[1], from: 'XEXD', callsign: 'XAMPLE4', departs: '10:40' }] });
const title = (b: Open) => stage(b).match(/XEX. to (XEX.)?/)?.[0].trim(), times = (_: Open, text: string) => [...document.body.querySelectorAll('*')].filter((e) => !e.closest('.wl-said')).flatMap((e) => [...e.childNodes]).filter((n) => n.nodeType === 3).map((n) => n.textContent).join('').split(text).length - 1, panel = () => document.querySelector('.wl-select-box__panel');
const inSim = (view: BeforeView) => { Object.assign(view.snapshot.sim, { state: 'running', flightLoaded: true, mainMenu: false }); return view; };
const landed = (view: BeforeView) => { view.snapshot.offer!.from = { icao: 'XEXA', source: 'lastFlight' } as never; Object.assign(view.snapshot.sim, { state: 'off', flightLoaded: false }); return view; };

test('risk 3: a list that comes from another airport leaves From and a chosen flight as they are, and says once where the airline has the pilot', async () => {
  for (const [where, said] of [[inSim, 'Example Air has you at XEXD, your aircraft is at XEXA.'], [landed, 'Example Air has you at XEXD. You landed last at XEXA.']] as const) for (const suggestion of [notBack, way]) {
    const view = where(back(kept, 'vamsysVatsim', suggestion)), b = await openBefore(view);
    assert.equal(times(b, 'has you at'), 0, 'a kept list says nothing of where the pilot is');
    await b.take(FLIGHT, 'XAMPLE3');
    await tells(b, view, 'v2', { lists: there() });
    assert.deepEqual([b.value(FLIGHT), title(b)], ['XAMPLE3', 'XEXA to XEXC']);
    assert.deepEqual([times(b, said), times(b, 'has you at'), times(b, 'no longer')], [1, 1, 0], said);
    assert.ok(!panel());
    await press(b);
    assert.deepEqual(b.starts(), [], 'without its aircraft nothing starts');
    await aircraft(b, view);
    const before = b.asked().length;
    b.page.click(b.boxOf(CRAFT));
    await tick();
    assert.match(panel()!.textContent!, /They come once the flights from XEXA are read\. ?Check again/);
    assert.equal(b.asked().length, before, 'opened, it asks for nothing');
    b.page.click(panel()!.querySelector<HTMLElement>('[data-press="fly.lists.read"]')!);
    await tick();
    assert.deepEqual(b.sent.at(-1)!.body, { again: true });
    b.end();
    const open = where(back(kept, 'vamsysVatsim', suggestion)), c = await openBefore(open);
    await tells(c, open, 'v2', { lists: there() });
    assert.match(title(c)!, /^XEXA to/);
    assert.equal(times(c, 'has you at'), 1);
    assert.equal(c.page.all('.wl-where-to__idea').length, 0, 'no airport is flown to from here');
    c.end();
  }
});

test('risk 3: an airport typed for where to stays, and a flight from another airport is taken by its own row alone', async () => {
  const view = inSim(back(kept, 'vamsysVatsim', notBack)), b = await openBefore(view), field = () => b.of('fly.pick.where') as HTMLInputElement;
  write(field(), 'XE');
  await tells(b, view, 'v2', { lists: there() });
  assert.equal(field().value, 'XE');
  write(field(), 'XEXC');
  for (let i = 0; i < 5; i++) await tick();
  assert.deepEqual([b.value(FLIGHT), field().value], ['Choose', 'XEXC']);
  assert.ok(panel(), 'its rows stand there');
  b.end();
});

test('a flight that is gone from its airport is said once, its list opens once, and no other takes its place', async () => {
  for (const [flight, suggestion] of [['XAMPLE3', notBack], ['XAMPLE1', way]] as const) {
    const view = back(kept, 'vamsysVatsim', suggestion), b = await openBefore(view), said = `Example Air no longer lists ${flight}.`, lists = airlineLists({ fleet: null, flights: airlineLists().flights.filter((f) => f.callsign !== flight) });
    if (suggestion === notBack) await b.take(FLIGHT, flight);
    await tells(b, view, 'v2', { lists: { ...lists, kept: true, at: 'none' } });
    assert.deepEqual([b.value(FLIGHT), times(b, 'no longer')], [flight, 0], 'a kept list says of none that it is gone');
    await tells(b, view, 'v3', { lists });
    assert.deepEqual([b.value(FLIGHT), times(b, said), times(b, 'Choose another flight.')], ['Choose', 1, 1]);
    assert.ok(panel(), 'the list is open');
    b.page.key('Escape');
    await tells(b, view, 'v4', { lists });
    assert.ok(!panel(), 'and not again');
    const field = b.of('fly.pick.where') as HTMLInputElement;
    assert.equal(field.value, flight === 'XAMPLE3' ? 'XEXC' : 'XEXB', 'where to stays');
    await press(b);
    assert.deepEqual(b.starts(), []);
    write(field, '');
    assert.deepEqual([field.value, times(b, said)], ['', 0]);
    b.end();
  }
});

test('the aircraft the pilot chose stands there again after a newer list, read once for it', async () => {
  const fleet = airlineLists().fleet!, view = back({ fleet }, 'vamsysVatsim', notBack), b = await inFront(view);
  await b.take(FLIGHT, 'XAMPLE1');
  await b.sent.find((x) => x.url === CRAFTS)!.answer(structuredClone(view.lists));
  await b.take(CRAFT, 'XX-AAC');
  const late = airlineLists({ readAt: '2026-06-10T09:50:00Z', fleet: { ...fleet, at: 'none', readAt: null, aircraft: [] } as never });
  await tells(b, view, 'v2', { lists: late });
  assert.equal(loads(b), 2);
  await front();
  assert.equal(loads(b), 2, 'once for each list');
  await b.sent.filter((x) => x.url === CRAFTS)[1].answer(airlineLists({ version: 'v3' }));
  assert.deepEqual([...shown(b), loads(b)], ['XAMPLE1', 'XX-AAC', 2]);
  await tells(b, view, 'v4', { lists: { ...late, readAt: '2026-06-10T09:55:00Z' } });
  assert.equal(loads(b), 3, 'and again for the next one');
  b.end();
});

test('while the site is down or at its limit a kept list stays, with its time and the reason', async () => {
  for (const [more, why] of [[{ at: 'noAnswer' }, /vAMSYS didn't answer\. These are the flights from before\./], [{ at: 'limited', limit: 'vAMSYS has a fault. wayPoint tries again at 10:05Z.', limitSeconds: 600 }, /vAMSYS has a fault\..*These are the flights from before\./], [{ at: 'reading' }, /Reading your flights/]] as [object, RegExp][]) {
    const b = await openBefore({ ...back({ ...kept, ...more }, 'vamsysVatsim', notBack), open: FLIGHT });
    assert.match(document.body.textContent!, why);
    assert.equal(b.options().length, 4);
    assert.match(panel()!.textContent!, /Read 09:48Z\./);
    assert.doesNotMatch(panel()!.textContent!, /lists/);
    b.page.click(b.options().find((o) => o.textContent!.includes('XAMPLE3'))!);
    await tick();
    assert.equal(b.value(FLIGHT), 'XAMPLE3');
    b.end();
  }
});

test('risk 3: a list of another airport that comes while the kept one is open can be chosen from at once', async () => {
  const view = Object.assign(inSim(back(kept, 'vamsysVatsim', notBack)), { open: FLIGHT }), b = await openBefore(view);
  await tells(b, view, 'v2', { lists: there() });
  assert.match(panel()!.textContent!, /The flights Example Air lists from XEXD\./);
  assert.doesNotMatch(panel()!.textContent!, /no longer listed/);
  b.page.click(b.options()[0]);
  await tick();
  assert.deepEqual([b.value(FLIGHT), title(b)], ['XAMPLE4', 'XEXD to XEXC']);
  b.end();
});

test('a flight of one airline never stays under another', async () => {
  for (const keptAirline of ['Example Air', undefined]) for (const suggestion of [notBack, way]) {
    const view = back({ ...kept, keptAirline }, 'vamsysVatsim', suggestion), b = await openBefore(view);
    if (suggestion === notBack) await b.take(FLIGHT, 'XAMPLE3');
    await tells(b, view, 'v2', { lists: { ...there(), airline: { name: 'Example Two', from: 'select', choices: 2 } } });
    assert.equal(b.value(FLIGHT), 'Choose', `${keptAirline}`);
    b.end();
  }
});

test("after the pilot's own jumpseat the aircraft's box leads to the flights from there", async () => {
  const view = back(kept, 'vamsysVatsim', notBack), b = await openBefore(view);
  await b.take(FLIGHT, 'XAMPLE3');
  view.snapshot.jumpseat = { at: 'done', icao: 'XEXD' };
  await tells(b, view, 'v2', { lists: there(), suggestion: { ...notBack, from: 'XEXD' } });
  await aircraft(b, view);
  b.page.click(b.boxOf(CRAFT));
  await tick();
  b.page.click([...panel()!.querySelectorAll<HTMLElement>('button')].find((x) => x.textContent === 'Choose another flight')!);
  for (let i = 0; i < 5; i++) await tick();
  assert.match(panel()!.textContent!, /XAMPLE4/);
  b.end();
});

const noWay = (lists: Partial<AirlineLists> = {}, suggestion = way) => back({ flights: airlineLists().flights.slice(1), fleet: null, ...lists }, 'vamsysVatsim', suggestion);
const JUMP = 'fly.jumpseat.other', links = (b: Open) => b.page.all<HTMLElement>(`[data-press="${JUMP}"]`).map((e) => e.textContent), NONE_BACK = 'Example Air lists no flight back to XEXB.', PICKED = "The way back, from Example Air's flights.";

test('who picked the flight is said once, by the name of the airline whose list has it, and no more once the pilot chose', async () => {
  const view = back(), b = await openBefore(view);
  assert.equal(times(b, PICKED), 1);
  await tells(b, view, 'v2', { lists: airlineLists({ airline: { name: 'Example Two', from: 'select', choices: 2 } }) });
  assert.deepEqual([times(b, PICKED), times(b, "The way back, from Example Two's flights.")], [0, 1]);
  await b.take(FLIGHT, 'XAMPLE3');
  assert.equal(times(b, 'The way back'), 0);
  b.end();
  for (const [what, one, says] of [['kept', back(kept), PICKED], ['own route', back({}, 'simbriefOffline'), 'The way back.'], ['free flight', back({}, 'justFly'), 'The way back.']] as const) {
    const c = await openBefore(one);
    assert.deepEqual([times(c, says), times(c, 'The way back')], [1, 1], what);
    c.end();
  }
});

test('on to the planned airport, or with a booking, nothing is called the way back', async () => {
  const onward = { ...way, kind: 'plannedAirport' } as const, unsure = { ...onward, bookings: 'notKnown' } as const;
  for (const [view, says, there] of [
    [back({}, 'vamsysVatsim', onward), "On to XEXB, from Example Air's flights.", 0], [back({}, 'simbriefOffline', onward), 'On to XEXB.', 0], [back({}, 'justFly', onward), 'On to XEXB.', 0],
    [inSim(noWay({}, onward)), 'Example Air lists no flight to XEXB.', 1], [landed(noWay({}, unsure)), 'Example Air lists no flight to XEXB.', 0], [inSim(noWay({ cut: true }, onward)), 'lists no flight', null],
  ] as const) {
    const on = await openBefore(view);
    if (there === null) assert.equal(times(on, says), 0);
    else assert.deepEqual([times(on, says), on.page.all(`.wl-page-before__ask [data-press="${JUMP}"]`).length, links(on).length], [1, there, there], says);
    if (there) { on.page.click(on.of(JUMP)); await tick(); assert.equal(on.of('fly.jumpseat').textContent, 'Jumpseat to XEXB'); }
    on.end();
  }
  for (const view of [back({}, 'vamsysVatsim', { ...way, kind: 'plannedAirport' }), noWay({}, { ...way, kind: 'plannedAirport' }), suggests(foundViews.noPlan(), { ...way, kind: 'booking', bookings: 'one' })]) {
    const b = await openBefore(view);
    assert.doesNotMatch(stage(b), /way back|flight back/i);
    b.end();
  }
});

test('the sentence is read aloud once: not again as the aircraft come, or on a newer list', async () => {
  const fleet = airlineLists().fleet!, view = back({ fleet: null }), b = await openBefore(view), heard = new Set<string>(), hear = () => heard.add(b.page.find('.wl-sentence [role="status"]').textContent!);
  hear();
  for (const [version, now] of [['v2', { ...fleet, at: 'reading', aircraft: [] }], ['v3', fleet], ['v4', fleet]] as const) { await tells(b, view, version, { lists: airlineLists({ fleet: now as never }) }); hear(); }
  assert.deepEqual([...heard], [PICKED]);
  b.end();
});

test('risk 8: without a flight back the jumpseat is offered with that airport, and nobody moves before the press that names it', async () => {
  const view = inSim(noWay()), b = await openBefore(view), moves = () => b.sent.filter((x) => x.url === '/api/airline/jumpseat').map((x) => x.body);
  assert.deepEqual([times(b, NONE_BACK), links(b), b.value(FLIGHT)], [1, ['Jumpseat to another airport'], 'Choose']);
  const asked = b.asked().length;
  b.page.click(b.of(JUMP));
  await tick();
  assert.deepEqual([b.value('fly.pick.jumpseat'), b.of('fly.jumpseat').textContent, b.asked().length], ['XEXB', 'Jumpseat to XEXB', asked]);
  assert.equal(times(b, 'flight back'), 0);
  await b.typed('fly.pick.jumpseat', 'XEXC');
  assert.deepEqual([b.of('fly.jumpseat').textContent, moves()], ['Jumpseat to XEXC', []]);
  b.page.click(b.of('fly.jumpseat'));
  await tick();
  assert.deepEqual(moves(), [{ icao: 'XEXC', notThrough: false }]);
  b.end();
});

test('risk 8: no jumpseat is offered for the way back with a booking open or not known, or without an airline', async () => {
  for (const sim of [inSim, landed]) for (const bookings of ['notKnown', 'one', 'moreMayBeOpen'] as const) {
    const b = await openBefore(sim(noWay({}, { ...way, bookings })));
    assert.deepEqual([times(b, NONE_BACK), links(b)], [1, []], bookings);
    b.end();
  }
  const jump = inSim(noWay());
  jump.snapshot.jumpseat = { at: 'working', icao: 'XEXB' };
  for (const [what, view] of [['open booking', noWay({ open: { from: 'XEXA', to: 'XEXC', listName: null, listCode: 'XEXA' } })], ['own route', back({}, 'simbriefOffline')], ['a jumpseat under way', jump]] as const) {
    const b = await openBefore(inSim(view));
    assert.deepEqual(links(b), [], what);
    b.end();
  }
});

test('risk 8: no second way to a jumpseat stands beside that of the aircraft elsewhere, and none while the last one did not go', async () => {
  const elsewhere = inSim(noWay()), failed = inSim(noWay());
  elsewhere.snapshot.offer!.from = { icao: 'XEXD', source: 'sim' };
  failed.snapshot.jumpseat = { at: 'notPressed', icao: 'XEXB' };
  for (const [view, there] of [[elsewhere, ['Another airport']], [failed, []]] as const) {
    const b = await openBefore(view);
    assert.deepEqual([times(b, NONE_BACK), links(b)], [1, there]);
    b.end();
  }
});

test('an empty list keeps its words and has the jumpseat beside them, under the same rules; with the planner off the link stands under the boxes', async () => {
  const none = { flights: [], fleet: null }, off = switchedOff(inSim(noWay()), ['simbrief']);
  for (const [view, says, at, there] of [
    [inSim(noWay(none)), 'Example Air has no flight from XEXA.', '.wl-page-before__ask', 1], [inSim(noWay(none, { ...way, bookings: 'notKnown' })), 'Example Air has no flight from XEXA.', '.wl-page-before__ask', 0],
    [landed(noWay(none, { ...way, bookings: 'notKnown' })), 'Example Air has no flight from XEXA.', '.wl-page-before__under', 0], [off, NONE_BACK, '.wl-page-before__under', 1],
  ] as const) {
    const b = await openBefore(view);
    assert.deepEqual([times(b, says), links(b).length, b.page.all(`${at} [data-press="${JUMP}"]`).length], [1, there, there], says);
    b.end();
  }
});

test('while no flight is there to fill in, the way back is named and nothing asks where to', async () => {
  const older = { flights: airlineLists().flights.slice(1), fleet: null };
  for (const [lists, to, says] of [[unread, 'wayBack', 'The way back.'], [unread, 'plannedAirport', 'On to XEXB.'], [{ ...older, at: 'noAnswer' }, 'wayBack', 'The way back.'], [{ ...older, kept: true, at: 'none' }, 'wayBack', 'The way back.']] as const) {
    const b = await openBefore(back(lists, 'vamsysVatsim', { ...way, kind: to })), what = JSON.stringify(lists).slice(0, 40);
    assert.deepEqual([times(b, says), times(b, 'where do you want to go')], [1, 0], what);
    assert.doesNotMatch(b.said(), /\?|Ready/, what);
    write(b.of('fly.pick.where') as HTMLInputElement, '');
    assert.equal(times(b, says), 0, 'taken out, it is not the way back any more');
    b.end();
  }
});

test('once the airport is typed, that there is no flight to it is said once', async () => {
  const b = await openBefore(inSim(noWay()));
  write(b.of('fly.pick.where') as HTMLInputElement, 'XEXB');
  for (let i = 0; i < 6; i++) await tick();
  assert.deepEqual([times(b, 'no flight'), times(b, 'Example Air has no flight from XEXA to XEXB.')], [1, 1]);
  b.end();
});

test('risk 6: with another case in front the unsent report still stands above the way back', async () => {
  const view = back();
  Object.assign(view.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' });
  view.snapshot.sessions = { ...view.snapshot.sessions, vamsys: 'signedOut' };
  const b = await openBefore(view), lines = b.page.all('.wl-page-before__line').map((e) => e.textContent!), at = (says: string) => lines.findIndex((l) => l.includes(says));
  assert.match(b.said(), /signed out/);
  assert.ok(at('XAMPLE9 was not seen as sent') >= 0 && at('XAMPLE9 was not seen as sent') < at(PICKED), lines.join(' | '));
  b.end();
});

test('a list that is cut, kept, not read or of another day never says that there is no flight back, and offers no jumpseat for it', async () => {
  const [first, ...rest] = airlineLists().flights;
  for (const more of [{ cut: true }, kept, { flights: [{ ...first, today: false }, ...rest] }, { from: 'XEXD' }, ...(['reading', 'signedOut', 'noAnswer', 'limited', 'noticesFirst'] as const).map((at) => ({ at }))] as Partial<AirlineLists>[]) {
    const b = await openBefore(inSim(noWay(more))), what = JSON.stringify(more).slice(0, 60);
    assert.deepEqual([times(b, 'flight back'), links(b).filter((x) => x === 'Jumpseat to another airport')], [0, []], what);
    b.end();
  }
});

test('risk 6: a report not seen as sent stands above the way back with its presses, and Dispatch is the quiet button', async () => {
  for (const [view, says] of [[back(), PICKED], [inSim(noWay()), NONE_BACK]] as const) {
    Object.assign(view.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' });
    const b = await openBefore(view), words = b.page.find('.wl-sentence'), line = b.page.all('.wl-page-before__line').find((e) => e.textContent!.includes(says))!, filled = b.page.all('.wl-app-shell__stage .wl-button').filter((e) => !/wl-button--(quiet|link)/.test(e.className));
    assert.equal(words.querySelector('[role="status"]')!.textContent, 'The report for XAMPLE9 was not seen as sent. Look in Pegasus before you fly.');
    assert.ok(words.compareDocumentPosition(line) & 4, 'the way back stands under it');
    assert.equal(times(b, says), 1);
    assert.deepEqual([filled.map((e) => e.textContent), b.of('fly.reportSent').textContent, b.of('fly.withoutReport').textContent], [['Open Pegasus'], "It's sent", 'Finish without it']);
    if (says === PICKED) assert.match(b.of('fly.dispatch').className, /wl-button--quiet/);
    b.end();
  }
});
