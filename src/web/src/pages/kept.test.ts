// The rules of the page before that the new pages keep, each under its number (R1 to R21). What the tablet alone has is in keptTablet.test.ts,
// what only a browser can tell in the gallery (scenes/Popover.tsx). R1, R1b, R2, R3, R10, R13 and R16 are the numbered risks: the lock,
// a press by accident, another pilot's aircraft and a report sent twice.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import type { LockState } from '../answer.ts';
import { linesOf } from '../stage/around.ts';
import { stageModel } from '../stage/model.ts';
import { changes, watched } from '../stage/was.ts';
import type { FlightAlert, HistoryState, Snapshot } from '../state.ts';
import { before, flightRow } from '../testing/beforeViews.ts';
import { openMore, pressThere } from '../testing/aroundViews.ts';
import { debriefViews } from '../testing/debriefViews.ts';
import { act, close, document, media, window, type Page } from '../testing/dom.ts';
import { flowsViews } from '../testing/flowsViews.ts';
import { openFlowsPage } from '../testing/flowsLine.ts';
import * as line from '../testing/line.ts';
import * as logbook from '../testing/logbook.ts';
import { historyAt, twenty } from '../testing/logbookViews.ts';
import { lit } from '../testing/look.ts';
import { own, told } from '../testing/lookViews.ts';
import * as form from '../testing/openBefore.ts';
import { load } from '../testing/snapshots.ts';
import { installing, newer, ready, start } from '../testing/standing.ts';
import { entry } from '../testing/start.ts';

after(close);
/** What a failed test leaves open would hold the whole run. */
const ends: (() => void)[] = [];
afterEach(() => { media.phone = false; ends.splice(0).forEach((end) => { try { end(); } catch { /* It has ended. */ } }); window.history.replaceState(null, '', '/'); });

const held = <T extends { end: () => void }>(opened: T): T => { ends.push(opened.end); return opened; };
const openLine: typeof line.openLine = async (...a) => held(await line.openLine(...a)), openLogbook: typeof logbook.openLogbook = async (...a) => held(await logbook.openLogbook(...a)), openBefore: typeof form.openBefore = async (...a) => held(await form.openBefore(...a)), { tick, until } = line, { write } = form;

const open: LockState = { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'pc' }, shut: LockState = { ...open, locked: true };
const place = async (page: Page, name: string) => { page.click(page.all('.wl-nav-rail__place').find((e) => e.textContent === name)!); await tick(); };
const toast = () => document.querySelector('.wl-toast__text')?.textContent ?? null;
const headed = () => document.activeElement?.tagName === 'H1';

// ---- R1: an alert

const alert = (id: string, title: string): FlightAlert => ({ id, kind: 'atcMessage', title, body: 'Not shown here', at: '2026-01-10T10:00:00Z' });
const alerted = (...alerts: FlightAlert[]): Snapshot => { const s = load('climb'); return { ...s, flight: { ...s.flight!, alerts } }; };

test('risk R1: an alert is a message once, on every page, and what was there as the page opened is none', async () => {
  const old = alert('old', 'XEXA_TWR is online'), { page, end } = await openLine(alerted(old));
  assert.equal(toast(), null);
  const all = [old];
  for (const [i, name] of ['Settings', 'Flows', 'Logbook', 'Fly'].entries()) {
    await place(page, name);
    all.unshift(alert(`n${i}`, `XEX${i}_APP is calling you`));
    page.update(alerted(...all));
    assert.equal(toast(), `XEX${i}_APP is calling you`, name);
    act(() => document.querySelector<HTMLElement>('.wl-toast [data-press], .wl-toast button')?.click());
    page.update(alerted(...all));
  }
  // The same one with another reading is not a new one.
  const said = toast();
  page.update({ ...alerted(...all), now: '2026-01-10T10:09:00Z' });
  assert.equal(toast(), said);
  end();
});

test('risk R1: never on the lock, and not again after it', async () => {
  const { page, end } = await openLine(alerted(), { lock: { pinSet: true } }), first = alert('a', 'XEXA_APP is calling you'), second = alert('b', 'XEXB_TWR is calling you');
  page.update(alerted(first));
  assert.equal(toast(), 'XEXA_APP is calling you');
  page.update(null, false, shut);
  assert.equal(toast(), null);
  page.update(alerted(second, first), false, shut);
  assert.equal(toast(), null);
  assert.ok(!document.body.textContent!.includes('calling you'));
  page.update(alerted(second, first), false, open);
  await tick();
  assert.equal(toast(), null, 'Windows told it meanwhile');
  page.update(alerted(alert('c', 'XEXC_CTR is calling you'), second, first), false, open);
  assert.equal(toast(), 'XEXC_CTR is calling you');
  end();
});

