// The tablet's version: nothing opens on the PC before the page has said so, and a link of today's page is a press that
// names its page. The page here is the tablet's one (testing/dom.ts).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, beforeEach, test } from 'node:test';
import type { EventsView } from './events.ts';
import { helps } from './testing/plugins.ts';
import type { Snapshot } from './state.ts';
import { load, loadSetup, type Name } from './testing/snapshots.ts';
import { WINDOW_ROUTES } from './onThePc.ts';

process.env.WAYPOINT_PAGE = 'tablet';
const { act, close, createElement, createRoot, document, render, source, window } = await import('./testing/dom.ts');
after(close);

// The page's own module: what is imported by its path is another copy.
const { listCalls, post, postSignIn, postStart, postPlan } = await source('/src/answer.ts') as typeof import('./answer.ts');
const { AboutCard } = await source('/src/components/AboutCard.tsx');
const { FindHelp } = await source('/src/components/FindHelp.tsx');
const { EventsPanel } = await source('/src/components/EventsPanel.tsx');
const { useUpdatePrompt } = await source('/src/useUpdatePrompt.ts');
const { Banner } = await source('/src/components/Banner.tsx');
const { OnThePc } = await source('/src/components/OnThePc.tsx');

const tick = () => act(async () => { await new Promise((ok) => setTimeout(ok, 0)); });
const SAYS = "This opens on your PC's screen. It can cover the sim.";

let sent: [string, unknown][] = [];
let answer = () => Response.json({ opened: true });
Object.assign(globalThis, { fetch: async (url: string, init?: RequestInit) => {
  // What is only read has no answer here.
  if (init?.method !== 'POST') return new Promise<Response>(() => {});
  sent.push([url, init.body ? JSON.parse(String(init.body)) : null]);
  return answer();
} });
beforeEach(() => { sent = []; answer = () => Response.json({ opened: true }); });

const question = () => document.querySelector('#pc-question')?.closest('[role="dialog"]') ?? null;
const button = (words: string, within: ParentNode = document) => {
  const found = [...within.querySelectorAll('button')].filter((b) => b.textContent!.trim() === words);
  assert.equal(found.length, 1, `one button ${words}`);
  return found[0];
};
const press = async (words: string, within?: ParentNode) => { act(() => button(words, within).click()); await tick(); };
/** Nothing in the page leads out of it. */
const leadsNowhere = (name: string) => assert.deepEqual([...document.querySelectorAll('a, [target]')]
  .filter((e) => e.hasAttribute('target') || new window.URL((e as HTMLAnchorElement).href || '/', window.location.href).origin !== window.location.origin).map((e) => e.outerHTML), [], name);

/** Components by themselves, with the question beside them, as App draws it. */
function drawn(...elements: unknown[]) {
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render([...elements, createElement(OnThePc, { key: 'pc', reporting: null, onClose: () => {} })] as never));
  return { host, done: () => { act(() => root.unmount()); host.remove(); } };
}
/** Presses it, and says what was asked for once the pilot agreed. Before that nothing goes out. */
async function opens(words: string, within?: ParentNode): Promise<unknown> {
  sent = [];
  await press(words, within);
  assert.ok(question(), `${words}: asked first`);
  assert.ok(question()!.textContent!.includes(SAYS));
  assert.deepEqual(sent, [], `${words}: nothing went out yet`);
  await press('Open on the PC', question()!);
  assert.equal(question(), null);
  assert.equal(sent.length, 1, words);
  assert.equal(sent[0][0], '/api/pc/open');
  return sent[0][1];
}

test('risk 5: every route that opens a window waits for the question, and Not now sends nothing', async () => {
  const page = render(load('start-empty'));
  for (const route of WINDOW_ROUTES) {
    const url = route.replace(/\{[^}]+\}/g, 'x1'), body = route === '/api/reset' ? { kind: 'settings', word: '', copy: true } : route.startsWith('/api/plugins/') ? { key: 'open' } : { a: 1 };
    sent = [];
    let told: { code?: string; message?: string } | null = null;
    act(() => void post(url, body).catch((e) => { told = e; }));
    await tick();
    assert.ok(question()?.textContent!.includes(SAYS), route);
    assert.deepEqual(sent, [], `${route}: nothing went out before the answer`);
    await press('Not now', question()!);
    assert.deepEqual([sent, question(), told!.code, told!.message], [[], null, 'not-now', ''], route);
    act(() => void post(url, body));
    await tick();
    assert.deepEqual(sent, [], route);
    await press('Open on the PC', question()!);
    assert.deepEqual(sent, [[url, body]], route);
  }
  page.unmount();
});

test('a press that opens nothing is not asked about, nor is any other', async () => {
  const page = render(load('start-empty'));
  for (const [url, body] of [['/api/flights', { scenario: 'justFly' }], ['/api/flights', { scenario: 'simbriefVatsim', planId: '1' }], ['/api/airline/jumpseat', { icao: 'XEXA', notThrough: true }],
    ['/api/reset', { kind: 'settings', word: '', copy: false }], ['/api/flights/x1/cancel', undefined], ['/api/flights/x1/plan/read', { reason: 'made' }], ['/api/airline/read', { again: true }],
    ['/api/plugins/x1/settings', { key: 'use', version: 'A1', value: true }]] as const) {
    sent = [];
    act(() => void post(url, body));
    await tick();
    assert.equal(question(), null, url);
    assert.equal(sent.length, 1, url);
  }
  page.unmount();
});

