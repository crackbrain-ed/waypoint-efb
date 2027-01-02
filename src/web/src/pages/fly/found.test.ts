// The question before a flight of the airline, by the numbered risks of its task: what stands there, and what each press sends.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { airlineLists, before, foundView, foundViews, type BeforeView } from '../../testing/beforeViews.ts';
import { openBefore as openPage } from '../../testing/openBefore.ts';
import { act, close, document, media, window } from '../../testing/dom.ts';
import { tick } from '../../testing/line.ts';

after(close);
// A test that fails leaves its page open, and its clocks would keep the run from ending.
const left = new Set<() => void>();
afterEach(() => { media.phone = false; left.forEach((end) => end()); });
async function openBefore(...how: Parameters<typeof openPage>) {
  const b = await openPage(...how), end = () => { left.delete(end); b.end(); };
  left.add(end);
  return { ...b, end };
}
type Open = Awaited<ReturnType<typeof openBefore>>;
type Name = keyof typeof foundViews;
const names = Object.keys(foundViews) as Name[], STAGE = '.wl-app-shell__stage';
const said = (e: Element) => e.textContent!.trim().replace(/\s+/g, ' ');
/** The presses of the question and Dispatch, the filled one apart. */
const presses = (b: Open) => b.page.all<HTMLButtonElement>(`${STAGE} :is(.wl-app-shell__side, .wl-step-note__outs) button`);
const filled = (b: Open) => b.page.all<HTMLButtonElement>(`${STAGE} .wl-button:not(.wl-button--link, .wl-button--quiet)`);
const links = (b: Open) => b.page.all<HTMLButtonElement>('.wl-step-note__outs button');
const words = (b: Open) => said(b.page.find(`${STAGE} .wl-sentence__words`)).replace(new RegExp(` ?${links(b).map(said).join(' ?')}$`), '').trim();
const posts = (b: Open) => b.sent.filter((x) => !['/api/sessions/check', '/api/airline/read'].includes(x.url)).map((x) => [x.url, x.body && Object.keys(x.body as object).length ? x.body : null]);
const HAVE = 'You have a booking, XEXA to XEXB.', ANOTHER = 'Another flight', FLY = ['/api/found/fly', { scenario: 'vamsysVatsim', from: 'XEXA', to: 'XEXB' }], LOOK = ['/api/found/look', null], OTHER = ['/api/found/other', null], OPEN = ['/api/airline/open', null], ON = ['/api/found/go-on', null], SIGN = ['/api/found/sign-in', null], LEAVE = ['/api/found/leave', null];
const cases: Record<Name, [string, [string, unknown][]]> = {
  looking: ['wayPoint looks at what you have. 90 seconds at most. Nothing is booked meanwhile.', []],
  signsIn: ["You're signed out of vAMSYS. Answer it there. wayPoint goes on by itself.", [['Sign in', SIGN], ['Go on', ON], ['Fly without the airline', LEAVE]]],
  proven: [`${HAVE} Its plan is ready, made 09:12Z.`, [['Fly this booking', FLY], [ANOTHER, OTHER]]],
  asked: [`${HAVE} SimBrief's latest plan is XEXA to XEXB, made 09:12Z. Is it this booking's?`, [['Use this plan', ['/api/found/fly', { scenario: 'vamsysVatsim', from: 'XEXA', to: 'XEXB', plan: 'plan-1' }]], ['Not this plan', ['/api/found/not-its-plan', { plan: 'plan-1' }]], [ANOTHER, OTHER]]],
  noPlan: [`${HAVE} Its plan is not in SimBrief.`, [['Fly this booking', FLY], [ANOTHER, OTHER]]],
  otherOne: [`${HAVE} Its plan is not in SimBrief. SimBrief's latest plan is XEXA to XEXC.`, [['Fly this booking', FLY], [ANOTHER, OTHER]]],
  planUnread: [HAVE, [['Fly this booking', FLY], [ANOTHER, OTHER]]],
  stays: ['XEXA to XEXB stays booked. Pegasus takes your oldest booking first, so it will show that flight. To fly something else, change the booking in vAMSYS yourself.', [['Open bookings', OPEN], ['Fly this booking', FLY], ['Look again', LOOK]]],
  routeUnread: ["You have a booking in vAMSYS. wayPoint doesn't know which.", [['Open bookings', OPEN], ['Go on', ON], ['Look again', LOOK], [ANOTHER, OTHER]]],
  flownBefore: ['This booking was flown on 9 Jun and its report was sent. vAMSYS still shows it.', [['Open bookings', OPEN], [ANOTHER, OTHER]]],
  tracked: ['Pegasus is tracking XEXA to XEXB.', [['Fly this one', FLY], [ANOTHER, OTHER]]],
  trackedOther: ['Pegasus is tracking a flight.', [['Look again', LOOK], [ANOTHER, OTHER]]],
  endThere: ['End the flight in Pegasus first. wayPoint presses nothing there.', [['Look again', LOOK]]],
  out: ["You're signed out of vAMSYS, so your bookings were not read.", [['Sign in', SIGN], ['Fly without the airline', LEAVE], ['Look again', LOOK]]],
  unread: ["wayPoint doesn't know if you have a booking.", [['Look again', LOOK], ['Go on', ON]]],
  unreadLimit: ["wayPoint doesn't know if you have a booking. wayPoint has read your flights often enough for now. Ask again at 10:05Z.", [['Look again', LOOK], ['Go on', ON]]],
  unreadAsks: ["wayPoint doesn't know if you have a booking.", [['Look again', LOOK], ['Sign in', SIGN], ['Go on', ON]]],
  unreadNotices: ['vAMSYS has 3 NOTAMs you must read first. Read them there.', [['Open the NOTAMs', ['/api/airline/notices', null]], ['Look again', LOOK], ['Go on', ON]]],
  unreadOff: ["wayPoint doesn't know if you have a booking.", [['Go on', ON], ['Open bookings', OPEN]]],
  unreadAlone: ["wayPoint doesn't know if you have a booking.", [['Look again', LOOK]]],
  endOpen: ['The report for XEXB waits for your answer.', [['Answer it', null], ['End without a report', ['/api/flights/example-9/asks/completePegasus/skip', null]]]],
};