test("another pilot's message that came while locked is told after it, and one read before the lock is not", async () => {
  const pilots = (id: string, body: string): FlightAlert => ({ ...alert(id, 'WPT102'), kind: 'pilotMessage', body }), { page, end } = await openLine(alerted(), { lock: { pinSet: true } }), read = pilots('a', 'read'), came = pilots('b', '<b>came</b>'), counted = { ...pilots('c', ''), title: '' };
  page.update(alerted(read));
  assert.equal(toast(), 'WPT102 read');
  for (const [all, says] of [[[read], null], [[came, read], 'WPT102 <b>came</b>']] as const) {
    page.update(null, false, shut);
    page.update(alerted(counted, ...all), false, shut);
    assert.ok(!document.body.textContent!.includes('WPT102'));
    page.update(alerted(counted, ...all), false, open);
    await tick();
    assert.equal(toast(), says);
  }
  end();
});

/** An alert as the core wrote it into a recorded flight. */
const recorded = (name: Parameters<typeof load>[0], kind: FlightAlert['kind']): FlightAlert => { const all = load(name).flight!.alerts!, found = all.find((a) => a.kind === kind); assert.ok(found, `${name}: ${all.map((a) => a.kind).join()}`); return found; };
const KINDS: Record<FlightAlert['kind'], boolean> = {
  atcMessage: false, offVatsim: false, wrongAltimeter: false, away: false, atcAhead: false, atcOnline: false, landing: true, topOfDescent: true, arrivalChanged: true, standReady: false, pilotMessage: true,
};

test('the landing and the top of descent say their own text under the title, word for word and once', async () => {
  const landing = recorded('on-stand', 'landing'), descent = recorded('vatsim-cruise', 'topOfDescent'), { page, end } = await openLine(alerted());
  const missing = { ...landing, id: 'missing', body: "Landing rate 182 ft/min. G: no reading." }, all: FlightAlert[] = [];
  for (const a of [landing, descent, missing]) {
    all.unshift(a);
    page.update(alerted(...all));
    assert.ok(a.body);
    assert.equal(toast(), `${a.title} ${a.body}`);
    assert.equal(document.querySelector('.wl-toast__second')?.textContent, a.body);
    // Read out by one region, as one message, and the sign beside it says nothing.
    const regions = [...document.querySelectorAll('[role="status"], [role="alert"], [aria-live]')].filter((e) => e.textContent!.includes(a.body));
    assert.equal(regions.length, 1);
    assert.equal(regions[0].textContent!.split(a.title).length, 2);
    assert.equal(regions[0].querySelector('.wl-icon')?.getAttribute('aria-hidden'), 'true');
  }
  end();
});

test('the landing stands for eight seconds, an alert with its title alone for four', async (t) => {
  const { page, end } = await openLine(alerted()), landing = { ...alert('l', 'Your landing'), kind: 'landing' as const, body: 'Landing rate 182 ft/min, 1.2 G.' }, call = alert('c', 'XEXA_APP is calling you');
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const stands = (ms: number, says: string) => {
    act(() => t.mock.timers.tick(ms - 1));
    assert.equal(toast(), says);
    act(() => t.mock.timers.tick(1));
    assert.equal(toast(), null, `${says} goes after ${ms} ms`);
  };
  page.update(alerted(landing));
  stands(8000, `${landing.title} ${landing.body}`);
  page.update(alerted(call, landing));
  stands(4000, call.title);
  t.mock.timers.reset();
  end();
});

test('N10 risk 1: the text of an alert of any other kind is never on the page', async () => {
  const { page, end } = await openLine(alerted()), all: FlightAlert[] = [];
  for (const [kind, says] of Object.entries(KINDS) as [FlightAlert['kind'], boolean][]) {
    all.unshift({ ...alert(kind, `Title of ${kind}`), kind, body: `Text of ${kind}` });
    page.update(alerted(...all));
    assert.equal(toast(), says ? `Title of ${kind} Text of ${kind}` : `Title of ${kind}`, kind);
    assert.equal(document.body.textContent!.includes(`Text of ${kind}`), says, kind);
  }
  end();
});

test('N10 risk 2: markup in the title or the text of an alert stands there as letters', async () => {
  const { page, end } = await openLine(alerted()), title = '<b id="n10">Your landing</b>', body = '<img src="x" onerror="window.n10 = 1"><script>window.n10 = 1</script>';
  page.update(alerted({ ...alert('m', title), kind: 'landing', body }));
  assert.equal(toast(), `${title} ${body}`);
  assert.equal(document.querySelectorAll('.wl-toast :is(b, img, script)').length, 0);
  assert.equal((window as unknown as { n10?: number }).n10, undefined);
  end();
});

test('risk R1: locked, neither the title nor the text of a landing is there, and not after the unlock', async () => {
  const { page, end } = await openLine(alerted(), { lock: { pinSet: true } }), landing = { ...alert('l', 'Your landing'), kind: 'landing' as const, body: 'Landing rate 182 ft/min, 1.2 G.' };
  page.update(alerted(landing));
  assert.equal(toast(), `${landing.title} ${landing.body}`);
  page.update(alerted(landing), false, shut);
  assert.equal(toast(), null);
  assert.ok(!document.body.textContent!.includes('182 ft/min'));
  page.update(alerted({ ...landing, id: 'l2' }, landing), false, shut);
  assert.ok(!document.body.textContent!.includes('182 ft/min'));
  page.update(alerted({ ...landing, id: 'l2' }, landing), false, open);
  await tick();
  assert.equal(toast(), null);
  end();
});

// ---- R1b: what keeps the lock away

