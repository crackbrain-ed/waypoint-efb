// The reading sign: its sentences in one file, the ring with them, and that it goes when the read ends.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { ListCalls } from './answer.ts';
import type { EventsView } from './events.ts';
import { readingWords } from './reading.ts';
import type { AirlineLists, HistoryState, ProfilesView, Snapshot } from './state.ts';
import { airport } from './testing/airports.ts';
import { act, close, createElement, createRoot, document, render, source, window, type Page } from './testing/dom.ts';
import { load, loadSetup, type Name } from './testing/snapshots.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const { Reading } = await source('/src/components/Reading.tsx');
const tick = () => act(async () => {});
const ready: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

/** What each ring on the page stands beside. Every ring is hidden, and no status stands inside another live region. */
const signs = (page: Pick<Page, 'all'>) => {
  assert.equal(page.all(':is([role="status"], [role="alert"], [aria-live]) [role="status"]').length, 0, 'a status inside a live region');
  return page.all('.wp-reading__ring').map((ring) => {
    assert.equal(ring.getAttribute('aria-hidden'), 'true');
    const button = ring.closest('button');
    // The network mark is pressed for its menu, whatever wayPoint does there.
    if (button?.classList.contains('ol-net')) assert.ok(ring.closest('.wp-anchor')!.querySelector('[role="status"]'));
    else if (button) assert.deepEqual([button.disabled, button.getAttribute('aria-busy')], [true, 'true']);
    else assert.ok(ring.closest('[role="status"]'), ring.parentElement!.textContent!);
    return ring.parentElement!.textContent;
  });
};

/** The first sentence of a read in code; not a component, a call or a property by that name. */
const sentence = (code: string) => code.match(/(?<![<.\w])(Reading|Checking|Looking)\b(?!\()[^\n]{0,40}/)?.[0];

test('every sentence of a read stands in reading.ts', () => {
  for (const words of ["'Reading your flights'", '<p>wayPoint pressed Submit. Reading where you are</p>', '<p>Now Reading your flights</p>', "'Still Checking'"]) assert.ok(sentence(words), words);
  for (const code of ['<Reading id="plan" />', 'const x = Reading(props)', 'words.Reading']) assert.equal(sentence(code), undefined, code);
  // The programs on this PC, not a read: the row of Dispatch's start order (dispatchRun.test.ts).
  const others = ["'Checking what runs'"];
  const files = ['', 'components/'].flatMap((folder) => readdirSync(new URL(`./${folder}`, import.meta.url))
    .filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts') && f !== 'reading.ts').map((f) => folder + f));
  assert.ok(files.length > 100);
  for (const file of files) {
    let code = readFileSync(new URL(`./${file}`, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\/|(^|\s)\/\/.*$/gm, '').replace(/^import .*$/gm, '');
    for (const words of others) code = code.replaceAll(words, '');
    assert.equal(sentence(code), undefined, file);
  }
  for (const id of ['flights', 'events', 'history', 'plan'] as const) assert.match(readingWords(id), /^[^.]*…$/);
});

test('the sign is a polite status with a hidden ring and real words; inside a button it is the ring and the words alone', () => {
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(Reading, { id: 'airlineEvents', of: 'Example Air' })));
  assert.equal(host.innerHTML, '<p class="wp-reading" role="status"><span class="wp-reading__ring" aria-hidden="true"></span><span>Reading Example Air\'s events in vAMSYS…</span></p>');
  act(() => root.render(createElement(Reading, { id: 'plan', inside: true })));
  assert.equal(host.innerHTML, '<span class="wp-reading__ring" aria-hidden="true"></span>Reading your plan from SimBrief…');
  act(() => root.unmount());
  host.remove();
});

/** Fly for the airline, with its lists as this says them. */
async function fly(calls: Partial<ListCalls>, change: (s: Snapshot) => void = () => {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  change(snapshot);
  const answered = async () => ready;
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered, ...calls } });
  await tick();
  return { page, snapshot };
}