test('risks 1 and 3: every case has its words and its ways on, each press sends its one request once, and one button is filled, on the PC and on a phone', async () => {
  for (const phone of [false, true]) for (const name of names) {
    media.phone = phone;
    const [text, ways] = cases[name], b = await openBefore(foundViews[name]()), at = `${name}, ${phone ? 'phone' : 'PC'}`;
    assert.equal(words(b), text, at);
    // The form is free where no Dispatch waits, and then its box or its Dispatch stands beside, quiet.
    assert.deepEqual(presses(b).map(said).filter((x) => x !== 'Dispatch').sort(), ways.map(([label]) => label).sort(), at);
    assert.deepEqual(filled(b).map(said), ways.slice(0, 1).map(([label]) => label), at);
    b.end();
    for (const [label, want] of ways) {
      const p = await openBefore(foundViews[name]()), button = presses(p).find((e) => said(e) === label)!;
      p.page.click(button);
      p.page.click(button);
      await tick();
      assert.deepEqual(posts(p), want ? [want] : [], `${at}: ${label}`);
      p.end();
    }
  }
});

test('nothing starts, books or opens the airline while the look runs, and no Dispatch stands beside a question', async () => {
  for (const name of names.filter((n) => n !== 'unreadAlone')) {
    const b = await openBefore(foundViews[name]());
    assert.equal(b.page.all('[data-press="fly.dispatch"], [data-press="fly.missing"], [data-press="fly.lists.show"], [data-press="fly.lists.read"], [data-press="fly.lists.aircraft"]').length, 0, name);
    if (name === 'looking') assert.equal(b.page.all('.wl-app-shell__side button, .wl-step-note__outs button, .wl-select-box').length, 0);
    b.end();
  }
});

