// What today's pages do with events and the new pages had lost: which of the airline's flights come first, the marks at the flights and at
// the routes flown before, and what an event asks while Dispatch runs. By the numbered risks of the task.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { EventsView } from '../../events.ts';
import type { Snapshot } from '../../state.ts';
import { before, beforeViews, FIRST, manyEvents, type BeforeView } from '../../testing/beforeViews.ts';
import { act, close, document, media } from '../../testing/dom.ts';
import { eventsView, own, net } from '../../testing/eventsViews.ts';
import { openLine, tick } from '../../testing/line.ts';
import { openBefore } from '../../testing/openBefore.ts';
import { load } from '../../testing/snapshots.ts';

type Open = { page: { all: (at: string) => Element[] }; end: () => void };
const left = new Set<() => void>();
after(close);
afterEach(() => { for (const end of left) end(); left.clear(); media.phone = false; });
const kept = <P extends Open>(p: P): P => { left.add(p.end); return p; };
const said = (e: Element) => e.textContent!.trim().replace(/\s+/g, ' ');
const texts = (at: string) => [...document.querySelectorAll(at)].map(said);

const flights = async (more: Partial<BeforeView> = {}) => kept(await openBefore({ ...beforeViews.flights(), first: undefined, ...more }));
const rows = () => [...document.querySelectorAll('[role="option"]')].map((o) => ({ call: said(o.querySelector('.wl-select-box__text')!), marks: [...o.querySelectorAll('.wl-select-box__mark')].map(said) }));
const calls = () => rows().map((r) => r.call);
const ways = () => [...document.querySelectorAll<HTMLButtonElement>('.wl-select-box__way')], on = () => ways().filter((b) => b.getAttribute('aria-pressed') === 'true').map(said);
const press = async (text: string) => { const at = ways().find((b) => said(b) === text); assert.ok(at, `${text}: ${ways().map(said)}`); act(() => at.click()); await tick(); };
const ALL = ['XAMPLE1', 'XAMPLE3', 'XAMPLE5', 'XAMPLE7'];

test('risk 2: each of the four puts its flights first, says so, hides none, and goes off when it is pressed again', async () => {
  const p = await flights();
  assert.deepEqual(ways().map(said), Object.values(FIRST));
  assert.deepEqual([calls(), on(), texts('.wl-select-box__group')], [ALL, [], ['Within an hour', 'Today', 'Other days']]);
  for (const [text, first, others] of [['Events now', ['XAMPLE3'], ['Within an hour', 'Today', 'Other days']], ['Focus', ['XAMPLE1'], ['Today', 'Other days']], ['Events', ['XAMPLE5', 'XAMPLE7'], ['Within an hour', 'Today']]] as const) {
    await press(text);
    assert.deepEqual([calls(), on(), texts('.wl-select-box__group')], [[...first, ...ALL.filter((c) => !(first as readonly string[]).includes(c))], [text], [text, ...others]], text);
    // Closed and opened again, it is still said.
    p.page.click(document.querySelector('.wl-popover__close, .wl-bottom-sheet__close') ?? document.body);
    act(() => { document.dispatchEvent(new (document.defaultView!.KeyboardEvent)('keydown', { key: 'Escape', bubbles: true })); });
    await tick();
    if (!ways().length) { p.page.click(p.boxOf('fly.lists.aircraft')); await tick(); }
    assert.deepEqual(on(), [text]);
    await press(text);
    assert.deepEqual([calls(), on()], [ALL, []], text);
  }
  // No flight has both: that is said, and all stand as they did.
  await press('Event + focus');
  assert.deepEqual([calls(), on(), texts('.wl-select-box__group')], [ALL, ['Event + focus'], ['None fits, so all flights']]);
  assert.deepEqual(p.sent.filter((x) => !/sessions|lists|airline\/read/.test(x.url)).map((x) => x.url), [], 'nothing is asked for it');
});