const fire = (type: string) => act(() => { document.body.dispatchEvent(new window.Event(type, { bubbles: true })); });

test('risk R1b: touch, a key or the wheel is told at most once in 15 s, never the mouse, never while locked', async (t) => {
  let now = 1_000_000, heard = 0;
  t.mock.method(Date, 'now', () => now);
  const { page, end } = await openLine(load('climb'), { lock: { pinSet: true }, input: () => { heard++; } });
  fire('mousemove');
  assert.equal(heard, 0);
  for (const type of ['pointerdown', 'keydown', 'wheel']) fire(type);
  assert.equal(heard, 1);
  now += 14_999;
  fire('pointerdown');
  assert.equal(heard, 1);
  now += 1;
  fire('keydown');
  assert.equal(heard, 2);
  page.update(load('cruise'), false, open);
  assert.equal(heard, 2, 'a new reading is no touch');
  now += 60_000;
  page.update(null, false, shut);
  fire('pointerdown');
  assert.equal(heard, 2);
  end();
});

test('risk R1b: without a PIN nothing is told', async () => {
  let heard = 0;
  const { end } = await openLine(load('climb'), { input: () => { heard++; } });
  fire('keydown');
  assert.equal(heard, 0);
  end();
});

// ---- R3: what was typed on Fly

const boxes = (b: Awaited<ReturnType<typeof openBefore>>) => [...document.querySelectorAll('.wl-select-box__value')].map((e) => e.textContent!.trim());
async function filled() {
  const b = await openBefore(before('simbriefOffline', null, { from: { icao: 'XEXA', source: 'sim' } }));
  await b.take('fly.pick.to', 'XEXC');
  await b.typed('fly.pick.craft', 'XX-ABC');
  await b.take('fly.pick.type', 'XJET');
  await b.typed('fly.pick.time', '1145');
  await b.typed('fly.pick.call', 'XAMPLE9');
  return { ...b, told: before('simbriefOffline', null, { from: { icao: 'XEXA', source: 'sim' } }).snapshot };
}

test('risk R3: what was typed stays over a lock, Flows and Settings, and is nowhere in the document meanwhile', async () => {
  const b = await filled(), { page } = b, was = boxes(b), typed = ['XEXC', 'XX-ABC', 'XJET', '11:45', '1145', 'XAMPLE9'];
  for (const one of ['XEXC', 'XX-ABC', '11:45', 'XAMPLE9']) assert.ok(was.some((v) => v.includes(one)), `${one}: ${was}`);
  const kept = () => [window.localStorage, window.sessionStorage].flatMap((s) => Object.entries(s).map(String)).join() + document.cookie + window.location.href;
  page.update(null, false, shut);
  await tick();
  assert.equal(document.querySelectorAll('.wl-lock-card').length, 1);
  const shown = document.body.innerHTML + [...document.querySelectorAll('input')].map((i) => i.value).join() + kept();
  for (const one of typed) assert.ok(!shown.includes(one), one);
  page.update(null, false, open);
  page.update(b.told, false, open);
  await tick();
  assert.deepEqual(boxes(b), was, 'after the lock');
  assert.ok(headed(), 'the heading has the focus after the unlock');
  for (const name of ['Flows', 'Settings']) {
    await place(page, name);
    await until(() => !page.all('[data-press="fly.dispatch"]').length);
    assert.equal(page.all('[data-press="fly.dispatch"]').length, 0, name);
    await place(page, 'Fly');
    for (let i = 0; i < 6; i++) await tick();
    assert.deepEqual(boxes(b), was, name);
  }
  assert.ok(!typed.some((one) => kept().includes(one)), 'it is in memory alone');
  page.click(b.of('fly.dispatch'));
  await tick();
  const { to, registration, aircraftType, departureTime, callsign } = b.starts()[0];
  assert.deepEqual([to, registration, aircraftType, departureTime, callsign], ['XEXC', 'XX-ABC', 'XJET', '11:45', 'XAMPLE9']);
  b.end();
});

test('risk R3: it is gone after another flight began, also one that began while locked', async () => {
  for (const locked of [false, true]) {
    const b = await filled(), { page } = b;
    if (locked) page.update(null, false, shut);
    page.update(load('climb'), false, open);
    await tick();
    page.update(b.told, false, open);
    for (let i = 0; i < 6; i++) await tick();
    for (const one of ['XEXC', 'XX-ABC', '11:45', 'XAMPLE9']) assert.ok(!boxes(b).some((v) => v.includes(one)), `${locked}: ${one}`);
    b.end();
  }
});

test('risk R3: Enter in a field never presses Dispatch', async () => {
  const b = await openBefore(before('simbriefOffline')), field = b.of('fly.pick.where') as HTMLInputElement;
  write(field, 'XEXB');
  for (let i = 0; i < 3; i++) await tick();
  for (let i = 0; i < 3; i++) {
    act(() => { (document.activeElement === document.body ? field : document.activeElement!).dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true })); });
    await tick();
  }
  assert.deepEqual(b.starts(), []);
  assert.equal(document.querySelectorAll('form').length, 0, 'there is no form that Enter could send');
  b.end();
});

// ---- R4: a read of the history