test("the airline's flights: the sign while they are read, once for all snapshots, and gone whatever came of it", async () => {
  let view: AirlineLists = { ...ready, at: 'reading', flights: [] };
  const { page, snapshot } = await fly({ view: async () => view, read: async () => view });
  assert.deepEqual(signs(page), ['Reading your flights in vAMSYS…']);
  assert.match(page.text('.fx-here'), /Show the window$/);
  let told = 0;
  const watch = new (window as unknown as { MutationObserver: typeof MutationObserver }).MutationObserver((m) => { told += m.length; });
  watch.observe(page.find('.fx-here .wp-read-line'), { subtree: true, childList: true, characterData: true, attributes: true });
  page.update({ ...structuredClone(snapshot), now: '2026-01-10T10:00:05Z' });
  await tick();
  assert.equal(told, 0);
  watch.disconnect();
  for (const at of ['noAnswer', 'unreadable', 'signedOut', 'ready'] as const) {
    view = { ...ready, at, version: at };
    page.update({ ...structuredClone(snapshot), lists: { version: at, at: null } });
    await tick();
    assert.deepEqual(signs(page), [], at);
  }
  page.unmount();
  // wayPoint gave no answer at all: nothing is being read.
  const refused = async () => { throw new Error('wayPoint is busy'); };
  const { page: none } = await fly({ view: refused, read: refused });
  assert.deepEqual(signs(none), []);
  assert.match(none.text('.fx-here'), /Read now/);
  none.unmount();
});

