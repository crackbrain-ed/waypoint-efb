// What the start page of today told beside its controls, on the page before a flight: how long until off blocks, what a route flown before was
// like, what the airline has from where the aircraft stands, what booking by hand leads to, and the tips that "Show tips" governs.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { ListsAt } from '../../state.ts';
import { airlineLists, away, before, beforeViews, caseViews, switchedOff, type BeforeView } from '../../testing/beforeViews.ts';
import { close, document, media } from '../../testing/dom.ts';
import { openBefore } from '../../testing/openBefore.ts';
import { flyLines } from '../../tips.ts';

after(close);
afterEach(() => { media.phone = false; });
type Open = Awaited<ReturnType<typeof openBefore>>;
const plain = (e: Element | null | undefined) => e?.textContent?.trim().replace(/\s+/g, ' ') ?? '';
const all = (b: Open, at: string) => b.page.all(at).map(plain).join(' | ');
const own = { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' };
const tips = (view: BeforeView, showTips: boolean): BeforeView => { view.snapshot.look = { panelOpacity: 100, showTips, reduceMotion: false }; return view; };
const box = (b: Open, press: string) => b.page.all(`[data-press="${press}"]`)[0];
/** A list lies over the page. */
const inList = (at: string) => [...document.querySelectorAll(at)].map(plain).join(' | ');
async function listOf(view: BeforeView, open: string) {
  const b = await openBefore({ ...view, open }), said = { explain: inList('.wl-select-box__explain'), rows: inList('[role="option"]') };
  b.end();
  return said;
}

test('F16: the box of off blocks says how long it is until then, in every kind of flight and on a phone too', async () => {
  for (const phone of [false, true]) for (const [view, says] of [[before('simbriefVatsim', own), 'in 40 min'], [before('vamsysVatsim', { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' } }), 'in 13 min']] as const) {
    media.phone = phone;
    const b = await openBefore(view), time = box(b, 'fly.pick.time').querySelector('.wl-select-box__second');
    assert.equal(plain(time), says);
    assert.ok(time!.hasAttribute('data-keep'), 'no width takes it away');
    b.end();
  }
});

test('risk 3: a time that has gone by is said as gone by', async () => {
  const gone = await openBefore(before('simbriefVatsim', { ...own, departureTime: '09:45' }));
  assert.equal(plain(box(gone, 'fly.pick.time').querySelector('.wl-select-box__second')), '5 min ago');
  gone.end();
});

const offBlocks = async (view: BeforeView) => { const b = await openBefore(view), said = plain(box(b, 'fly.pick.time').querySelector('.wl-select-box__value')); b.end(); return said; };
test('risk 3: a plan says its time and that it is the plan\'s, never how long until then, whatever its day', async () => {
  for (const day of ['2026-06-09', '2026-06-10', '2026-06-11']) {
    const view = beforeViews.plan();
    view.snapshot.offer!.plan!.departs = `${day}T10:15:00Z`;
    assert.equal(await offBlocks(view), '10:15Z plan', day);
  }
});

test('risk 3: a flight of the airline counts to its own day, also with midnight between, and nothing past 12 hours', async () => {
  const at = async (now: string, scheduledAt: string) => {
    const departs = scheduledAt.slice(11, 16), booked = { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs } }, view = before('vamsysVatsim', booked), lists = airlineLists();
    view.snapshot.now = now;
    return offBlocks({ ...view, lists: { ...lists, flights: [{ ...lists.flights[0], departs, scheduledAt }] } });
  };
  assert.equal(await at('2026-06-10T09:50:00Z', '2026-06-10T10:15:00Z'), '10:15Z in 25 min');
  assert.equal(await at('2026-06-10T09:50:00Z', '2026-06-11T10:15:00Z'), '10:15Z');
  assert.equal(await at('2026-06-10T23:50:00Z', '2026-06-11T00:15:00Z'), '00:15Z in 25 min');
});

test('F16: a route flown before says its distance, its time and the day it was flown last', async () => {
  const { rows } = await listOf(before('simbriefVatsim', { ...own, to: null }), 'fly.pick.to');
  assert.match(rows, /XEXB.*flown 7 times, last 3 Jun.*190 NM, 0 h 40/);
  assert.doesNotMatch(rows, /XEXD/, 'no route of another airport');
});

test('F16 and risk 2: with the aircraft elsewhere it is said that the airline has no flight from there, and only of a whole list that was read', async () => {
  const none = 'No flight from XEXA in vAMSYS.', says = async (view: BeforeView) => { const b = await openBefore(view), words = all(b, '.wl-app-shell__stage'); b.end(); return words; };
  assert.ok((await says(away())).includes(none));
  const row = airlineLists().flights[0];
  assert.ok(!(await says(away({ flights: [{ ...row, from: 'XEXA' }] }))).includes('No flight from'), 'one is there');
  assert.ok(!(await says(away({ cut: true }))).includes('No flight from'), 'the list is longer than what was read');
  assert.ok(!(await says(away({ at: 'noAnswer' }))).includes('No flight from'), 'not read now');
  assert.ok(!(await says(caseViews.jumping())).includes('No flight from'), 'a jumpseat runs');
});

const hand = (at: ListsAt, from: string | null = null): BeforeView => ({ ...before('vamsysVatsim'), lists: airlineLists({ at, readAt: null, flights: [], fleet: null, from, ...(at === 'notInUse' && { off: 'Its plugin does not work.' }), ...(at === 'limited' && { limit: 'Ask again at 10:05Z.' }) }) });
test('F16 and risk 1: booking by hand says what follows, and that wayPoint sees it only where it can', async () => {
  const second = async (view: BeforeView) => { const b = await openBefore(view), words = all(b, '.wl-app-shell__stage .wl-sentence__words'); b.end(); return words; };
  for (const at of ['unreadable', 'noAnswer'] as const) assert.match(await second(hand(at)), /Press Dispatch, then choose and book your flight in vAMSYS\. wayPoint sees the booking, reads its plan and goes on\. Press Open vAMSYS, so wayPoint knows your airport\.$/, at);
  for (const at of ['noWindow', 'notInUse', 'limited'] as const) assert.doesNotMatch(await second(hand(at)), /wayPoint sees|Press Open vAMSYS/, at);
  // The airport is known already.
  const known = hand('unreadable');
  known.snapshot.airlineAirport = { icao: 'XEXA', at: '2026-06-10T09:00:00Z' } as never;
  assert.doesNotMatch(await second(known), /Press Open vAMSYS/);
  // Nobody reads a plan with the planner's plugin off.
  assert.match(await second(switchedOff(hand('unreadable'), ['simbrief'])), /wayPoint sees the booking and goes on\./);
});

test('F12: the line of the page stands under its greeting, one for each kind of flight, and "Show tips" takes it away', async () => {
  for (const [way, line] of [['vamsysVatsim', flyLines.airline], ['simbriefOffline', flyLines.planned], ['justFly', flyLines.free]] as const) for (const on of [true, false]) {
    const b = await openBefore(tips(before(way), on));
    assert.match(all(b, '.wl-greeting'), /where do you want to go today\?/);
    assert.equal(all(b, '.wl-greeting__second'), on ? line : '', way);
    b.end();
  }
});

test('F12 and risk 4: the tips of the callsign and of the routes flown before stand in their lists, and "Show tips" takes them away', async () => {
  const online = before('simbriefVatsim', own), offline = before('simbriefOffline', own), where = before('simbriefVatsim', { ...own, to: null });
  assert.equal((await listOf(online, 'fly.pick.call')).explain, 'Filled into SimBrief and handed over for vPilot. Remembered.');
  assert.equal((await listOf(offline, 'fly.pick.call')).explain, 'Optional. Filled into SimBrief. Remembered.');
  assert.equal((await listOf(where, 'fly.pick.to')).explain, 'Where you flew before from XEXA, or any airport you type.');
  for (const [view, open] of [[online, 'fly.pick.call'], [where, 'fly.pick.to'], [online, 'fly.pick.time'], [online, 'fly.pick.profile'], [before('vamsysVatsim'), 'fly.pick.way']] as const) {
    assert.notEqual((await listOf(tips(view, true), open)).explain, '', open);
    assert.equal((await listOf(tips(view, false), open)).explain, '', open);
  }
  // How things stand is no tip.
  assert.match((await listOf(tips(before('vamsysVatsim'), false), 'fly.pick.craft')).explain, /They come with the flight/);
});