test('risk 2: the four stand there only when there is such an event, and none that is not there is on', async () => {
  const none = await flights({ events: undefined });
  assert.equal(document.querySelectorAll('.wl-select-box__first').length, 0);
  none.end();
  const view = manyEvents();
  view.airline.events.length = 1;
  view.network = [];
  await flights({ events: view });
  assert.deepEqual(ways().map(said), ['Focus']);
  await press('Focus');
  assert.deepEqual(calls()[0], 'XAMPLE1');
});

test('the airport of the events page stands with them, and pressed again every flight is listed', async () => {
  const { eventsViews } = await import('../../testing/eventsViews.ts'), { openEvents, steady, wait } = await import('../../testing/openEvents.ts');
  const p = kept(await openEvents(eventsViews.full()));
  await p.press('evt.pick', 'XEXD');
  await p.press('evt.flights', 'Flights to XEXD');
  await wait(20);
  await steady();
  assert.deepEqual(on(), ['Only XEXD']);
  assert.equal(ways().find((b) => said(b) === 'Only XEXD')!.getAttribute('aria-label'), 'To and from XEXD. Show all');
  await press('Only XEXD');
  assert.deepEqual([on(), ways().some((b) => /XEXD/.test(said(b))), calls().length], [[], false, 4]);
  assert.equal(p.page.all('[data-v="pre.with"]').length, 0);
});

test('a row says what its event is, its name and its period, to the eye and in the name of the row', async () => {
  await flights();
  assert.deepEqual(rows().map((r) => r.marks), [['Focus +50, Example Focus Week, 8 Jun to 14 Jun'], ['VATSIM event, Example Evening, 09:00 to 12:00Z'], ['Tour, Example Summer Tour, 8 Jun to 31 Jul'], ['Tour, Example Summer Tour, 8 Jun to 31 Jul']]);
  for (const mark of document.querySelectorAll('.wl-select-box__mark')) assert.ok(!mark.closest('[aria-hidden], [title]') && !mark.closest('[role="option"]')!.hasAttribute('aria-label'), 'it is no hover, and it is read out with the row');
});

test('the routes flown before have the same marks in the list of To', async () => {
  const view = { ...beforeViews.own(), events: manyEvents(), open: 'fly.pick.to' };
  kept(await openBefore(view));
  assert.deepEqual(rows(), [{ call: 'XEXB', marks: ['Focus +50, Example Focus Week, 8 Jun to 14 Jun'] }, { call: 'XEXC', marks: ['VATSIM event, Example Evening, 09:00 to 12:00Z'] }]);
});

test('risk 3: an event that is over by now marks no flight, no route and no way to list them; one to come has its period', async () => {
  const over = eventsView({ network: [net(1, 'Over', { start: '2026-06-10T07:00:00Z', end: '2026-06-10T09:49:00Z' })], airline: { events: [own('o', 'Over too', { airports: ['XEXB', 'XEXC'], start: '2026-06-01T00:00:00Z', end: '2026-06-10T09:49:00Z' })] } });
  // Its time by the list is before the end of the event, and that has passed.
  const early = beforeViews.flights();
  early.lists!.flights[0] = { ...early.lists!.flights[0], scheduledAt: '2026-06-10T09:30:00Z' };
  const p = await flights({ events: over, lists: early.lists });
  assert.deepEqual([ways().length, rows().flatMap((r) => r.marks)], [0, []]);
  p.end();
  const own2 = kept(await openBefore({ ...before('simbriefVatsim', { to: 'XEXB' }), events: over, open: 'fly.pick.to' }));
  assert.deepEqual(rows().flatMap((r) => r.marks), []);
  own2.end();
  await flights({ events: eventsView({ network: [], airline: { events: [own('s', 'Soon', { airports: ['XEXD'], start: '2026-06-10T09:55:00Z', end: '2026-06-10T14:00:00Z' })] } }) });
  // By the time it would be booked for, ten minutes from now, whatever hour the list has.
  assert.deepEqual(rows().map((r) => r.marks), [[], [], ['Event, Soon, 09:55 to 14:00Z'], ['Event, Soon, 09:55 to 14:00Z']]);
  assert.ok(!/on now/.test(document.body.textContent!));
});

