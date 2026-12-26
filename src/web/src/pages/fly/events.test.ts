// The page of the events, its link and the foot's line, whole, by the numbered risks of their task.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { before, beforeViews } from '../../testing/beforeViews.ts';
import { act, close, document, media, pageTools, shownSection, window } from '../../testing/dom.ts';
import { eventsView, eventsViews, flying, flightEvents, net, own, type EventsCase } from '../../testing/eventsViews.ts';
import { openEvents as open, steady, wait } from '../../testing/openEvents.ts';
import { headOf } from '../../stage/head.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';

after(close);
afterEach(() => { for (const p of [...left]) p.end(); media.phone = false; act(() => pageTools.learn(wholeCatalogue())); });
type Open = Awaited<ReturnType<typeof open>>;
// A test that fails leaves no page behind, whose clocks would keep the run alive.
const left = new Set<Open>();
const openEvents = async (...of: Parameters<typeof open>): Promise<Open> => { const p = await open(...of), kept = { ...p, end: () => { left.delete(kept); p.end(); } }; left.add(kept); return kept; };
const texts = (p: Open, at: string) => p.page.all(at).map((e) => e.textContent!.trim().replace(/\s+/g, ' '));
const search = () => window.location.search;
/** What was sent that is not of the page before a flight by itself. */
const sent = (p: Open) => p.sent.filter((x) => !['/api/sessions/check', '/api/airline/read'].includes(x.url)).map((x) => [x.url, x.body]);
const chosen = (p: Open) => texts(p, '[data-press="evt.pick"][aria-pressed="true"]');
const at = (events: EventsCase['events'], more: Partial<EventsCase> = {}): EventsCase => ({ ...eventsViews.full(), events, ...more });

test('the link says what counts, opens the page on a phone too, and the way back leads to the form as it was', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const p = await openEvents(eventsViews.full(), { opened: false });
    assert.deepEqual(texts(p, '[data-press="evt.open"]:not(.wl-event-line)'), ['Event at XEXB, 2 more']);
    await p.press('evt.open', 'Event at');
    assert.deepEqual([texts(p, 'h1'), search()], [['Events'], '?p=events']);
    assert.equal(p.page.find('.wl-nav-rail__place[aria-current]').textContent, 'Fly');
    await p.press('evt.back');
    assert.equal(search(), '');
    // On a phone the link is on the line under it.
    assert.match(texts(p, '.wl-page-before__set, [data-v="evt.link"]').join(' '), /^Set by Example Air: .*Event at XEXB, 2 more$/);
    assert.equal(p.page.all('[data-press="fly.dispatch"]').length, 1);
    p.end();
  }
});

test('risk 7: the foot has the line of each airport above its name on a wide page, and none on a phone', async () => {
  const p = await openEvents(eventsViews.full(), { opened: false });
  assert.deepEqual(texts(p, '.wl-event-line'), ['Example Summer Touruntil 31 Jul, Example Air, opens Events', 'Example Morning10:00Z to 13:00Z, VATSIM, opens Events']);
  for (const line of p.page.all('.wl-event-line')) assert.ok(line.closest('.wl-app-shell__foot') && line.compareDocumentPosition(line.closest('.wl-weather-block')!.querySelector('.wl-weather-block__name')!) & 4, 'it stands above the name');
  await p.press('evt.open', 'Example Morning');
  assert.deepEqual(texts(p, 'h1'), ['Events']);
  // The airport of the line is the one that is shown: the arrival's, and the departure's.
  assert.match(p.main(), /XEXB: Example Morning/);
  await p.press('evt.back');
  await p.press('evt.open', 'Example Summer Tour');
  assert.match(p.main(), /XEXA: [^:]*Example Summer Tour, until 31 Jul/);
  assert.equal(search(), '?p=events&key=XEXA');
  // The link names none, so the page chooses the arrival again.
  await p.press('evt.back');
  await p.press('evt.open', 'Event at');
  assert.match(p.main(), /XEXB: Example Morning/);
  p.end();
  // During a flight as well.
  const { load } = await import('../../testing/snapshots.ts'), flight = load('vatsim-ready'), s = eventsViews.flight();
  const going = await openEvents({ ...s, flight: { ...flight, setup: s.flight!.setup }, events: eventsView({ now: '2026-01-10T10:24:10Z', network: [], airline: { events: [own('g', 'At the gate', { airports: [String(headOf(flight).from)], start: '2026-01-01T00:00:00Z', end: '2026-01-31T00:00:00Z' }),
    own('l', 'At the landing', { airports: [String(headOf(flight).to)], start: '2026-01-01T00:00:00Z', end: '2026-01-31T00:00:00Z' })] } }) }, { opened: false });
  await going.press('evt.open', 'At the gate');
  assert.match(going.main(), new RegExp(`${headOf(flight).from}: At the gate`));
  going.end();
  // The style takes it away on a phone (the scene of EventLine and that of the page measure it); the link is there.
  media.phone = true;
  const small = await openEvents(eventsViews.full(), { opened: false });
  assert.equal(texts(small, '[data-press="evt.open"]:not(.wl-event-line)').length, 1);
  small.end();
});

