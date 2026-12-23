// The read line: when each service was read and its Read again, and the too-early state, which ends by itself without a read.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { ListCalls } from './answer.ts';
import type { EventsView } from './events.ts';
import type { AirlineLists, MadePlan, ProfilesView, Snapshot } from './state.ts';
import { airport } from './testing/airports.ts';
import { act, close, createElement, createRoot, document, render, source, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const { CoreError } = await source('/src/answer.ts');
const { AboutCard } = await source('/src/components/AboutCard.tsx');
const ready: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));
const tick = () => act(async () => {});
const NOW = '2026-01-10T10:05:00Z';
const READ = '2026-01-10T10:02:00Z';
const SOON = 0.2;
const pass = () => act(() => new Promise((done) => { setTimeout(done, SOON * 1000 + 150); }));
const early = (words: string) => () => Promise.reject(new CoreError(words, 409, 'too-early', SOON));
const never = () => new Promise<never>(() => {});

async function airline(calls: Partial<ListCalls> = {}, view: Partial<AirlineLists> = {}, change: (s: Snapshot) => void = () => {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.now = NOW;
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  change(snapshot);
  const lists = { ...ready, readAt: READ, ...view };
  const answered = async () => lists;
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered, ...calls } });
  await tick();
  return page;
}
const events = (): EventsView => ({
  now: NOW, airline: { at: 'ready', readAt: READ, events: [] }, networkAt: 'ready', networkReadAt: READ, network: [], atc: {}, places: {},
});
async function simBrief(calls: Partial<ListCalls> = {}, offer: Partial<NonNullable<Snapshot['offer']>> = {}, checkPlan?: () => Promise<void>) {
  const snapshot = planned({ aircraft: [{ ...entry('X-EXMP', 'XTWN'), typeFrom: 'found' }], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, ...offer });
  snapshot.now = NOW;
  const page = render(snapshot, { lists: calls, checkPlan });
  await tick();
  return { page, snapshot };
}
const many: ProfilesView = { state: 'ready', listed: [{ id: '10_1', name: 'Example Works Twin' }], saved: [], remembered: null, readAt: READ, limit: null, limitSeconds: null };
const made: MadePlan = {
  id: 'made-1', from: 'XEXA', to: 'XEXB', madeAt: '2026-01-10T09:30:00Z', callsign: 'EXA100', registration: 'X-EXMP', aircraftIcao: 'XTWN',
  departs: '2026-01-10T11:00:00Z', blockMinutes: 90,
};

const FLIGHTS = 'wayPoint read vAMSYS a moment ago. It can read again at 10:06Z.';
const VATSIM = "wayPoint has read VATSIM's events 4 times this hour, which is its own limit. It can read again at 11:00Z.";
const SIMBRIEF = 'SimBrief asked wayPoint to wait. It can ask again at 10:15Z.';

/** Every place with a line: how it is opened with one answer to its press, the line, and the press as the core hears it. */
const places: [string, (press: () => Promise<never>) => Promise<{ page: Page; line: () => Element; presses: () => number }>, string, string, string][] = [
  ['flights', async (press) => {
    const page = await airline({ read: (again) => (again ? press() : Promise.resolve({ ...ready, readAt: READ })) });
    return { page, line: () => page.find('.fx-here .wp-read-line'), presses: () => page.listed.filter(([n, again]) => n === 'read' && again).length };
  }, 'vAMSYS:read 10:02Z', 'Reading your flights in vAMSYS…', FLIGHTS],
  ["the airline's events", async (press) => {
    const page = await airline({ events: async () => events(), readEvents: (again) => (again ? press() : Promise.resolve({} as AirlineLists)), readNetworkEvents: never });
    page.click('.fx-events');
    await tick();
    return { page, line: () => page.all('.wp-events__head .wp-read-line')[0], presses: () => page.listed.filter(([n, again]) => n === 'readEvents' && again).length };
  }, 'Example Air:read 10:02Z', '', FLIGHTS],
  ["VATSIM's events", async (press) => {
    const page = await airline({ events: async () => events(), readEvents: async () => ({} as AirlineLists), readNetworkEvents: press });
    page.click('.fx-events');
    await tick();
    return { page, line: () => page.all('.wp-events__head .wp-read-line')[1], presses: () => page.listed.filter(([n]) => n === 'readNetworkEvents').length };
  }, 'VATSIM:read 10:02Z', "Reading VATSIM's events…", VATSIM],
  ['profiles', async (press) => {
    const { page } = await simBrief({ profiles: async () => many, readProfiles: press });
    airport(page, '#fly-to', 'XEXB');
    await tick();
    return { page, line: () => page.find('.fx-facts .wp-read-line'), presses: () => page.listed.filter(([n]) => n === 'readProfiles').length };
  }, 'read 10:02Z', "Reading SimBrief's profiles…", SIMBRIEF],
];