test('a core that is lost takes no press, and a second press waits for the first', async () => {
  for (const name of names) {
    const b = await openBefore(foundViews[name](), { lost: true });
    for (const e of presses(b)) { assert.ok(e.disabled, `${name}: ${said(e)}`); b.page.click(e); }
    await tick();
    assert.deepEqual(posts(b), [], name);
    b.end();
  }
  const b = await openBefore(foundViews.stays()), [open, fly, look] = ['Open bookings', 'Fly this booking', 'Look again'].map((x) => presses(b).find((e) => said(e) === x)!);
  b.page.click(fly);
  b.page.click(look);
  b.page.click(open);
  await tick();
  assert.deepEqual(posts(b), [FLY]);
  b.end();
});

test("risk 4: the booking's number is not on the page, whatever the core were to send, and each row says when it was read", async () => {
  const NUMBER = '7400123';
  for (const name of names) {
    const view = foundViews[name]();
    Object.assign(view.snapshot.found!, { number: NUMBER, rows: view.snapshot.found!.rows.map((r) => ({ ...r, number: NUMBER, booking: { number: NUMBER } })) });
    Object.assign(view.lists!, view.lists!.open && { open: { ...view.lists!.open, number: NUMBER } });
    const b = await openBefore(view);
    assert.ok(!document.documentElement.outerHTML.includes(NUMBER), name);
    b.end();
  }
  const rows = async (name: Name) => { const b = await openBefore(foundViews[name]()), all = b.page.all('.wl-step-note__row').map(said); b.end(); return all; };
  assert.deepEqual(await rows('proven'), ['Booking XEXA to XEXB vAMSYS, read 10:01Z', 'Plan XEXA to XEXB SimBrief, made 09:12Z']);
  assert.deepEqual(await rows('noPlan'), ['Booking XEXA to XEXB vAMSYS, read 10:01Z', 'Plan None for this booking SimBrief, read 10:01Z']);
  assert.deepEqual(await rows('unread'), ["Booking vAMSYS didn't answer"]);
  assert.deepEqual(await rows('unreadNotices'), ['Booking Not known until the NOTAMs are read']);
  // While the look still runs the sentence does not say it yet.
  const b = await openBefore(foundView([], { since: '2026-06-10T10:00:40Z', until: '2026-06-10T10:02:10Z', places: [{ place: 'airline', at: 'notRead', why: 'noticesFirst' }] }, { at: 'noticesFirst', notices: 3, fleet: null }));
  assert.deepEqual(b.page.all('.wl-step-note__row').map(said), ['vAMSYS vAMSYS has 3 NOTAMs you must read first']);
  b.end();
  assert.deepEqual(await rows('looking'), ['vAMSYS Reading your bookings', 'Pegasus Read 10:01Z', 'SimBrief Not read yet']);
});