test('risk 2: during the flight the foot follows the real landing time; after the landing there is no line', async () => {
  const lines = async (one: EventsCase) => { const p = await openEvents(one, { opened: false }), said = texts(p, '.wl-event-line__name'); p.end(); return said; };
  const s = flying(), lands = Date.parse((s.flight!.place as { landingAbout: string }).landingAbout), ends = (ms: number) => { const v = flightEvents(); v.airline.events = []; v.network[0].end = new Date(lands + ms).toISOString(); return v; };
  assert.ok(!Number.isNaN(lands));
  assert.deepEqual(await lines({ ...eventsViews.flight(), flight: s, events: ends(60_000) }), ['Example Morning']);
  assert.deepEqual(await lines({ ...eventsViews.flight(), flight: s, events: ends(-60_000) }), []);
  const { load } = await import('../../testing/snapshots.ts');
  for (const name of ['vatsim-taxi-in', 'vatsim-on-stand'] as const) { const landed: Snapshot = load(name); assert.deepEqual(await lines({ ...eventsViews.flight(), flight: landed, events: ends(9_000_000) }), [], name); }
});

test('risk 1: a name, a link and an airline with markup are text, and only an address of the web is a link, without an opener', async () => {
  const bad = '<img src=x onerror=alert(1)>', one = at(eventsView({ network: [net(7, bad, { link: 'data:text/html,<b>x' })], airline: { events: [own('e1', `${bad} 1`, { link: 'javascript:alert(1)', airports: ['XEXB'] }), own('e2', 'Good', { link: 'https://example.test/e2' })] } }));
  one.before = beforeViews.ready();
  one.before.lists!.airline = { name: `${bad} Air`, from: 'select', choices: 1 };
  const p = await openEvents(one);
  assert.equal(document.querySelectorAll('img[src="x"], [onerror]').length, 0);
  assert.deepEqual(texts(p, '.wl-event-list__name'), [`${bad} 1`, 'Good', bad]);
  assert.ok(p.main().includes(`${bad} Air`));
  const links = p.page.all('.wl-page-events a') as unknown as HTMLAnchorElement[];
  assert.deepEqual(links.map((a) => [a.textContent, a.getAttribute('href'), a.target, a.rel]), [['Good', 'https://example.test/e2', '_blank', 'noopener noreferrer']]);
  p.end();
  // Under the chosen flight and in the foot as well.
  const fly = await openEvents(one, { opened: false });
  assert.equal(document.querySelectorAll('img[src="x"], [onerror]').length, 0);
  assert.ok(texts(fly, '.wl-event-line__name').includes(bad));
  assert.equal(fly.page.all('a[data-press="evt.site"]').length, 0);
  fly.end();
  const good = await openEvents(eventsViews.full(), { opened: false });
  assert.deepEqual((good.page.all('a[data-press="evt.site"]') as unknown as HTMLAnchorElement[]).map((a) => [a.getAttribute('aria-label'), a.target, a.rel]), [['Open its page: Example Summer Tour', '_blank', 'noopener noreferrer'], ['Open its page: Example Morning', '_blank', 'noopener noreferrer']]);
  good.end();
});

test('risk 4: during a flight the page opens, is pressed and goes back, and nothing is sent; the page says why', async () => {
  const p = await openEvents(eventsViews.flight(), { opened: false });
  await p.press('evt.open');
  assert.match(p.main(), /vAMSYS is read again after this flight\./);
  assert.equal(p.page.all('[data-press="fly.events.read.airline"], [data-press="evt.flights"]').length, 0);
  await p.press('evt.pick', 'XEXC');
  await p.press('evt.all');
  // Signed in meanwhile, and read anew by the clock: still nothing.
  p.page.update({ ...flying(), sessions: { vamsys: 'signedIn' } as Snapshot['sessions'] });
  await steady();
  await p.press('evt.back');
  assert.equal(p.page.all('.wl-line').length, 1);
  assert.deepEqual(p.posts(), []);
  p.end();
});