const flights = () => ({ told: load('start-recent'), insights: twenty({ imported: null }), history: historyAt() });

test('R4: a read is asked about each second while it runs, a failed look is told, and it ends with the read and with the page', async () => {
  const answers: (() => HistoryState)[] = [() => historyAt({ state: 'reading', read: 100, total: null }), () => { throw new Error("wayPoint isn't answering."); }, () => historyAt({ state: 'reading', read: 200, total: 900 })];
  let looks = 0;
  const { page, end } = await openLogbook(flights(), null, { history: async () => (answers[looks++] ?? answers[2])() });
  await until(() => page.all('[data-act="act.history"]').length);
  assert.match(page.text('[data-act="act.history"]'), /100 sessions/);
  await until(() => looks >= 2);
  await tick();
  assert.match(page.text('.wl-app-shell__page'), /wayPoint isn't answering/);
  const from = looks, began = Date.now();
  await until(() => looks >= from + 2);
  assert.ok(Date.now() - began > 900, 'not more often than once a second');
  assert.match(page.text('[data-act="act.history"]'), /200 of 900 sessions/);
  await place(page, 'Settings');
  const left = looks;
  await new Promise((ok) => setTimeout(ok, 1300));
  assert.equal(looks, left, 'the page was left');
  end();
});

test('R4: an older look does not bring a stopped read back', async () => {
  let late: ((s: HistoryState) => void) | null = null, looks = 0;
  const { page, sent, end } = await openLogbook(flights(), null, { history: () => (looks++ ? new Promise<HistoryState>((done) => { late = done; }) : Promise.resolve(historyAt({ state: 'reading', read: 1 }))) });
  await until(() => late);
  assert.ok(late);
  page.click(page.button('Stop'));
  await tick();
  assert.equal(sent.at(-1)!.url, '/api/history/drop');
  await sent.at(-1)!.answer(historyAt());
  await tick();
  await act(async () => (late as unknown as (s: HistoryState) => void)(historyAt({ state: 'reading', read: 2 })));
  await tick();
  page.button('See what VATSIM has');
  assert.equal(page.all('[data-act="act.history"]').length, 0);
  end();
});

// ---- R8: back in the window

test('R8: coming back to the window sends nothing and reads no plan, in any kind of flight', async () => {
  const reads: string[] = [];
  for (const name of ['plan-make', 'vatsim-make-plan', 'vamsys-book', 'vamsys-book-offline', 'plan-status-current', 'start-empty'] as const) {
    const { page, sent, end } = await openLine(load(name)), was = globalThis.fetch;
    globalThis.fetch = ((url: string, init?: RequestInit) => { reads.push(url); return was(url, init); }) as typeof fetch;
    for (const type of ['blur', 'focus', 'blur', 'focus']) act(() => { window.dispatchEvent(new window.Event(type)); });
    act(() => { document.dispatchEvent(new window.Event('visibilitychange')); });
    await tick();
    assert.deepEqual([sent.map((s) => s.url), reads], [[], []], name);
    end();
  }
});

// ---- R9: the profiles of the planner

test("R9: a list of profiles that can't be read: Default is sent, it is said, and nothing is remembered; what was sent last is chosen again", async () => {
  const flown = { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' }, listed = [{ id: 'l1', name: 'Example Twinjet, long range' }];
  const sentWith = async (profiles: object | null) => {
    const b = await openBefore(before('simbriefOffline', flown), { profiles });
    const shown = document.querySelector('.wl-app-shell__stage')!.textContent!;
    b.page.click(b.of('fly.dispatch'));
    await tick();
    const [{ airframe, keepProfile }] = b.starts();
    b.end();
    return { shown, airframe, keepProfile };
  };
  const cant = await sentWith({ state: 'cantRead', listed: [], saved: [], remembered: null, readAt: null });
  assert.match(cant.shown, /Default/);
  assert.match(cant.shown, /profiles were not read\./);
  assert.deepEqual([cant.airframe, cant.keepProfile], [undefined, undefined]);
  const none = await sentWith(null);
  assert.match(none.shown, /Default/);
  assert.deepEqual([none.airframe, none.keepProfile], [undefined, undefined]);
  const again = await sentWith({ state: 'ready', listed, saved: [], remembered: 'l1', readAt: null });
  assert.match(again.shown, /Example Twinjet, long range/);
  assert.equal(again.airframe, 'l1');
});

// ---- R10: the report

const crashed = () => ({ ...load('start-empty'), crashedLastTime: true }) as Snapshot;
const field = <E extends HTMLElement>(of: string) => document.querySelector<E>(`.wl-dialog ${of}`)!;
const typeIn = (e: HTMLElement, value: string) => act(() => {
  Object.getOwnPropertyDescriptor((e.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement : window.HTMLInputElement).prototype, 'value')!.set!.call(e, value);
  e.dispatchEvent(new window.Event('input', { bubbles: true }));
});

test('risk R10: the lock takes the report away with its words, and they are there when it is opened again', async () => {
  const { page, end } = await openLine(crashed(), { lock: { pinSet: true } });
  page.click(page.find('[data-press="report.crash"]'));
  await tick();
  typeIn(field('input'), 'The example stops');
  typeIn(field('textarea'), 'It stops at the second step.');
  page.update(crashed(), false, shut);
  await tick();
  assert.equal(document.querySelectorAll('.wl-dialog').length, 0);
  assert.ok(!document.body.innerHTML.includes('The example stops'));
  assert.ok(![...document.querySelectorAll('input')].some((i) => i.value.includes('example')));
  page.update(crashed(), false, open);
  await tick();
  assert.deepEqual([field<HTMLInputElement>('input').value, field<HTMLTextAreaElement>('textarea').value], ['The example stops', 'It stops at the second step.']);
  end();
});

test('risk R10: a page left open says the next crash too', async () => {
  const { page, end } = await openLine(crashed()), asks = () => page.all('[data-press="report.crash"]').length;
  assert.equal(asks(), 1);
  page.click(page.find('[data-press="report.crashSeen"]'));
  await tick();
  page.update(crashed());
  assert.equal(asks(), 0);
  page.update(load('start-empty'));
  page.update(crashed());
  assert.equal(asks(), 1);
  end();
});

// ---- R12: the pictures

test('R12: the shipped pictures hold no script and no outside address, and are only shown as pictures', () => {
  const folder = new URL('../../../../design-system/wallpapers/', import.meta.url), all = readdirSync(folder, { recursive: true }).map(String).filter((f) => f.endsWith('.svg'));
  assert.ok(all.length > 30, `${all.length} pictures`);
  for (const one of all) assert.doesNotMatch(readFileSync(new URL(one.replaceAll('\\', '/'), folder), 'utf8'), /<script|<foreignObject|\son\w+\s*=|href\s*=\s*["'](?!#)|url\(\s*["']?(?!#)/i, one);
  for (const file of ['Behind.tsx', '../ui/shell/SkyGround.tsx']) assert.doesNotMatch(readFileSync(new URL(file, import.meta.url), 'utf8'), /<object|<iframe|<embed|dangerouslySetInnerHTML/, file);
});

test("risk R12: locking lets go of the address of the pilot's own picture", async (t) => {
  const gone: string[] = [], held = 'blob:http://127.0.0.1/3f2504e0-4f89-41d3-9a0c-0305e82c3301';
  t.mock.method(URL, 'createObjectURL', () => held);
  t.mock.method(URL, 'revokeObjectURL', (url: string) => { gone.push(url); });
  lit({});
  const s = told(load('vatsim-cruise'), { picture: own(1), own: [own(1)] });
  const { page, end } = await openLine(s, { lock: { pinSet: true }, wallpaper: async () => new Blob(['x'], { type: 'image/jpeg' }) });
  for (let i = 0; i < 20; i++) await tick();
  assert.equal(document.querySelector('.wl-sky-ground__picture')?.getAttribute('src'), held, 'the picture is drawn');
  page.update(null, false, shut);
  await tick();
  assert.ok(!document.body.innerHTML.includes('blob:'));
  assert.deepEqual(gone, [held]);
  end();
});

// ---- R2 and R7: the question of a flight, a press by accident and the keyboard

const press = async (b: Element, detail: number) => { act(() => { b.dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true, detail })); }); await tick(); };
const f6 = () => act(() => { document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'F6', bubbles: true, cancelable: true })); });
const passed = (ms = 420) => act(() => new Promise<void>((ok) => setTimeout(ok, ms)));
/** The buttons that answer what is asked, the main one of the first question before the links. */
const answers = (page: Page) => {
  const all = page.all<HTMLButtonElement>('.wl-app-shell__stage :is(.wl-app-shell__side, .wl-app-shell__ask, .wl-step-note__outs) button').filter((b) => !/^(more|atc)\./.test(b.dataset.press!)), its = all[0]?.closest('.wl-app-shell__ask'), button = (b: Element) => !b.matches('.wl-button--link'), main = all.find((b) => (!its || its.contains(b)) && button(b)) ?? all.find(button);
  return main ? [main, ...all.filter((b) => b !== main)] : all;
};
const asking = () => load('vatsim-differs'), calm = (): Snapshot => load('vatsim-cruise');