test('each service has its time and one press that reads; while it reads, the sign stands in the place of the press', async () => {
  for (const [name, open, time, sign] of places) {
    const { page, line, presses } = await open(never);
    assert.equal(line().textContent, `${time}Read again`, name);
    page.click(line().querySelector('button')!);
    await tick();
    assert.equal(presses(), 1, name);
    if (sign && name !== 'flights') {
      assert.equal(line().querySelector('[role="status"]')!.textContent, sign, name);
      assert.equal(line().querySelector('button'), null, name);
    }
    page.unmount();
  }
});

test('the flights and the events of the airline have the sign while the core reads them', async () => {
  let page = await airline({}, { at: 'reading' });
  assert.equal(page.text('.fx-here .wp-read-line'), 'vAMSYS:read 10:02ZReading your flights in vAMSYS…Show the window');
  // Once on the page.
  assert.equal(page.all('.wp-reading__ring').length, 1);
  page.unmount();
  const reading = { ...events(), airline: { ...events().airline, at: 'reading' as const } };
  page = await airline({ events: async () => reading, readEvents: async () => ({} as AirlineLists) });
  page.click('.fx-events');
  await tick();
  assert.equal(page.text('.wp-events__head .wp-read-line'), "Example Air:read 10:02ZReading Example Air's events in vAMSYS…");
  page.unmount();
});

test('too early: the reason stands in the place of the press until the time, then the press is back and nothing was read', async () => {
  for (const [name, open, time, , words] of places) {
    const { page, line, presses } = await open(early(words));
    page.click(line().querySelector('button')!);
    await tick();
    assert.equal(line().textContent, time + words, name);
    assert.equal(line().querySelector('button'), null, name);
    // Said once, and not as an error.
    assert.equal(document.body.textContent!.split(words).length, 2, name);
    const asked = page.listed.length;
    await pass();
    assert.equal(line().textContent, `${time}Read again`, name);
    assert.deepEqual([presses(), page.listed.length], [1, asked], name);
    page.unmount();
  }
});

test('a service whose name holds markup is written in the sentence as it is', async () => {
  const words = '<b>Example</b><img src=x onerror=alert(1)> asked wayPoint to wait. It can ask again at 10:15Z.';
  for (const [name, open, time] of places) {
    const { page, line } = await open(early(words));
    page.click(line().querySelector('button')!);
    await tick();
    assert.equal(line().textContent, time + words, name);
    assert.equal(line().querySelector('b, img'), null, name);
    page.unmount();
  }
});

test('the limit a list brings is timed from when it came, and the list stays', async () => {
  const page = await airline({}, { at: 'limited', limit: FLIGHTS, limitSeconds: SOON });
  assert.equal(page.text('.fx-here .wp-read-line'), `vAMSYS:read 10:02Z${FLIGHTS}`);
  assert.ok(page.all('.fx-list [role="radio"]').length > 0);
  await pass();
  assert.equal(page.text('.fx-here .wp-read-line'), 'vAMSYS:read 10:02ZRead again');
  page.unmount();
});

test('with no list at all the pilot books by hand: the limit, and Read again only after it', async () => {
  const page = await airline({}, { at: 'limited', limit: FLIGHTS, limitSeconds: SOON, flights: [], readAt: null });
  assert.ok(page.text('.fx-book').includes(FLIGHTS));
  assert.throws(() => page.button('Read again'));
  await pass();
  assert.ok(page.button('Read again'));
  page.unmount();
});

test('during a flight the airline\'s events say when they are read again, with no press; VATSIM\'s keep theirs', async () => {
  const page = await airline({ events: async () => events(), readEvents: async () => ({} as AirlineLists) }, {}, (s) => { s.offer = null; });
  page.click('.fx-events');
  await tick();
  assert.deepEqual(page.all('.wp-events__head .wp-read-line').map((l) => l.textContent),
    ['Example Air:read 10:02ZvAMSYS is read again after this flight.', 'VATSIM:read 10:02ZRead again']);
  page.unmount();
});