test("a flight's aircraft: the sign until they are there, and what was said when they are not", async () => {
  const bare = async () => ({ ...ready, fleet: null });
  let held!: Snapshot;
  const open = async (calls: Partial<ListCalls>) => {
    const { page, snapshot } = await fly({ view: bare, read: bare, ...calls });
    held = snapshot;
    page.click(page.find('.fx-list [role="radio"]'));
    await tick();
    if (page.all('#fly-aircraft-list').length === 0) page.click(page.find('[aria-controls="fly-aircraft-list"]'));
    await tick();
    return page;
  };
  const waits = await open({ aircraft: () => new Promise(() => {}) });
  assert.deepEqual(signs(waits), ['Reading the aircraft vAMSYS allows on this flight…']);
  waits.unmount();
  // The core took the press and reads: the sign stays until it tells more, or tells nothing at all.
  const reads = await open({ aircraft: async (to, callsign, departs) => ({ ...ready, fleet: { ...ready.fleet!, flight: { ...ready.fleet!.flight, to, callsign, departs }, at: 'reading', aircraft: [] } }) });
  assert.deepEqual(signs(reads), ['Reading the aircraft vAMSYS allows on this flight…']);
  reads.update(structuredClone(held), true);
  assert.deepEqual(signs(reads), []);
  assert.match(reads.text('#fly-aircraft-list'), /wayPoint isn't answering/);
  assert.doesNotMatch(reads.text('#fly-aircraft-list'), /No aircraft matches/);
  reads.unmount();
  const refused = await open({ aircraft: async () => { throw new Error('vAMSYS has changed.'); } });
  assert.deepEqual(signs(refused), []);
  assert.equal(refused.text('#fly-aircraft-list [role="status"]'), 'vAMSYS has changed.');
  refused.unmount();
});

test("a refused aircraft read stays refused when the list is read again by itself, and has a press that asks once more", async () => {
  let held: AirlineLists = { ...ready, fleet: null, version: 'one' };
  let answer: () => Promise<AirlineLists> = async () => { throw new Error('The list was read again. Pick the flight once more.'); };
  const { page, snapshot } = await fly({ view: async () => held, read: async () => held, aircraft: () => answer() });
  page.click(page.find('.fx-list [role="radio"]'));
  await tick();
  if (page.all('#fly-aircraft-list').length === 0) page.click(page.find('[aria-controls="fly-aircraft-list"]'));
  await tick();
  held = { ...held, version: 'two' };
  page.update({ ...structuredClone(snapshot), lists: { version: 'two', at: null } });
  await tick();
  assert.deepEqual(signs(page), []);
  assert.equal(page.text('#fly-aircraft-list [role="status"]'), 'The list was read again. Pick the flight once more.');
  const asked = () => page.listed.filter(([name]) => name === 'aircraft').length;
  const before = asked();
  answer = () => new Promise(() => {});
  page.click(page.all('#fly-aircraft-list button').find((b) => b.textContent === 'Read again')!);
  await tick();
  assert.equal(asked(), before + 1);
  assert.deepEqual(page.listed.at(-1)!.at(-1), 'two');
  assert.deepEqual(signs(page), ['Reading the aircraft vAMSYS allows on this flight…']);
  page.unmount();
});

test("a refusal of the aircraft goes when a later look brings them after all", async () => {
  let held: AirlineLists = { ...ready, fleet: null, version: 'one' };
  const { page, snapshot } = await fly({ view: async () => held, read: async () => held, aircraft: async () => { throw new Error("wayPoint isn't answering."); } });
  page.click(page.find('.fx-list [role="radio"]'));
  await tick();
  if (page.all('#fly-aircraft-list').length === 0) page.click(page.find('[aria-controls="fly-aircraft-list"]'));
  await tick();
  assert.match(page.text('#fly-aircraft-list'), /wayPoint isn't answering/);
  const [to, callsign, departs] = page.listed.filter(([name]) => name === 'aircraft').at(-1)!.slice(1) as [string, string | null, string | null];
  held = { ...ready, version: 'two', fleet: { ...ready.fleet!, flight: { ...ready.fleet!.flight, to, callsign, departs }, at: 'ready' } };
  page.update({ ...structuredClone(snapshot), lists: { version: 'two', at: null } });
  await tick();
  assert.doesNotMatch(page.text('main'), /wayPoint isn't answering/);
  page.unmount();
});

test('the events panel: one sign for the panel, the airline and VATSIM, each gone when its read ends', async () => {
  const view: EventsView = {
    now: '2026-01-10T10:05:00Z', airline: { at: 'reading', readAt: null, events: [] }, networkAt: 'none', networkReadAt: null, network: [], atc: {}, places: {},
  };
  let answer!: (v: EventsView) => void, refuse!: (e: Error) => void;
  const { page } = await fly({
    events: () => new Promise((done) => { answer = done; }), readEvents: async () => {}, readNetworkEvents: () => new Promise((_, no) => { refuse = no; }),
  });
  page.click('.fx-events');
  await tick();
  assert.deepEqual(signs(page), ['Reading events…']);
  await act(async () => answer(view));
  assert.deepEqual(signs(page), ["Reading Example Air's events in vAMSYS…"]);
  page.click(page.all('.wp-events__acts button').find((b) => b.textContent === 'Read now')!);
  await tick();
  assert.deepEqual(signs(page), ["Reading Example Air's events in vAMSYS…", "Reading VATSIM's events…"]);
  await act(async () => refuse(new Error("VATSIM's events could not be read.")));
  await act(async () => answer({ ...view, airline: { ...view.airline, at: 'noAnswer' } }));
  assert.deepEqual(signs(page), []);
  page.unmount();
});

test('the jumpseat: the sign while wayPoint is at it or reads where the pilot is, and in no other state', async () => {
  for (const [at, words] of [['working', 'Jumpseating to XEXB in vAMSYS…'], ['reading', 'Reading where vAMSYS has you…'],
    ['noAnswer', 'wayPoint pressed Submit and vAMSYS has not answered. Reading where vAMSYS has you…'],
    ['signedOut', null], ['robotCheck', null], ['done', null], ['notDone', null], ['unknown', null], ['notLoaded', null]] as const) {
    const { page } = await fly({}, (s) => { s.jumpseat = { at, icao: 'XEXB' }; });
    assert.deepEqual(signs(page), words ? [words] : [], at);
    page.unmount();
  }
});

test("Fly's own plan and profiles: the press is busy while SimBrief is read, and the profile says it is being read", async () => {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, planLook: { state: 'checking', message: null } });
  let answer!: (v: ProfilesView) => void, refuse!: (e: Error) => void;
  const draw = async () => {
    const never = async () => { throw new Error('no'); };
    const page = render(snapshot, { lists: { read: never, view: never, profiles: () => new Promise((yes, no) => { answer = yes; refuse = no; }) } });
    await tick();
    airport(page, '#fly-to', 'XEXB');
    await tick();
    return page;
  };
  const page = await draw();
  assert.deepEqual(signs(page), ['Reading your plan from SimBrief…', "Reading SimBrief's profiles…"]);
  await act(async () => answer({ state: 'cantRead', remembered: null, saved: [], listed: [] }));
  page.update({ ...snapshot, offer: { ...snapshot.offer!, planLook: { state: 'failed', message: 'SimBrief did not answer.' } } });
  assert.deepEqual(signs(page), []);
  page.unmount();
  const refused = await draw();
  await act(async () => refuse(new Error('no')));
  assert.deepEqual(signs(refused), ['Reading your plan from SimBrief…']);
  refused.unmount();
});

const plan = 'Reading your plan from SimBrief…';
/** A recorded flight, its plan being read or not. */
const checking = (name: Name, state: 'checking' | 'failed') => {
  const s = load(name);
  Object.assign(s.flight!.planRead ??= { state, at: null, message: null } as never, { state, message: null });
  return s;
};

test('the plan of a flight: in the ask, its press, the vital and the ticket, and nowhere once the read failed', () => {
  for (const name of ['plan-make', 'plan-picked', 'starting-held-filing'] as Name[]) {
    const page = render(checking(name, 'checking'));
    const found = signs(page);
    assert.ok(found.includes(plan), `${name}: ${found}`);
    page.update(checking(name, 'failed'));
    assert.deepEqual(signs(page), [], name);
    page.unmount();
  }
});

test("the ticket's own press and Dispatch's: the sign in the button while the plan is read again, and the press back after it", () => {
  for (const [name, at] of [['plan-picked', '.fx-pass__stub'], ['starting-tools', '.ol-tk__go']] as [Name, string][]) {
    const page = render(checking(name, 'checking'));
    const press = page.find<HTMLButtonElement>(`${at} button[aria-busy="true"]`);
    assert.deepEqual([press.textContent, press.disabled, press.querySelectorAll('.wp-reading__ring').length], [plan, true, 1], name);
    page.update(checking(name, 'failed'));
    assert.deepEqual([press.isConnected, press.textContent, press.disabled, press.getAttribute('aria-busy')], [true, 'Read the plan again', false, null], name);
    page.unmount();
  }
});

test("the booking and the filing keep the core's words, with the ring only while wayPoint works", () => {
  for (const [name, id] of [['vamsys-window-working', 'makePlan'], ['vamsys-submit', 'submitFiling'], ['starting-held-booking', 'makePlan'], ['starting-held-filing', 'submitFiling'], ['vatsim-connect', 'connect']] as [Name, string][]) {
    for (const at of ['working', 'waiting', 'stopped'] as const) {
      const s = load(name);
      const ask = s.flight!.asks!.find((a) => a.id === id)!;
      Object.assign(ask, { window: at, line: 'These are the words of the core.' });
      const page = render(s);
      assert.deepEqual(signs(page), at === 'working' && id !== 'connect' ? ['These are the words of the core.'] : [], `${name} ${at}`);
      page.unmount();
    }
  }
});

test('a plan read behind a window that does not work: the line says the read, not the words from before it', () => {
  for (const at of ['booked', 'stopped', 'waiting'] as const) {
    const s = checking('vamsys-window-working', 'checking');
    Object.assign(s.flight!.asks!.find((a) => a.id === 'makePlan')!, { window: at, line: 'Booked, but the plan is not in SimBrief yet.' });
    const page = render(s);
    const found = signs(page);
    assert.ok(found.length > 0 && found.every((w) => w === plan), `${at}: ${found}`);
    assert.doesNotMatch(page.text(), /not in SimBrief yet/, at);
    page.unmount();
  }
});

test('a step of wayPoint in Pegasus is no read: the core\'s words, without the ring', () => {
  for (const id of ['refreshPegasus', 'startPegasus'] as const) {
    const s = load('vamsys-window-working');
    s.flight!.asks = [{ ...s.flight!.asks!.find((a) => a.id === 'makePlan')!, id, window: 'working', line: 'These are the words of the core.' }];
    const page = render(s);
    assert.match(page.text(), /These are the words of the core/, id);
    assert.deepEqual(signs(page), [], id);
    page.unmount();
  }
});

test('away from VATSIM: the sign while VATSIM is read for who is online and for the plan, and not after', () => {
  const step = (at: 'checking' | 'lookingForPlan' | 'planUnread' | 'cantTellAtc') => {
    const s = load('vatsim-cruise');
    s.flight = { ...s.flight!, asks: [], away: { step: at, since: '2026-01-10T20:31:20+00:00', offline: false, callsign: 'XMP12', type: 'A320', here: null, online: null, observer: null,
      squawk: null, mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false } };
    return s;
  };
  const page = render(step('checking'));
  assert.deepEqual(signs(page), [readingWords('markOnline')]);
  page.update(step('cantTellAtc'));
  assert.deepEqual(signs(page), []);
  page.update(step('lookingForPlan'));
  assert.deepEqual(signs(page), [readingWords('markPlan')]);
  page.update(step('planUnread'));
  assert.deepEqual(signs(page), []);
  page.unmount();
});

test("wayPoint isn't answering: no sign of anything it read, on the flight, on Fly and in Flows", async () => {
  /** The signs while it answers, then none without it. */
  const silent = (page: Page, snapshot: Snapshot, where: string) => {
    assert.ok(signs(page).length > 0, where);
    page.update(structuredClone(snapshot), true);
    assert.deepEqual(signs(page), [], where);
    assert.equal(page.all('button[aria-busy="true"]').length, 0, where);
  };
  for (const name of ['plan-make', 'plan-picked', 'starting-held-filing', 'vamsys-window-working', 'vamsys-submit'] as Name[]) {
    const s = checking(name, name.startsWith('vamsys') ? 'failed' : 'checking');
    for (const a of s.flight!.asks ?? []) if (name.startsWith('vamsys') && (a.id === 'makePlan' || a.id === 'submitFiling')) a.window = 'working';
    const page = render(s);
    silent(page, s, name);
    page.unmount();
  }
  for (const step of ['checking', 'lookingForPlan'] as const) {
    const s = load('vatsim-cruise');
    s.flight = { ...s.flight!, asks: [], away: { step, since: '2026-01-10T20:31:20+00:00', offline: false, callsign: 'XMP12', type: 'A320', here: null, online: null, observer: null,
      squawk: null, mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false } };
    const page = render(s);
    silent(page, s, step);
    assert.match(page.text(), /isn't answering/);
    assert.equal(page.all('.ol-net__word').length, 0);
    page.unmount();
  }
  const jump = await fly({}, (s) => { s.jumpseat = { at: 'working', icao: 'XEXB' }; });
  silent(jump.page, jump.snapshot, 'jumpseat');
  assert.equal(jump.page.text('.fx-here__says'), "Can't tell: wayPoint isn't answering.");
  jump.page.unmount();
  const held: AirlineLists = { ...ready, at: 'reading', flights: [] };
  const lists = await fly({ view: async () => held, read: async () => held });
  silent(lists.page, lists.snapshot, 'flights');
  lists.page.unmount();
  const own = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, planLook: { state: 'checking', message: null } });
  const never = async () => { throw new Error('no'); };
  const route = render(own, { lists: { read: never, view: never, profiles: never } });
  await tick();
  silent(route, own, 'plan look');
  route.unmount();
  const s = load('start-recent');
  s.setup = { ...s.setup, airline: 'saved', simbrief: 'saved', featured: 'vamsysVatsim' };
  s.sessions = { vamsys: 'checking', simbrief: 'checking' };
  const flows = render(s, { setup: loadSetup('vamsys-connections'), postSetup: never });
  flows.click(flows.all('.wp-app__nav a').find((a) => a.textContent === 'Flows')!);
  await tick();
  silent(flows, s, 'flows');
  flows.unmount();
});