test('risk R2: a question that has just come takes no press from a pointer, on the PC and on a phone, and one from the keyboard at once', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { page, sent, end } = await openLine(calm());
    await passed();
    page.update(asking());
    const [first] = answers(page);
    assert.ok(first, page.text('.wl-app-shell__stage'));
    const opens = () => sent.length + page.all('.wl-popover, .wl-bottom-sheet').length;
    for (const b of answers(page)) await press(b, 1);
    assert.equal(opens(), 0, 'on its way to something else');
    await press(first, 0);
    assert.equal(opens(), 1, 'the keyboard is meant');
    end();
    const again = await openLine(calm());
    again.page.update(asking());
    await passed();
    await press(answers(again.page)[0], 1);
    assert.equal(again.sent.length + again.page.all('.wl-popover, .wl-bottom-sheet').length, 1);
    again.end();
  }
});

test('risk R2: a question that takes the place of another one is new too, a new reading of the same one is not, and other presses are never held', async () => {
  const { page, sent, end } = await openLine(asking());
  await passed();
  const next = load('vatsim-connect');
  page.update(next);
  const was = sent.length;
  for (const b of answers(page)) await press(b, 1);
  assert.equal(sent.length, was);
  await press(page.all('.wl-nav-rail__place').find((e) => e.textContent === 'Settings')!, 1);
  assert.ok(page.all('[aria-current="page"]').some((e) => e.textContent === 'Settings'), 'the places are no answer');
  await place(page, 'Fly');
  await passed();
  page.update({ ...next, now: new Date(Date.parse(next.now) + 1000).toISOString() });
  await press(page.find('[data-press="dis.skip"]'), 1);
  assert.equal(sent.length, was + 1);
  end();
});