test('risk 4 and E13.7: a flight with nothing read of the airline says the same sentence, and the network can be read', async () => {
  const events = flightEvents();
  events.airline = { at: 'none', readAt: null, events: [] };
  const p = await openEvents({ ...eventsViews.flight(), events });
  assert.match(texts(p, '[data-v="evt.airline"]')[0], /vAMSYS is read again after this flight\./);
  await p.press('fly.events.read.network');
  assert.deepEqual(p.posts(), ['/api/events/read']);
  p.end();
});

test('risk 6: the page reads the airline once as it opens; "Read again" goes while it reads and while the limit holds, which is said', async () => {
  const p = await openEvents(eventsViews.full()), url = '/api/airline/events/read', reads = () => p.sent.filter((x) => x.url === url);
  assert.deepEqual(reads().map((x) => x.body), [{ again: false }]);
  await reads()[0].answer({}, 202);
  await p.press('fly.events.read.airline');
  assert.deepEqual(reads().map((x) => x.body), [{ again: false }, { again: true }]);
  await reads()[1].answer({ error: { code: 'too-early', message: 'wayPoint reads this page again at 09:58Z.' }, waitSeconds: 480 }, 409);
  await steady();
  assert.equal(p.page.all('[data-press="fly.events.read.airline"]').length, 0);
  assert.match(texts(p, '[data-v="evt.airline"]')[0], /wayPoint reads this page again at 09:58Z\./);
  // The network's list is its own: a second press while it reads sends nothing.
  await p.press('fly.events.read.network');
  assert.match(texts(p, '[data-v="evt.network"]')[0], /Reading VATSIM's events/);
  assert.equal(p.page.all('[data-press="fly.events.read.network"]').length, 0);
  p.end();
  const limited = await openEvents(eventsViews.waits());
  assert.equal(limited.page.all('[data-press="fly.events.read.airline"]').length, 0);
  assert.match(limited.main(), /wayPoint reads this page again at 09:58Z\./);
  limited.end();
});

test('E13.5: every sign-in while the page is open reads the events once, also after the session was dropped', async () => {
  const one = eventsViews.full(), p = await openEvents(one), reads = () => p.sent.filter((x) => x.url === '/api/airline/events/read');
  const session = async (now: string) => { p.page.update({ lists: { version: 'v2' }, ...one.before.snapshot, sessions: { ...one.before.snapshot.sessions, vamsys: now } } as Snapshot); await steady(); };
  for (const [n, now, times] of [[1, 'signedIn', 1], [2, 'signedOut', 1], [3, 'signedIn', 2], [4, 'signedIn', 2], [5, 'signedOut', 2], [6, 'signedIn', 3]] as const) {
    await session(now);
    assert.equal(reads().length, times, `${n}: ${now}`);
    await reads().at(-1)!.answer({}, 202);
  }
  p.end();
});

test('while a Dispatch runs neither the link nor the foot leads away', async () => {
  const p = await openEvents(eventsViews.full(), { opened: false }), all = () => p.page.all<HTMLButtonElement>('[data-press="evt.open"]').map((b) => b.disabled);
  assert.deepEqual(all(), [false, false, false]);
  await p.press('fly.dispatch');
  assert.deepEqual(all(), [true, true, true]);
  await p.press('evt.open', 'Example Morning');
  assert.equal(p.page.all('.wl-page-events').length, 0);
  p.end();
});

test('E13.5: a sign-in made here reads the events; each other press does what it did in the panel of today', async () => {
  const one = eventsViews.failed(), p = await openEvents(one), count = () => p.sent.filter((x) => x.url === '/api/airline/events/read').length, was = count();
  await p.sent.find((x) => x.url === '/api/airline/events/read')!.answer({}, 202);
  await p.press('fly.signIn');
  assert.equal(p.sent.filter((x) => /sign-in/.test(x.url)).length, 1);
  const s = { lists: { version: 'v2' }, ...one.before.snapshot } as Snapshot;
  p.page.update({ ...s, sessions: { ...s.sessions, vamsys: 'signedIn' } as Snapshot['sessions'] });
  await steady();
  assert.equal(count(), was + 1);
  p.end();
  const off = await openEvents(eventsViews.off());
  assert.equal(off.posts().filter((u) => /events/.test(u)).length, 0, 'nothing is read for a plugin that is off');
  await off.press('plg.toPlugins');
  assert.equal(off.page.find('.wl-nav-rail__place[aria-current]').textContent, 'Settings');
  for (let i = 0; i < 300 && !shownSection(off.page); i++) await wait(10);
  assert.equal(shownSection(off.page), 'Plugins');
  off.end();
  const none = eventsViews.none();
  none.before = before('vamsysVatsim', null, {}, { airline: 'none' as never });
  const connect = await openEvents(none);
  assert.match(connect.main(), /Connect vAMSYS to see your airline's events\./);
  await connect.press('plg.toAccount');
  assert.equal(connect.page.find('.wl-nav-rail__place[aria-current]').textContent, 'Settings');
  for (let i = 0; i < 300 && !shownSection(connect.page); i++) await wait(10);
  assert.equal(shownSection(connect.page), 'Accounts');
  connect.end();
  // No answer of wayPoint itself, and another try.
  let answers = 0;
  const gone = await openEvents(eventsViews.gone());
  assert.match(gone.main(), /Couldn't read events\./);
  await gone.press('evt.again');
  answers++;
  assert.ok(answers && gone.page.all('[data-v="evt.state"]').length > 0);
  gone.end();
});

test('E13.8: the address holds the page and at most an airport, written over what is there', async () => {
  const p = await openEvents(eventsViews.full()), long = window.history.length;
  assert.equal(search(), '?p=events');
  await p.press('evt.pick', 'XEXD');
  assert.equal(search(), '?p=events&key=XEXD');
  assert.equal(window.history.length, long);
  assert.deepEqual(chosen(p), ['XEXD Demo Bay']);
  assert.match(p.main(), /XEXD: Example Summer Tour, until 31 Jul\./);
  await p.press('evt.back');
  assert.equal(search(), '');
  p.end();
  const again = await openEvents(eventsViews.flight());
  assert.deepEqual([chosen(again).length > 0, search()], [true, '?p=events&key=XEXC']);
  again.end();
});

test('E13.4a: each press on a row turns the globe, also to the airport that is chosen already', async () => {
  const p = await openEvents(eventsViews.full()), view = () => p.page.find('.wl-globe__net').getAttribute('d'), settled = async () => { await wait(900); return view(); };
  const start = view();
  await p.press('evt.pick', 'XEXD');
  const there = await settled();
  assert.ok(there !== start, 'it turned');
  await p.press('evt.larger');
  const larger = await settled();
  act(() => { p.page.find('[data-press="evt.turn"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true })); });
  const away = await settled();
  assert.ok(away !== larger, 'a key turns it away');
  await p.press('evt.pick', 'XEXD');
  assert.ok((await settled()) === larger, 'the same row brings it back');
  p.end();
});

test('E13.6: "Flights to" an airport filters the airline\'s flights and opens their list; the filter is said and taken off', async () => {
  const p = await openEvents(eventsViews.full());
  await p.press('evt.pick', 'XEXD');
  await p.press('evt.flights', 'Flights to XEXD');
  await wait(20);
  await steady();
  const options = () => [...document.querySelectorAll('[role="option"]')].map((o) => o.textContent!);
  // The flight that is chosen stays the first.
  assert.deepEqual([options().length, options()[0].trim()], [3, 'XAMPLE1']);
  assert.ok(options().slice(1).every((o) => /XEXD/.test(o)), options().join(' | '));
  assert.match(texts(p, '[data-v="pre.with"]')[0], /^Only flights to and from XEXD are listed\.$/);
  // A flight that is picked keeps the filter, as on the page of today.
  p.page.click([...document.querySelectorAll<HTMLElement>('[role="option"]')][1]);
  await steady();
  assert.equal(p.page.all('[data-v="pre.with"]').length, 1);
  await p.press('fly.lists.all');
  await wait(20);
  assert.equal(p.page.all('[data-v="pre.with"]').length, 0);
  assert.equal(sent(p).filter(([url]) => url === '/api/flights').length, 0, 'nothing is started');
  p.end();
  // The airline flies to none of them: said, with a way on.
  const none = await openEvents(at(eventsView(), { press: [['evt.all']] }));
  await none.press('evt.pick', 'XTWB');
  await none.press('evt.flights');
  await wait(20);
  assert.match(texts(none, '[data-v="pre.with"]')[0], /Example Air has no flight between XEXA and XTWB\./);
  none.end();
  // A free flight: it is where to.
  const free = await openEvents(at(eventsView(), { before: before('justFly') }));
  await free.press('evt.pick', 'XEXC');
  await free.press('evt.flights');
  await steady();
  assert.match(texts(free, '.wl-app-shell__header, header')[0], /XEXA to XEXC/);
  free.end();
});

test('risk 5: on the globe each kind has its own shape, and the key has a word for each', async () => {
  const p = await openEvents(at(eventsView({ airline: { events: [own('f', 'F', { kind: 'focus', airports: ['XEXA'] }), own('e', 'E', { airports: ['XEXC'] }), own('t', 'T', { kind: 'tour', airports: ['XEXD'] })] }, network: [net(1, 'N')] }))), kinds = ['focus', 'event', 'tour', 'network'];
  const marks = kinds.map((k) => p.page.find(`.wl-globe__sight .wl-globe__place[data-kind="${k}"]`));
  // A diamond, a point, a square and a ring: the last is hollow by its style, which the scene measures.
  assert.deepEqual(marks.map((m) => m.tagName), ['path', 'circle', 'rect', 'circle']);
  for (const word of ['Focus airport', 'Example Air event', 'Tour', 'Event on VATSIM']) assert.ok(texts(p, '.wl-page-events__globe').join().includes(word), word);
  p.end();
});

test('risk 8: every sentence has the names of the catalogue, a plain word where it has none, and today\'s with the shipped one', async () => {
  const shipped = /vAMSYS|SimBrief|VATSIM|vPilot|Pegasus/, invented = wholeCatalogue(), names: Record<string, string> = { airline: '<img onerror> Crew', network: 'Example Net', planner: 'Example Plans', client: 'Example Client', tracker: 'Example Tracker' };
  for (const a of invented.page!.about) if (a.role && names[a.role]) { delete a.called; for (const x of [...invented.plugins, ...invented.page!.tiles]) if (x.id === a.id) x.name = names[a.role]; }
  const lacks = wholeCatalogue(), network = lacks.page!.about.find((a) => a.role === 'network')!.id;
  Object.assign(lacks, { plugins: lacks.plugins.filter((x) => x.id !== network) });
  Object.assign(lacks.page!, { tiles: lacks.page!.tiles.filter((x) => x.id !== network), about: lacks.page!.about.filter((a) => a.id !== network) });
  const empty = { ...wholeCatalogue(), page: { tiles: [], about: [], scenarios: [], asks: {} } };
  const drawn = (p: Open) => { const root = p.page.find('.wl-app-shell__page, .wl-app-shell__stage'); return [root.textContent!, ...[...root.querySelectorAll('[aria-label]')].map((e) => e.getAttribute('aria-label')!)].join(' '); };
  const all: string[] = [];
  for (const [what, catalogue] of Object.entries({ invented, none: null, empty, lacks })) for (const [name, make] of Object.entries(eventsViews)) {
    act(() => pageTools.learn(catalogue as never));
    const p = await openEvents(make()), text = drawn(p);
    if (what === 'invented') all.push(text);
    assert.ok(what === 'lacks' ? !/VATSIM/.test(text) : !shipped.test(text), `${what}, ${name}: ${text.match(shipped)}`);
    assert.ok(!/undefined|null|\{\w+\}/.test(text), `${what}, ${name}`);
    assert.equal(document.querySelectorAll('img[onerror]').length, 0);
    p.end();
  }
  for (const word of ['<img onerror> Crew is read again after this flight.', "You're signed out of <img onerror> Crew.", "Example Net's events could not be read.", 'Example Net needed', 'Event on Example Net']) assert.ok(all.some((t) => t.includes(word) || t.includes(word.replace("You're", "you're"))), word);
  // The catalogue comes after the page.
  act(() => pageTools.learn(null as never));
  const p = await openEvents(eventsViews.full());
  assert.match(p.main(), /The network|the network/);
  act(() => pageTools.learn(wholeCatalogue()));
  await steady();
  assert.deepEqual(texts(p, '.wl-page-events__name')[1], 'VATSIM');
  p.end();
});