const HERE = { start: '2026-01-01T00:00:00Z', end: '2026-12-31T00:00:00Z' };
/** A flight while Dispatch runs, with events held against its own airports and its own clock. */
async function running(name: string, make: (from: string, to: string) => Partial<Omit<EventsView, 'airline'>> & { airline?: Partial<EventsView['airline']> }, change: (s: Snapshot) => void = () => {}) {
  const s = load(name);
  change(s);
  const { from, to } = s.flight!.start! as { from: string; to: string };
  let reads = 0;
  const p = kept(await openLine(s, { lists: { view: () => new Promise(() => {}), profiles: () => new Promise(() => {}), events: async () => { reads++; return eventsView({ now: s.now, network: [], ...make(from, to) }); } } }));
  await tick();
  return { ...p, from, to, reads: () => reads };
}
const notes = () => texts('.wl-app-shell__notes p');
const bonus = (to: string, more = {}) => own('b', 'Example Bonus Field', { kind: 'focus', points: 50, vatsimRequired: true, airports: [to], ...HERE, ...more });

test('while Dispatch runs the event says its points, its period, its page, and that it counts only on the network', async () => {
  media.phone = true;
  const offline = await running('vamsys-book-offline', (_, to) => ({ airline: { events: [bonus(to)] } }));
  // The booking has a press at its small step: there is room for what is against this flight.
  assert.deepEqual(notes(), ['Counts for Example Bonus Field only on VATSIM']);
  assert.ok(document.querySelector('.wl-app-shell__notes')!.closest('.wl-app-shell__foot'), 'under the line, so no press and no stop moves');
  offline.end();
  // In a wide window the foot has the name and the period, so here is what the foot does not say.
  media.phone = false;
  const wide = await running('vamsys-book-offline', (from) => ({ airline: { events: [bonus(from)] } }));
  assert.deepEqual(texts('.wl-event-line__name'), ['Example Bonus Field']);
  assert.deepEqual(notes(), [`Focus airport at ${wide.from}, +50 points, VATSIM required, 1 Jan to 31 Dec Open its page`, 'Counts for Example Bonus Field only on VATSIM']);
  assert.deepEqual(texts('.wl-event-line__else'), [', 1 Jan to 31 Dec']);
  wide.end();
  // Before there is a plan nobody knows when the flight lands, and the foot has no event there: the whole of it stands here.
  const unplanned = await running('vamsys-book-offline', (_, to) => ({ airline: { events: [bonus(to)] } }));
  assert.equal(texts('.wl-event-line__name').length, 0);
  assert.match(notes()[0], /^Focus airport, Example Bonus Field, \+50 points, VATSIM required, 1 Jan to 31 Dec/);
  unplanned.end();
  // Online it counts, and the network's own events are told as well.
  media.phone = true;
  const online = await running('vatsim-file-working', (_, to) => ({ airline: { events: [bonus(to)] }, network: [net(3, 'Example Evening', { airports: [to], start: '2026-01-01T00:00:00Z', end: '2026-12-31T00:00:00Z' })] }));
  assert.ok(notes().some((n) => n.startsWith(`Event at ${online.to}, Example Evening, `)), notes().join(' | '));
  assert.ok(notes().includes('Focus airport, Example Bonus Field, +50 points, VATSIM required, 1 Jan to 31 Dec Open its page'));
  assert.ok(!/only on/.test(notes().join()));
  assert.ok(!/ATC online/.test(notes().join()), 'who is online stands elsewhere');
});