test("the page tells the core that the pilot is back, only where the bookings can be opened, and a booking that is gone leaves the form free", async () => {
  const back = () => act(() => { window.dispatchEvent(new window.Event('focus')); });
  for (const [name, want] of [['stays', 1], ['flownBefore', 1], ['proven', 0], ['looking', 0]] as const) {
    const b = await openBefore(foundViews[name]());
    back();
    await tick();
    assert.equal(posts(b).filter(([url]) => url === '/api/found/back').length, want, name);
    b.end();
  }
  const b = await openBefore({ ...foundViews.stays(), lists: airlineLists() }), free = { ...before('vamsysVatsim', { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' }, registration: 'XX-AAA' }).snapshot, found: { places: [], rows: [], starts: false, noBooking: '2026-06-10T10:01:00Z' } } as Snapshot;
  b.page.update(free);
  await tick();
  assert.deepEqual([links(b).length, filled(b).map(said)], [0, ['Dispatch']]);
  b.end();
  const ready = await openBefore({ ...before('vamsysVatsim'), snapshot: free });
  assert.equal(words(ready), 'Ready. No booking open, read 10:01Z.');
  assert.deepEqual(filled(ready).map(said), ['Dispatch']);
  ready.end();
});

test("a tracker that follows the booking asks about its plan too, with the booking's own presses", async () => {
  const asked = foundViews.asked().snapshot.found!.rows[0], tracked = (): BeforeView => foundView([{ ...asked, case: 'tracked' }, asked]);
  const b = await openBefore(tracked());
  assert.equal(words(b), "Pegasus is tracking XEXA to XEXB. SimBrief's latest plan is XEXA to XEXB, made 09:12Z. Is it this booking's?");
  b.end();
  for (const [label, want] of cases.asked[1]) {
    const p = await openBefore(tracked());
    p.page.click(presses(p).find((e) => said(e) === label)!);
    await tick();
    assert.deepEqual(posts(p), [want], label);
    p.end();
  }
});

test('what waits for the question is shown as it was asked, and another choice takes it back', async () => {
  const net = (b: Open) => said(b.page.find('[data-v="pre.net"] [aria-checked="true"]')), waiting = () => { const v = foundViews.routeUnread(); Object.assign(v.snapshot.found!, { scenario: 'vamsysVatsim' }); return v; };
  const b = await openBefore(waiting());
  assert.equal(net(b), 'VATSIM');
  b.page.click(b.page.all<HTMLButtonElement>('[data-v="pre.net"] button').find((e) => said(e) === 'Offline')!);
  await tick();
  assert.deepEqual(posts(b), [LEAVE]);
  assert.equal(net(b), 'VATSIM', 'until the core has let it go it is what "Go on" starts');
  b.page.update({ ...waiting().snapshot, found: { places: [], rows: [], starts: false } } as Snapshot);
  await tick();
  assert.equal(net(b), 'Offline');
  b.end();
  // A page with a choice of its own, such as the phone's.
  const other = await openBefore({ ...before('simbriefVatsim'), snapshot: { ...before('simbriefVatsim').snapshot, found: { ...foundViews.proven().snapshot.found!, scenario: 'vamsysOffline' } } });
  assert.equal(net(other), 'Offline');
  other.page.click(filled(other)[0]);
  await tick();
  assert.deepEqual(posts(other), [['/api/found/fly', { scenario: 'vamsysOffline', from: 'XEXA', to: 'XEXB' }]]);
  other.end();
});

test('"Go on" is drawn while the look waits for the pilot only where the core takes it, and a phone does not use up the look for coming back', async () => {
  for (const goesOn of [true, false]) for (const starts of [true, false]) {
    const view = foundViews.signsIn();
    Object.assign(view.snapshot.found!, { goesOn, starts });
    const b = await openBefore(view);
    assert.equal(presses(b).some((e) => said(e) === 'Go on'), goesOn);
    b.end();
  }
  const b = await openBefore({ ...foundViews.stays(), device: true });
  act(() => { window.dispatchEvent(new window.Event('focus')); });
  await tick();
  assert.deepEqual(posts(b).filter(([url]) => url === '/api/found/back'), []);
  b.end();
});

test('another way to fly takes the waiting Dispatch with it, and a look begun elsewhere is asked here too', async () => {
  const b = await openBefore(foundViews.unread());
  await b.take('fly.pick.way', 'My own route');
  assert.deepEqual(posts(b), [LEAVE]);
  b.end();
  const other = await openBefore(foundView([{ case: 'planProven', main: 'flyBooking', links: ['anotherFlight'], from: 'XEXA', to: 'XEXB', plan: { id: 'plan-1', from: 'XEXA', to: 'XEXB', madeAt: '2026-06-09T09:12:00Z' }, readAt: '2026-06-10T10:01:00Z' }], {}, {}, 'simbriefVatsim') as BeforeView);
  assert.equal(words(other), `${HAVE} Its plan is ready, made 9 Jun, 09:12Z.`, 'a plan of another day has its day');
  other.page.click(filled(other)[0]);
  await tick();
  assert.deepEqual(posts(other), [FLY]);
  other.end();
  const plain = await openBefore({ ...before('simbriefVatsim'), snapshot: Object.assign(before('simbriefVatsim').snapshot, { found: { ...foundViews.planUnread().snapshot.found } }) });
  assert.doesNotMatch(plain.page.text(), /You have a booking/, 'without a look a flight of no airline is not asked');
  plain.end();
});