test('every request of the page goes through the one place that asks', () => {
  const folder = new URL('./', import.meta.url);
  const files = readdirSync(folder, { recursive: true }).map(String).filter((f) => /\.tsx?$/.test(f) && !/\.test\.ts$|testing/.test(f));
  assert.ok(files.length > 100);
  // In answer.ts: `request`, and the pictures, which are only read.
  const fetching = files.flatMap((f) => [...readFileSync(new URL(f.replaceAll('\\', '/'), folder), 'utf8').matchAll(/(?<!this\.)\bfetch\(|XMLHttpRequest|sendBeacon/g)].map(() => f));
  assert.deepEqual(fetching, ['answer.ts', 'answer.ts']);
});

test('without the question on the page nothing goes out: locked, or as the page locks', async () => {
  const pin = { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0 };
  const page = render(load('start-empty'), { lock: { ...pin, locked: false } });
  let told: string | null = null;
  act(() => void post('/api/backup/folder').catch((e) => { told = e.code; }));
  await tick();
  assert.ok(question());
  page.update(null, false, pin);
  await tick();
  assert.deepEqual([sent, told, question()], [[], 'not-now', null]);
  await assert.rejects(post('/api/backup/folder'), { code: 'not-now' });
  assert.deepEqual(sent, []);
  page.unmount();
});

test('the question lies over the page, takes the focus, and gives it back', async () => {
  const page = render(load('starting-held-filing'));
  const charts = button('Charts');
  charts.focus();
  await press('Charts');
  assert.equal(document.activeElement?.id, 'pc-question');
  assert.ok(charts.closest('[inert]'), 'the page behind is inert');
  await press('Not now', question()!);
  assert.equal(document.activeElement, charts);
  assert.equal(charts.closest('[inert]'), null);
  assert.equal(page.all('.wp-toast').length, 0, 'and nothing is said');
  page.unmount();
});

test('a press on a flight or on Fly that is not to be: no words of a refusal, and the press is there again', async () => {
  const flight = load('starting-held-filing');
  const page = render(flight, { plan: () => postPlan(flight.flight!.id, { type: 'filingOpen' }) as Promise<never> });
  const filing = page.all('button').find((b) => page.planned.length === 0 && /filing|File it|myVATSIM/i.test(b.textContent!) && !(b as HTMLButtonElement).disabled)!;
  assert.ok(filing);
  act(() => filing.click());
  await tick();
  assert.equal(page.planned.length, 1);
  assert.ok(question());
  const banners = () => page.all('.wp-banner').map((b) => b.textContent);
  const before = banners();
  await press('Not now', question()!);
  assert.deepEqual([banners(), sent], [before, []]);
  assert.equal((filing as HTMLButtonElement).disabled, false);
  page.unmount();
});

// The nine places of a link.
test('Charts and the OFP name the flight', async () => {
  for (const name of ['vatsim-cruise', 'starting-held-filing', 'vatsim-connected'] as Name[]) {
    const s = load(name);
    const page = render(s);
    leadsNowhere(name);
    assert.deepEqual(await opens('Charts'), { name: 'charts', id: s.flight!.id });
    assert.equal(page.find('.wp-toast__title').textContent, "Opened on your PC's screen.");
    page.unmount();
  }
  const s = load('vatsim-ready');
  const page = render(s);
  leadsNowhere('vatsim-ready');
  assert.deepEqual(await opens('Open the OFP'), { name: 'ofp', id: s.flight!.id });
  page.unmount();
});

test('a refusal is told in its words', async () => {
  const page = render(load('vatsim-cruise'));
  answer = () => Response.json({ error: { code: 'open-too-soon', message: 'wayPoint opened a page on the PC a moment ago.' } }, { status: 429 });
  await opens('Charts');
  assert.equal(page.find('.wp-toast__title').textContent, 'wayPoint opened a page on the PC a moment ago.');
  page.unmount();
});

test('an event is named by its id, on the pass and in the panel', async () => {
  const at = '2026-01-10T10:00:00Z', to = '2026-01-10T14:00:00Z';
  const view: EventsView = {
    now: at, networkAt: 'ready', networkReadAt: at, atc: {}, places: {},
    airline: { at: 'ready', readAt: at, events: [{ id: 'e7', name: 'Invented Horizons', kind: 'event', points: null, start: at, end: to, airports: ['XEXB'], connected: [], networks: [], flightTime: null, link: 'https://va.example.com/events/e7', vatsimRequired: false }] },
    network: [{ id: 9002, type: 'Event', name: 'Invented Night', link: 'https://my.vatsim.net/events/invented-night', airports: ['XEXB'], routes: [], start: at, end: to, description: null }],
  };
  const { host, done } = drawn(createElement(EventsPanel, { key: 'e', view, failed: false, retrying: false, load() {}, airline: null, state: null, readable: false, flightOpen: false, press() {}, waits: { airline: null, network: null },
    networkRefused: null, networkReading: false, readNetwork() {}, served: new Set(['XEXB']), all: true, setAll() {}, airport: null, filters: false, pickAirport: null, onClose() {} }));
  leadsNowhere('events');
  assert.deepEqual(await opens('Invented Horizons', host), { name: 'airline-event', id: 'e7' });
  assert.deepEqual(await opens('Invented Night', host), { name: 'vatsim-event', id: '9002' });
  done();
  const { passLines } = await source('/src/events.ts') as typeof import('./events.ts');
  const { PassEvents } = await source('/src/components/StartScreen.tsx');
  const pass = drawn(createElement(PassEvents, { key: 'p', lines: passLines('XEXA', 'XEXB', '2026-01-10T11:00:00Z', view, true, new Set(['XEXB'])) }));
  leadsNowhere('pass');
  const [own, network] = [...pass.host.querySelectorAll('button')].map((b) => b.textContent!);
  assert.deepEqual(await opens(own, pass.host), { name: 'airline-event', id: 'e7' });
  assert.deepEqual(await opens(network, pass.host), { name: 'vatsim-event', id: '9002' });
  pass.done();
});

const newer = { state: 'newer', version: '9.9.9', build: 1, newBuild: false, inApp: false, prompt: true, failed: false, checkedAt: null, couldNotCheck: false };
test('About, the help and the report name fixed pages, and the program knows each name', async () => {
  const names: string[] = [];
  const about = drawn(createElement(AboutCard, { key: 'a', update: newer }));
  leadsNowhere('About');
  for (const words of [...about.host.querySelectorAll('.wp-about__links button')].map((b) => b.textContent!)) names.push((await opens(words, about.host) as { name: string }).name);
  assert.equal(names.length, 7);
  // The names in the note's sentence are plain words there and presses in the list.
  assert.match(about.host.querySelector('.wp-about__note')!.textContent!, /VATSpy Data Project and the SimAware TRACON Project, under CC BY-SA 4\.0\.$/);
  about.done();
  for (const [id, help] of [...Object.entries(helps()), ['pin', { link: undefined, words: '' }] as const]) {
    const { host, done } = drawn(createElement(FindHelp, { key: 'h', id }));
    leadsNowhere(id);
    if (help.link) names.push((await opens(help.words!, host) as { name: string }).name);
    done();
  }
  const Prompt = () => createElement(Banner, { banners: useUpdatePrompt({ ...load('start-empty'), update: newer, flight: null } as Snapshot) });
  // A newer wayPoint is got on the PC.
  const prompt = drawn(createElement(Prompt, { key: 'u' }));
  assert.doesNotMatch(prompt.host.textContent! + about.host.textContent!, /download page/);
  prompt.done();
  for (const [kind, words] of [['problem', 'Report a problem'], ['idea', 'Suggest an improvement']]) {
    const page = render(load('start-empty'), { setup: loadSetup('connections') });
    act(() => page.all('.wp-nav-rail a, .wp-nav-rail button').find((e) => e.textContent!.trim() === 'Settings')!.click());
    await tick();
    act(() => page.all('[role="tab"], button, a').find((e) => e.textContent!.trim() === 'About')!.click());
    await tick();
    act(() => page.all('.wp-about button').find((e) => e.textContent === words)!.click());
    const sheet = document.querySelector('#pc-report')!.closest('[role="dialog"]')!;
    assert.equal(document.querySelector('#pc-report')!.textContent, words);
    assert.equal(sheet.querySelectorAll('input, textarea').length, 0, 'nothing is typed that would be lost');
    names.push((await opens('Open on GitHub', sheet) as { name: string }).name);
    assert.equal(names.at(-1), `report-${kind}`);
    await press('Close', sheet);
    assert.equal(document.querySelector('#pc-report'), null);
    page.unmount();
  }
  const known = [...readFileSync(new URL('../../WayPoint.Core/Setup/PcLinks.cs', import.meta.url), 'utf8').matchAll(/^\s+\["([a-z0-9-]+)"\] =/gm)].map((m) => m[1]);
  // And where the pilot finds what a plugin asks for, which it declares itself: the name is made of its id.
  const declared = Object.entries(helps()).flatMap(([id, help]) => (help.link ? [`help-${id}`] : []));
  assert.deepEqual([...new Set(names)].sort(), [...known, ...declared].sort());
});

test('Dispatch and the sign-in ask too, through the calls the page really makes', async () => {
  const page = render(load('start-empty'));
  for (const call of [() => postStart({ scenario: 'vamsysVatsim', from: 'XEXA', to: 'XEXB' }), () => postSignIn('vatsim'), () => listCalls.show(), () => listCalls.jumpseat('XEXA', false)]) {
    act(() => void call().catch(() => {}));
    await tick();
    assert.deepEqual([!!question(), sent], [true, []]);
    await press('Not now', question()!);
    assert.deepEqual(sent, []);
  }
  page.unmount();
});