test("the airline's flights: no sign on a reading that a failed look left standing", async () => {
  const held: AirlineLists = { ...ready, at: 'reading', flights: [], version: 'one' };
  let view = async () => held;
  const { page, snapshot } = await fly({ view: () => view(), read: async () => held, show: async () => { throw new Error('No window.'); } });
  // A refused press says nothing of the reading: it goes on.
  page.click(page.find('.fx-here .wp-read-line__again'));
  await tick();
  assert.equal(signs(page).length, 1);
  view = async () => { throw new Error('wayPoint is busy'); };
  page.update({ ...structuredClone(snapshot), lists: { version: 'two', at: null } });
  await tick();
  assert.deepEqual(signs(page), []);
  assert.match(page.text('.fx-here'), /Read again$/);
  // Flights may have been read before: only that nobody answers is known.
  assert.match(page.text('.fx-list'), /wayPoint isn't answering/);
  assert.doesNotMatch(page.text('.fx-list'), /Not read yet/);
  page.unmount();
});

test('the events panel: no sign beside a load that failed, and one again when it is tried again', async () => {
  const view: EventsView = {
    now: '2026-01-10T10:05:00Z', airline: { at: 'reading', readAt: null, events: [] }, networkAt: 'ready', networkReadAt: null, network: [], atc: {}, places: {},
  };
  let answer!: (v: EventsView) => void, refuse!: (e: Error) => void;
  const { page, snapshot } = await fly({ events: () => new Promise((yes, no) => { answer = yes; refuse = no; }), readEvents: () => new Promise(() => {}) });
  page.click('.fx-events');
  await act(async () => answer(view));
  assert.deepEqual(signs(page), ["Reading Example Air's events in vAMSYS…"]);
  page.update(structuredClone(snapshot), true);
  assert.deepEqual(signs(page), []);
  page.update({ ...structuredClone(snapshot), lists: { version: 'two', at: null } });
  await tick();
  await act(async () => refuse(new Error('no')));
  assert.match(page.text('.wp-events'), /Couldn't read events\./);
  assert.deepEqual(signs(page), []);
  const again = () => page.click(page.all('.wp-events button').find((b) => b.textContent === 'Try again')!);
  again();
  await tick();
  assert.deepEqual(signs(page), ['Reading events…']);
  assert.doesNotMatch(page.text('.wp-events'), /Couldn't read events/);
  await act(async () => refuse(new Error('no')));
  assert.deepEqual(signs(page), []);
  again();
  await tick();
  await act(async () => answer({ ...view, airline: { ...view.airline, at: 'ready' } }));
  assert.deepEqual(signs(page), []);
  page.unmount();
});

test('the logbook and the VATSIM history: the sign while they are read, and gone when the read fails', async () => {
  const state = (more: Partial<HistoryState>): HistoryState => ({ hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null, kept: null, ...more } as HistoryState);
  let refuse!: (e: Error) => void;
  const page = render(load('start-recent'), { insights: () => new Promise((_, no) => { refuse = no; }), history: async () => state({ state: 'reading', read: 300, total: 900 }) });
  page.click(page.all('.wp-app__nav a').find((a) => /Logbook/.test(a.textContent!))!);
  await tick();
  assert.deepEqual(signs(page), ['Reading your logbook…']);
  await act(async () => refuse(new Error('no')));
  assert.deepEqual(signs(page), []);
  page.unmount();
});

test('a place that lives on after the read keeps its one status line, so what came of the read is told there', async () => {
  const same = (page: Page, where: string, turn: () => void, from: RegExp, to: RegExp) => {
    const line = page.all('[role="status"]').find((s) => from.test(s.textContent!) && s.querySelector('.wp-reading__ring'));
    assert.ok(line, where);
    turn();
    assert.ok(line.isConnected, `${where}: the line went`);
    assert.equal(line.getAttribute('role'), 'status');
    assert.match(line.textContent!, to, where);
    assert.deepEqual(signs(page), [], where);
  };
  const s = load('vamsys-window-working');
  const window = (at: 'working' | 'stopped', line: string) => {
    const next = structuredClone(s);
    Object.assign(next.flight!.asks!.find((a) => a.id === 'makePlan')!, { window: at, line });
    return next;
  };
  const bar = render(window('working', 'wayPoint is booking.'));
  same(bar, 'the bar', () => bar.update(window('stopped', 'vAMSYS refused it.')), /is booking/, /vAMSYS refused it/);
  bar.unmount();
  const snapshot = load('start-recent');
  snapshot.setup = { ...snapshot.setup, airline: 'saved', simbrief: 'saved', featured: 'vamsysVatsim' };
  for (const sheet of [false, true]) {
    snapshot.sessions = { vatsim: 'checking' };
    const page = render(structuredClone(snapshot), { setup: loadSetup('vamsys-connections'), postSetup: () => new Promise(() => {}) });
    page.click(page.all('.wp-app__nav a').find((a) => a.textContent === 'Flows')!);
    await tick();
    if (sheet) {
      page.click(page.find('button[aria-label="VATSIM account, in Settings"]'));
      await tick();
      await tick();
    }
    const at = { ...page, all: (selector: string) => page.all(selector).filter((e) => !sheet || e.closest('.wp-flow-step__panel')) };
    same(at, sheet ? 'the account in Settings' : 'Flows', () => page.update({ ...structuredClone(snapshot), sessions: { vatsim: 'signedOut' } }), /Checking…/, /Not signed in/);
    page.unmount();
  }
});

test('away: the line that counts down to the next event is not read out, the one after it is', () => {
  const step = (at: 'away' | 'checking') => {
    const s = load('vatsim-cruise');
    s.flight = { ...s.flight!, asks: [], away: { step: at, since: '2026-01-10T20:31:20+00:00', offline: false, callsign: 'XMP12', type: 'A320', here: null, online: null, observer: null,
      squawk: null, mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false } };
    return s;
  };
  const page = render(step('away'));
  assert.equal(page.find('.ol-ask [role="status"]').getAttribute('aria-live'), 'off');
  page.update(step('checking'));
  assert.equal(page.find('.ol-net__word').textContent, readingWords('markOnline'));
  page.unmount();
});

test('sign-ins, the setup, the apps and the update: the same sign, gone when the read ends', async () => {
  const snapshot = load('start-recent');
  snapshot.setup = { ...snapshot.setup, airline: 'saved', simbrief: 'saved', featured: 'vamsysVatsim' };
  snapshot.sessions = { vamsys: 'checking', simbrief: 'checking' };
  const flows = async (setup: Parameters<typeof render>[1]) => {
    const page = render(structuredClone(snapshot), setup);
    page.click(page.all('.wp-app__nav a').find((a) => a.textContent === 'Flows')!);
    await tick();
    return page;
  };
  let page = await flows({});
  assert.ok(signs(page).includes('Reading your setup…'));
  page.unmount();
  page = await flows({ setup: () => Promise.reject(new Error('no')) as never });
  assert.ok(!signs(page).includes('Reading your setup…'));
  page.unmount();
  page = await flows({ setup: loadSetup('vamsys-connections'), postSetup: async (post) => (post[0] === 'apps/scan' ? Promise.reject(new Error('no')) : loadSetup('vamsys-connections')) });
  const checks = signs(page);
  assert.ok(checks.length > 0 && checks.every((w) => w === 'Checking…'), String(checks));
  page.update({ ...snapshot, sessions: { vamsys: 'cantTell', simbrief: 'signedIn' } });
  assert.deepEqual(signs(page), []);
  page.unmount();
});

test('About and Add your own: the sign while GitHub and the PC are looked at, and not after', async () => {
  const { AboutCard } = await source('/src/components/AboutCard.tsx');
  const { AddApp } = await source('/src/components/AddApp.tsx');
  const { YourApps } = await source('/src/components/YourApps.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const at = { all: (selector: string) => [...host.querySelectorAll<HTMLElement>(selector)] };
  let refuse!: (e: Error) => void;
  const later = () => new Promise((_, no) => { refuse = no; });
  const update = { state: 'none', version: null, build: null, newBuild: false, inApp: false, prompt: false, failed: false, checkedAt: null, couldNotCheck: false };
  act(() => root.render(createElement(AboutCard, { update, press: later })));
  act(() => host.querySelector('button')!.click());
  assert.deepEqual(signs(at), ['Checking for a new version…']);
  await act(async () => refuse(new Error('no')));
  assert.deepEqual(signs(at), []);
  act(() => root.render(createElement(AddApp, { appChoices: later, browseApp: later, onPick: () => {}, onClose: () => {} })));
  assert.deepEqual(signs(at), ['Looking for programs on your PC…']);
  await act(async () => refuse(new Error('no')));
  assert.deepEqual(signs(at), []);
  const view = loadSetup('apps');
  for (const looking of [true, false]) {
    act(() => root.render(createElement(YourApps, { view, busy: false, looking, post: () => {}, scan: () => {}, onAdd: () => {} })));
    assert.deepEqual(signs(at), looking ? ['Looking for your apps…'] : []);
  }
  act(() => root.unmount());
  host.remove();
});