test('the SimBrief plan: its time, one check a press, the sign while it runs and the plan stays', async () => {
  const offer = { plan: made, planLook: { state: 'found' as const, message: null, readAt: '2026-01-09T23:50:00Z' } };
  const { page, snapshot } = await simBrief({}, offer);
  const line = () => page.text('.fx-plan .wp-read-line');
  assert.equal(line(), 'read 9 Jan 23:50ZRead again');
  page.update({ ...snapshot, offer: { ...snapshot.offer!, planLook: { ...offer.planLook, state: 'checking' } } });
  assert.equal(line(), 'read 9 Jan 23:50ZReading your plan from SimBrief…');
  assert.match(page.text('.fx-plan__route'), /XEXA to XEXB/);
  page.update({ ...snapshot, offer: { ...snapshot.offer!, planLook: { ...offer.planLook, state: 'failed', message: 'SimBrief did not answer.' } } });
  assert.match(page.text('.fx-plan'), /read 9 Jan 23:50ZRead againSimBrief did not answer\./);
  page.unmount();
});

test('the SimBrief plan too early, on Fly with a plan and without, and on the flight: one press, one answer, and the press is back', async () => {
  for (const [offer, where, back] of [[{ plan: made, planLook: { state: 'found', message: null, readAt: READ } }, '.fx-plan', 'Read again'], [{}, '.fx-book', 'Check SimBrief for a plan']] as const) {
    const { page } = await simBrief({}, offer as object, early(SIMBRIEF));
    page.click(page.all(`${where} button`).find((b) => b.textContent === back)!);
    await tick();
    assert.ok(page.text(`${where} .wp-read-line`).endsWith(SIMBRIEF));
    assert.equal(page.all('.wp-banner').length, 0);
    await pass();
    assert.ok(page.all(`${where} button`).some((b) => b.textContent === back));
    assert.equal(page.planChecks, 1);
    page.unmount();
  }
  const s = load('vamsys-submit');
  s.flight!.starting = { ...structuredClone(load('starting-tools').flight!.starting!), heldFor: 'filing' };
  s.now = NOW;
  s.flight!.plan!.pickedAt = '2026-01-09T23:50:00Z';
  const page = render(s, { plan: early(SIMBRIEF) });
  page.click(page.button('Read the plan again'));
  await tick();
  assert.ok(page.text('.ol-tk__go').includes(SIMBRIEF));
  assert.equal(page.all('.wp-banner').length, 0);
  await pass();
  assert.ok(page.button('Read the plan again'));
  assert.equal(page.planned.length, 1);
  page.unmount();
});

test('profiles that can not be read say whose limit it is, in the list too', async () => {
  const { page } = await simBrief({ profiles: async () => ({ ...many, state: 'cantRead', limit: SIMBRIEF, limitSeconds: SOON }), readProfiles: never });
  airport(page, '#fly-to', 'XEXB');
  await tick();
  assert.doesNotMatch(page.text('.fx-facts'), /can't be read now/);
  assert.ok(page.text('.fx-facts .wp-read-line').endsWith(SIMBRIEF));
  page.click(page.find('[aria-controls="fly-profile-list"]'));
  assert.ok(page.text('#fly-profile-list').endsWith(SIMBRIEF));
  await pass();
  assert.ok(page.text('#fly-profile-list').endsWith("SimBrief's profiles can't be read now."));
  page.unmount();
});

test('profiles whose plugin is not in use say so, and the press stays', async () => {
  const words = 'wayPoint did not ask this service: its plugin is not in use.';
  const { page } = await simBrief({ profiles: async () => ({ ...many, state: 'cantRead', limit: words, limitSeconds: null }), readProfiles: never });
  airport(page, '#fly-to', 'XEXB');
  await tick();
  assert.ok(page.text('.fx-facts').includes(words));
  assert.ok(page.all('.fx-facts .wp-read-line button').length > 0);
  page.click(page.find('[aria-controls="fly-profile-list"]'));
  assert.ok(page.text('#fly-profile-list').endsWith(words));
  page.unmount();
});

test('Check now too early says when, in the place of the press, and never "try again later"', async () => {
  const words = 'wayPoint asked GitHub a moment ago. It can ask again at 10:06Z.';
  const update = { state: 'none', version: null, build: null, newBuild: false, inApp: false, prompt: false, failed: false, checkedAt: null, couldNotCheck: true };
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(AboutCard, { update, press: early(words) })));
  const row = () => host.querySelector('.wp-about__update')!.textContent;
  await act(async () => { host.querySelector<HTMLButtonElement>('.wp-about__update button')!.click(); });
  assert.equal(row(), `Couldn't check.${words}`);
  await pass();
  assert.equal(row(), "Couldn't check. Try again later.Check now");
  act(() => root.unmount());
  host.remove();
});