test('R7: F6 goes to the question and back, and it never takes the focus by itself', async () => {
  const { page, end } = await openLine(calm()), rail = page.all<HTMLElement>('.wl-nav-rail__place')[1];
  rail.focus();
  f6();
  assert.ok(document.activeElement === rail, 'nothing is asked');
  page.update(asking());
  assert.ok(document.activeElement === rail, 'it does not take the focus as it comes');
  f6();
  assert.ok(document.activeElement === answers(page).find((b) => !b.disabled), document.activeElement?.outerHTML.slice(0, 160));
  f6();
  assert.ok(document.activeElement === rail, document.activeElement?.outerHTML.slice(0, 160));
  end();
});

test('R7: a question with links alone is reached by F6 too', async () => {
  const { page, end } = await openLine(load('vatsim-connect')), rail = page.all<HTMLElement>('.wl-nav-rail__place')[1];
  assert.equal(page.all('.wl-app-shell__stage .wl-button--filled').length, 0);
  rail.focus();
  f6();
  assert.equal((document.activeElement as HTMLElement).dataset.press, 'dis.values', 'the first of them');
  f6();
  assert.ok(document.activeElement === rail);
  end();
});

test('R7: of two questions F6 goes to the first, and from either of them back', async () => {
  const s = asking(), flight = s.flight!, model = flight.asks!.find((a) => a.state === 'current')!;
  flight.asks = [{ ...model, id: 'connect', state: 'current', title: 'Connect', line: 'Connect.', said: true, countdown: { round: 4, secondsLeft: 6 } }];
  s.pegasus = { flightId: flight.id, step: 'refresh', round: 3, secondsLeft: 8 } as Snapshot['pegasus'];
  const { page, end } = await openLine(s), rail = page.all<HTMLElement>('.wl-nav-rail__place')[1];
  const all = answers(page).filter((b) => !b.disabled);
  assert.ok(all.length > 1, page.text('.wl-app-shell__stage'));
  for (const from of [all[0], all.at(-1)!]) {
    rail.focus();
    f6();
    assert.ok(document.activeElement === all[0], document.activeElement?.outerHTML.slice(0, 160));
    act(() => from.focus());
    f6();
    assert.ok(document.activeElement === rail, document.activeElement?.outerHTML.slice(0, 160));
  }
  end();
});

test('R7: under an open dialog F6 leaves the focus where it is', async () => {
  const { page, end } = await openLine(asking());
  openMore(page);
  pressThere('more.cancel');
  const dialog = document.querySelector('.wl-dialog')!, inside = document.activeElement;
  assert.ok(dialog.contains(inside), inside?.outerHTML.slice(0, 160));
  assert.ok(answers(page).length > 0, 'the question is still behind it');
  f6();
  assert.ok(document.activeElement === inside, document.activeElement?.outerHTML.slice(0, 160));
  end();
});

test('R7: a question that goes with the focus in it gives it back to where it came from, else to the title; one that goes without it moves nothing', async () => {
  const { page, end } = await openLine(asking()), rail = () => page.all<HTMLElement>('.wl-nav-rail__place')[1];
  rail().focus();
  f6();
  page.update(calm());
  assert.ok(document.activeElement === rail(), document.activeElement?.outerHTML.slice(0, 160));
  act(() => (document.activeElement as HTMLElement).blur());
  page.update(asking());
  f6();
  page.update(calm());
  assert.ok(headed(), document.activeElement!.outerHTML.slice(0, 200));
  page.update(asking());
  rail().focus();
  page.update(calm());
  assert.ok(document.activeElement === rail(), document.activeElement?.outerHTML.slice(0, 160));
  act(() => rail().blur());
  page.update(asking());
  page.update(calm());
  assert.ok(document.activeElement === document.body, document.activeElement?.outerHTML.slice(0, 160));
  end();
});

// ---- Q3: what a value was

const taxi = (runway = '27', squawk = '4321', qnh = 1013): Snapshot => {
  const s = structuredClone(load('vatsim-taxi-out')), net = s.flight!.network!;
  Object.assign(net.departure!.atis!, { landing: [runway], departure: [runway] });
  Object.assign(net, { squawk: { assigned: squawk, sent: squawk } });
  Object.assign(s.flight!.weather?.departure?.report ?? {}, { qnhHpa: qnh });
  return s;
};
const was = () => [...document.querySelectorAll('.wl-value__was, .wl-lead-value__was, .wl-weather-block__was, .wl-more-list__was')].map((e) => [e.closest<HTMLElement>('[data-v]')!.dataset.v, e.textContent]);