test('risk 1: names of events are text in the list, in To and while Dispatch runs, and only an address of the web is a link', async () => {
  const bad = '<img src=x onerror=alert(1)> $& · 1', view = manyEvents();
  view.airline.events[0].name = bad;
  view.network[0].name = bad;
  const list = await flights({ events: view });
  assert.ok(rows()[0].marks[0].startsWith('Focus +50, <img src=x onerror=alert(1)> $&, 1'));
  assert.equal(document.querySelectorAll('img[src="x"], [onerror]').length, 0);
  list.end();
  for (const phone of [false, true]) {
    media.phone = phone;
    for (const [link, links] of [['javascript:alert(1)', 0], ['data:text/html,x', 0], ['http://example.test/e', 1], ['https://example.test/e', 1]] as const) {
      const p = await running('vatsim-file-working', (_, to) => ({ airline: { events: [bonus(to, { name: bad, link })] } })), all = [...document.querySelectorAll<HTMLAnchorElement>('.wl-app-shell__notes a')];
      assert.deepEqual(all.map((a) => [a.getAttribute('href'), a.target, a.rel]), links ? [[link, '_blank', 'noopener noreferrer']] : [], link);
      assert.equal(document.querySelectorAll('img[src="x"], [onerror]').length, 0);
      assert.equal(notes().length, 1);
      p.end();
    }
  }
});

test('risk 3: an event that is over, or not on when the flight leaves, is not told; the sim\'s clock is not asked', async () => {
  media.phone = true;
  const s = load('vatsim-file-working'), day = 86_400_000, at = (ms: number) => new Date(Date.parse(s.now) + ms).toISOString();
  for (const [what, more] of [['over', { start: at(-day), end: at(-60_000) }], ['later', { start: at(5 * day), end: at(6 * day) }]] as const) {
    const p = await running('vatsim-file-working', (_, to) => ({ airline: { events: [bonus(to, more)] } }), (x) => { (x as unknown as { simTime: unknown }).simTime = { zulu: more.start, local: more.start }; });
    assert.deepEqual(notes(), [], what);
    p.end();
  }
  // One that ends between a departure that was planned for earlier and now is over too.
  const late = await running('vatsim-file-working', (_, to) => ({ airline: { events: [bonus(to, { start: at(-day), end: at(-60_000) })] } }), (x) => { x.flight!.values!.departureTime = { ...x.flight!.values!.departureTime!, value: at(-3_600_000) }; });
  assert.deepEqual(notes(), []);
  late.end();
});

test('risk 4: the lines ask for nothing more than the foot does, read nothing of the airline, and go once Dispatch is through', async () => {
  const p = await running('vatsim-file-working', (_, to) => ({ airline: { events: [bonus(to)] } }));
  assert.ok(notes().length > 0);
  assert.equal(p.reads(), 1, 'one look at what wayPoint holds, for the foot and the lines');
  assert.deepEqual(p.sent, []);
  p.end();
  for (const name of ['vatsim-cruise', 'vatsim-taxi-in']) {
    const later = await running(name, (_, to) => ({ airline: { events: [bonus(to)] } }));
    assert.deepEqual(notes(), [], name);
    assert.deepEqual(later.sent, [], name);
    later.end();
  }
});

test('on a phone a press at a small step has the room, and the lines are back once the pilot has done it', async () => {
  const { dispatchViews } = await import('../../testing/dispatchViews.ts'), asked = dispatchViews.file()[0], to = asked.flight!.start!.to!;
  const events = async () => eventsView({ now: asked.now, network: [], airline: { events: [bonus(to)] } });
  const opens = async (s: Snapshot) => { const p = kept(await openLine(s, { lists: { view: () => new Promise(() => {}), profiles: () => new Promise(() => {}), events } })); await tick(); return p; };
  for (const [phone, turn, work] of [[true, 0, 1], [false, 1, 1]] as const) {
    media.phone = phone;
    const one = await opens(asked);
    assert.equal(notes().length, turn);
    one.end();
    const two = await opens(dispatchViews.fill()[0]);
    assert.equal(notes().length, work);
    two.end();
  }
});