test('in flight VATSIM has its time and no press', () => {
  const s = load('vatsim-cruise');
  s.now = NOW;
  s.flight!.network!.readAt = READ;
  const page = render(s);
  const line = page.all('.ol-read').find((l) => l.textContent!.startsWith('VATSIM'))!;
  assert.equal(line.textContent, 'VATSIM read 10:02Z');
  assert.equal(line.querySelector('button'), null);
  page.unmount();
});

// The pass beside it has its own press only on a wide page; the section is there on every one.
test('the plan that differs, too early: the reason stands in the place of its own press', async () => {
  const page = render(load('plan-differs'), { plan: early(SIMBRIEF) });
  const press = () => page.all('.wp-differ__actions button').find((b) => b.textContent === 'Read the plan again');
  page.click(press()!);
  await tick();
  assert.ok(page.text('.wp-differ__actions').endsWith(SIMBRIEF));
  assert.equal(press(), undefined);
  assert.equal(page.all('.wp-banner').length, 0);
  await pass();
  assert.ok(press());
  page.unmount();
});

test('the press of the ask: too early is said once, at the press that reads it', async () => {
  const s = load('plan-make');
  s.flight!.plan = load('plan-differs').flight!.plan;
  const page = render(s, { plan: early(SIMBRIEF) });
  page.click(page.all('.ol-step__ask button').find((b) => b.textContent === "I've generated it")!);
  await tick();
  assert.equal(document.body.textContent!.split(SIMBRIEF).length, 2);
  assert.ok(page.text('.ol-tk__go').includes(SIMBRIEF));
  page.unmount();
});

/** A route and an aircraft of the pilot's own, then SimBrief's plan in use instead. */
async function planInUse() {
  const offer = { plan: made, planLook: { state: 'found' as const, message: null, readAt: READ } };
  const { page, snapshot } = await simBrief({}, offer);
  airport(page, '#fly-to', 'XEXC');
  await tick();
  page.click(page.button('Use this plan'));
  await tick();
  const read = async (plan: MadePlan) => {
    page.update({ ...snapshot, offer: { ...snapshot.offer!, plan } });
    await tick();
  };
  const dispatch = () => page.button('Dispatch');
  return { page, read, dispatch };
}

test('Read again on the plan in use: the newer plan of the same flight is in use and is what Dispatch sends', async () => {
  const { page, read, dispatch } = await planInUse();
  await read({ ...made, id: 'made-2', callsign: 'EXA200' });
  assert.equal(page.text('.fx-plan .fx-tag'), 'In use');
  page.click(dispatch());
  await tick();
  const [sent] = page.started;
  assert.deepEqual([sent.planId, sent.from, sent.to, sent.callsign], ['made-2', 'XEXA', 'XEXB', 'EXA200']);
  page.unmount();
});

test('a newer plan for another flight is said, and Dispatch waits for the pilot instead of taking what was typed before', async () => {
  const other: MadePlan = { ...made, id: 'made-3', to: 'XEXD' };
  const said = /This is SimBrief's latest plan now\. You were using the one from XEXA to XEXB\./;
  for (const [press, planId, to] of [['Use this plan', 'made-3', 'XEXD'], ["Don't use it", undefined, 'XEXC']] as const) {
    const { page, read, dispatch } = await planInUse();
    await read(other);
    assert.match(page.text('.fx-plan'), said);
    assert.equal(dispatch().getAttribute('aria-disabled'), 'true');
    page.click(dispatch());
    await tick();
    assert.equal(page.started.length, 0);
    assert.match(document.body.textContent!, /SimBrief's latest plan is for another flight\. Choose on its card\./);
    page.click(page.button(press));
    await tick();
    assert.doesNotMatch(page.text('.fx-plan'), said);
    assert.equal(dispatch().getAttribute('aria-disabled'), 'false');
    page.click(dispatch());
    await tick();
    assert.deepEqual([page.started[0].planId, page.started[0].to], [planId, to]);
    page.unmount();
  }
  // A route typed now is the pilot's answer too.
  const { page, read, dispatch } = await planInUse();
  await read(other);
  airport(page, '#fly-to', 'XEXB');
  await tick();
  assert.equal(dispatch().getAttribute('aria-disabled'), 'false');
  page.unmount();
});