test('Q3: a runway, a code and a pressure that change say for 2.6 s what they were, beside the new value and read with it', async (t) => {
  const { page, end } = await openLine(taxi());
  assert.deepEqual(was(), [], 'the first reading is no change');
  t.mock.timers.enable({ apis: ['setTimeout'] });
  page.update(taxi('09', '1200', 1009));
  assert.deepEqual(was().sort(), [['foot.qnh', 'was 1013'], ['std.rwy', 'was 27'], ['txo.squawk', 'was 4321']]);
  const runway = document.querySelector('[data-v="std.rwy"]')!;
  assert.match(runway.textContent!, /Runway .*09.* was 27/);
  assert.equal(runway.closest('[aria-live], [role="status"], [role="alert"]'), null, 'it is not called out');
  act(() => t.mock.timers.tick(2599));
  assert.equal(was().length, 3);
  act(() => t.mock.timers.tick(1));
  assert.deepEqual(was(), []);
  // A reading that says the same, one that is gone and one that comes back are no change.
  page.update(taxi('09', '1200', 1009));
  const gone = taxi('09', '1200', 1009);
  Object.assign(gone.flight!.network!, { squawk: null });
  page.update(gone);
  page.update(taxi('09', '7000', 1009));
  assert.deepEqual(was(), []);
  t.mock.timers.reset();
  end();
});

test('Q3: what changed while the sim was away is no news on its return', async () => {
  const flies = (state: 'ok' | 'stale', on: boolean, fpm: number): Snapshot => {
    const s = structuredClone(load('climb')), v = s.values as unknown as Record<string, { value: unknown; state: string }>;
    Object.assign(v.autopilot, { value: on, state });
    Object.assign(v.verticalSpeed, { value: fpm, state });
    return s;
  };
  const news = (...all: Snapshot[]) => all.slice(1).map((s, i) => [...changes(watched(all[i]), watched(s)).values()]);
  assert.deepEqual(news(flies('ok', false, 1800), flies('ok', true, 0)).flat().length, 2, 'without a gap they are told');
  assert.deepEqual(news(flies('ok', false, 1800), flies('stale', false, 1800), flies('ok', true, 0)), [[], []]);
  const { page, end } = await openLine(flies('ok', false, 1800));
  page.update(flies('stale', false, 1800));
  page.update(flies('ok', true, 0));
  assert.deepEqual(was(), []);
  end();
});

test('Q3: another flight, and the end of a lock, change nothing', async () => {
  const { page, end } = await openLine(taxi(), { lock: { pinSet: true } }), other = taxi('09');
  other.flight!.id = 'another-flight';
  page.update(other, false, open);
  assert.deepEqual(was(), []);
  page.update(null, false, shut);
  const later = taxi('18');
  later.flight!.id = 'another-flight';
  page.update(later, false, open);
  await tick();
  assert.deepEqual(was(), []);
  end();
});

// ---- R13 to R21: what the code keeps, each with the file of the page before that held it.

const value = (b: Awaited<ReturnType<typeof openBefore>>, press: string) => b.boxOf(press).textContent!;
/** The planner's flight with nothing chosen yet, for a callsign of XMP; the livery of an aircraft is that of an airline, or nobody's. */
const liveries = (...all: [string, string?][]) => before('simbriefVatsim', null, { aircraft: all.map(([registration, airlineCode]) => ({ ...entry(registration, 'XTWN'), ...(airlineCode && { airlineCode }) })), lastFlown: 'YY-LST', callsign: 'XMP12' });

test('risk R13 (fly.test): the aircraft flown last is not taken for a flight of the airline once another pilot has booked it', async () => {
  for (const [lastFlown, taken] of [['XX-AAA', true], ['XX-AAB', false]] as const) {
    const b = await openBefore(before('vamsysVatsim', { to: 'XEXB', row: flightRow }, { lastFlown }));
    assert.match(value(b, 'fly.lists.aircraft'), /XAMPLE1/);
    assert.equal(value(b, 'fly.pick.craft').includes(lastFlown), taken, lastFlown);
    assert.equal(b.page.all('[data-press="fly.dispatch"]').length > 0 && b.said().startsWith('Ready.'), taken, b.said());
    b.end();
  }
});

test('R14 (fly.test): the aircraft flown last is not chosen where its livery is another airline\'s, also as the only one', async () => {
  for (const [view, chosen] of [[liveries(['YY-LST', 'XMP'], ['XX-AAA', 'XMP']), true], [liveries(['YY-LST', 'YMP'], ['XX-AAA', 'XMP']), false], [liveries(['YY-LST', 'YMP']), false], [liveries(['YY-LST']), true]] as const) {
    const b = await openBefore(view);
    assert.equal(value(b, 'fly.pick.craft').includes('YY-LST'), chosen, JSON.stringify(view.snapshot.offer!.aircraft));
    b.end();
  }
});

test('R15 (fly.test): an aircraft in the livery of another airline can be picked, and it is said', async () => {
  const b = await openBefore(liveries(['YY-LST', 'YMP'], ['XX-AAA', 'XMP'])), says = "This livery is YMP's. Your callsign is XMP's.";
  await b.take('fly.pick.craft', 'XX-AAA');
  assert.ok(!b.page.text().includes('This livery is'));
  await b.take('fly.pick.craft', 'YY-LST');
  assert.match(value(b, 'fly.pick.craft'), /YY-LST/);
  assert.ok(b.page.text().includes(says), b.page.text());
  b.end();
});

