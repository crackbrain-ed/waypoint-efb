// After a flight the page before the next one fills in the way back: what stands there, what is sent, and that nothing of the pilot's is written over.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { AirlineLists, Suggestion } from '../../state.ts';
import { airlineLists, before, foundViews, type BeforeView } from '../../testing/beforeViews.ts';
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
  assert.deepEqual([...shown(b), b.value('fly.pick.time')], ['XAMPLE1', 'XX-AAA', '10:00Z in about 10 min']);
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
    assert.doesNotMatch(stage(b), /has no flight/, what);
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