test('risk R16 (debrief.test): after a restart, a report that may be sent already is not to be sent twice: the tracker is looked at first', async () => {
  for (const canSend of [true, false]) {
    const view = debriefViews['your turn']();
    view.told.flight!.report = { canSend, mayBeSent: true, afterRestart: true };
    const { page, sent, end } = await openLine(view.told, { debrief: async () => structuredClone(view.debrief) });
    await until(() => page.all('[data-v="deb.say"]').length);
    assert.match(page.text('[data-v="deb.say"]'), /Your report may already be sent\. Look in Pegasus before you press anything\./);
    assert.equal(sent.filter((x) => x.url.includes('report')).length, 0);
    if (!canSend) assert.equal(page.all('[data-press="deb.reportSend"]').length, 0);
    end();
  }
});

test('R17 (filing.test): Flows says that the network\'s client still runs an older plugin of wayPoint, while it is used', async () => {
  for (const [on, older, said] of [[true, true, true], [true, false, false], [false, true, false]] as const) {
    const view = flowsViews.line();
    Object.assign(view.view.vPilot, { on, older });
    const { page, press, end } = held(await openFlowsPage(view));
    if (page.all('[data-step="connect"] [data-press="flows.step.open"][aria-expanded="false"]').length) await press('[data-step="connect"] [data-press="flows.step.open"]');
    assert.equal(/still runs wayPoint's older plugin\. ATC messages start after its next start\./.test(page.text('.wl-page-flows')), said, `${on} ${older}`);
    end();
  }
});

test('R18 (pegasus.test): that the tracker has not started tracking is said: in the list of Dispatch, and as the pilot\'s turn where nothing else is asked', async () => {
  const words = 'Pegasus has not started tracking.';
  for (const idle of [true, false]) {
    const [asked, quiet] = (['vamsys-refresh', 'plan-ready'] as const).map((name) => { const s = load(name); if (idle) s.flight!.pegasusNotStarted = words; return s; });
    const drawn = stageModel(asked, { lost: false });
    assert.ok(drawn.built);
    assert.deepEqual(drawn.list.rows.filter((r) => r.wire === 'dis.trackerIdle').map((r) => [r.label, r.text]), idle ? [['Not tracked yet', words]] : []);
    const { page, end } = await openLine(quiet);
    assert.equal(page.all('.wl-sentence[data-tone="turn"]').some((e) => e.textContent!.includes(words)), idle);
    end();
  }
});

test('R19 (updates.test): while a flight is open nothing asks for an update, on no page', () => {
  const flying = load('vatsim-cruise'), pc = { lost: false, place: 'pc' } as const;
  for (const update of [newer, ready, installing]) for (const page of ['start', 'flows', 'logbook', 'settings', 'flight'] as const)
    assert.deepEqual(linesOf({ ...flying, ...update } as Snapshot, { ...pc, page }).filter((l) => l.id === 'update'), [], page);
  assert.equal(linesOf(start(newer), { ...pc, page: 'start' }).filter((l) => l.id === 'update').length, 1);
});

test('R20 (fromTo.test): "Swap From and To" swaps them, and once more brings them back', async () => {
  const b = await openBefore(before('simbriefVatsim', { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' }));
  const post = async () => { b.page.click(b.of('fly.dispatch')); await tick(); const { from, to } = b.starts().at(-1)!; await b.sent.at(-1)!.answer({ error: { code: 'refused', message: 'Not now.' } }, 409); return [from, to]; };
  assert.deepEqual(await post(), ['XEXA', 'XEXB']);
  b.page.click(b.of('fly.swap'));
  await tick();
  assert.deepEqual(await post(), ['XEXB', 'XEXA']);
  b.page.click(b.of('fly.swap'));
  await tick();
  assert.deepEqual(await post(), ['XEXA', 'XEXB']);
  b.end();
});

test('R21 (plugins.test): Alt and Left go back from the row a step led to; Left alone and Alt with another key do not', async () => {
  const { page, press, end } = held(await openFlowsPage(flowsViews.off()));
  const at = () => page.find('.wl-nav-rail__place[aria-current="page"]').textContent;
  await press('[data-step="file"] > [data-press="plg.toPlugins"]');
  await until(() => document.activeElement?.id === 'plugin-live');
  assert.equal(at(), 'Settings');
  let left = 0;
  const count = () => { left++; };
  window.addEventListener('popstate', count);
  for (const [key, altKey] of [['ArrowLeft', false], ['ArrowRight', true]] as const) { page.key(key, { altKey }); await logbook.settle(); }
  assert.deepEqual([at(), left], ['Settings', 0]);
  page.key('ArrowLeft', { altKey: true });
  await until(() => at() === 'Flows');
  window.removeEventListener('popstate', count);
  assert.equal(at(), 'Flows');
  // A step of the other keys would have come before this one.
  assert.equal(left, 1);
  end();
});
