// Where to go: only the routes flown from the airport of From are listed, a press there never changes From, and a list
// without a row says why. By the requirements and the numbered risk of the task.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { airlineLists, before, beforeViews, type BeforeView } from '../../testing/beforeViews.ts';
import { close, document } from '../../testing/dom.ts';
import { tick } from '../../testing/line.ts';
import { openBefore as opened, write } from '../../testing/openBefore.ts';

after(close);
type Open = Awaited<ReturnType<typeof opened>>;
/** A test that fails leaves no page open: the run would never end. */
let left: (() => void) | null = null;
afterEach(() => left?.());
async function openBefore(view: BeforeView, more: Parameters<typeof opened>[1] = {}): Promise<Open> {
  const b = await opened(view, more), end = left = () => { if (left === end) left = null; b.end(); };
  return { ...b, end };
}
const TYPE = 'Type the airport, by its code, name or city.';
const own = { registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' };
const text = (at: string) => [...document.querySelectorAll(at)].map((e) => e.textContent!.trim()).join(' ');
const codes = (b: Open) => b.options().map((o) => o.querySelector('.wl-select-box__text')!.textContent);
const ideas = (b: Open) => b.page.all<HTMLElement>('.wl-where-to__idea');
const route = (from: string, to: string) => ({ from, to, times: 1, last: '2026-06-03', blockMinutes: 40 });
const steady = async () => { for (let i = 0; i < 4; i++) await tick(); };
const noTips = (view: BeforeView): BeforeView => { view.snapshot.look = { panelOpacity: 100, showTips: false, reduceMotion: false }; return view; };
/** The box of where to, opened: its rows, what stands over them, and what is said where there is none. */
async function toList(view: BeforeView) {
  const b = await openBefore({ ...view, open: 'fly.pick.to' }), said = { rows: codes(b), explain: text('.wl-select-box__explain'), state: text('.wl-select-box__state'), groups: text('.wl-select-box__group'), ideas: ideas(b).length };
  b.end();
  return said;
}
const NONE = { rows: [], explain: TYPE, state: '', groups: '', ideas: 0 };

test('the case of the owner: the only route flown ends where the pilot landed last, so To lists nothing and asks for the airport', async () => {
  for (const way of ['justFly', 'simbriefVatsim'] as const) {
    const view = () => before(way, null, { from: { icao: 'XEXA', source: 'lastFlight' }, flown: [route('XEXD', 'XEXA')] });
    assert.deepEqual(await toList(view()), NONE, way);
    // It is why nothing is listed, so "Show tips" does not take it away.
    assert.deepEqual(await toList(noTips(view())), NONE, way);
  }
});

test('with no route from here it is said once to type the airport, and a search that finds nothing says so', async () => {
  for (const way of ['justFly', 'simbriefVatsim'] as const) for (const tips of [true, false]) {
    const view = before(way, null, { flown: [route('XEXD', 'XEXA')] }), b = await openBefore({ ...(tips ? view : noTips(view)), open: 'fly.pick.to' }), panel = () => text('.wl-select-box__panel');
    assert.equal(panel().split('Type the airport').length, 2, way);
    write(document.querySelector<HTMLInputElement>('.wl-select-box__typed')!, 'QQQQ');
    await new Promise((ok) => setTimeout(ok, 250));
    await steady();
    const find = b.sent.find((x) => /airports/.test(x.url));
    if (find) await find.answer([]);
    await steady();
    assert.equal(text('.wl-select-box__state'), 'Nothing fits.', way);
    assert.equal(b.options().length, 0);
    b.end();
  }
});

test('nothing flown yet, and no From yet: nothing is listed, and it says to type the airport', async () => {
  assert.deepEqual(await toList(before('justFly', null, { flown: [] })), NONE);
  assert.deepEqual(await toList(before('justFly', null, { from: null })), NONE);
});

test('the routes from here are listed in one group, and another From has its own', async () => {
  const want = { rows: ['XEXB', 'XEXC'], explain: 'Where you flew before from XEXA, or any airport you type.', state: '', groups: '' };
  for (const way of ['justFly', 'simbriefVatsim'] as const) {
    const { ideas: shown, ...said } = await toList(before(way));
    assert.deepEqual([said, shown], [want, 2], way);
  }
  const b = await openBefore(before('justFly'));
  await b.take('fly.pick.from', 'XEXD');
  assert.equal(ideas(b).length, 1);
  b.page.click(b.boxOf('fly.pick.to'));
  await tick();
  assert.deepEqual([codes(b), text('.wl-select-box__explain')], [['XEXA'], 'Where you flew before from XEXD, or any airport you type.']);
  b.end();
});

test('S0.1-R1: every row of To and every idea, pressed, leaves From as it was, also a From the pilot chose', async () => {
  for (const way of ['justFly', 'simbriefOffline'] as const) for (const from of ['XEXA', 'XEXD']) {
    const flown = [route('XEXA', 'XEXB'), route('XEXA', 'XEXC'), route('XEXD', 'XEXA'), route('XEXD', 'XEXC'), route('XEXB', 'XEXD')], open = async () => {
      const b = await openBefore(before(way, own, { flown }));
      if (from !== 'XEXA') await b.take('fly.pick.from', from);
      return b;
    };
    const look = await open(), few = ideas(look).length;
    look.page.click(look.boxOf('fly.pick.to'));
    await tick();
    const rows = codes(look);
    look.end();
    assert.deepEqual([rows.length, few], [2, 2], `${way} ${from}`);
    const presses: [string, (b: Open) => unknown][] = [...rows.map((row): [string, (b: Open) => unknown] => [row!, (b) => b.take('fly.pick.to', row!)]), ...rows.map((row, i): [string, (b: Open) => unknown] => [row!, (b) => b.page.click(ideas(b)[i])])];
    for (const [to, press] of presses) {
      const b = await open();
      await press(b);
      await steady();
      assert.deepEqual([b.value('fly.pick.from'), b.value('fly.pick.to')], [from, to], `${way} ${from} ${to}`);
      const said = b.page.find('.wl-page-before__under').textContent!;
      assert.match(said, from === 'XEXA' ? /XEXA is from the flight you cancelled/ : /XEXD (is|and \w+ are) typed by you/, 'nor who gave it');
      b.page.click(b.of('fly.dispatch'));
      await tick();
      assert.deepEqual([b.starts()[0].from, b.starts()[0].to], [from, to]);
      b.end();
    }
  }
});

test('a From the pilot picks lists its own routes, in the order the core offers them, and From names each airport once', async () => {
  const flown = [...['XEXB', 'XEXC'].map((to) => route('XEXA', to)), route('XEXD', 'XEXC'), route('XEXE', 'XEXA'), route('XEXD', 'XEXB')], b = await openBefore(before('justFly', null, { flown }));
  b.page.click(b.boxOf('fly.pick.from'));
  await tick();
  assert.deepEqual(codes(b), ['XEXA', 'XEXD', 'XEXE']);
  b.end();
  const next = await openBefore(before('justFly', null, { flown }));
  await next.take('fly.pick.from', 'XEXD');
  next.page.click(next.boxOf('fly.pick.to'));
  await tick();
  assert.deepEqual(codes(next), ['XEXC', 'XEXB']);
  next.end();
});

/** The airline's flights, opened, where none is listed. The report of the last flight stands in front, so the boxes are there while a list may still come. */
async function flightsSay(lists: Parameters<typeof airlineLists>[0], lost = false) {
  const view: BeforeView = { ...beforeViews.unsent(), lists: airlineLists({ flights: [], fleet: null, ...lists }), open: 'fly.lists.aircraft' };
  view.snapshot.offer!.kept = undefined;
  const b = await openBefore(view, { lost }), said = { rows: b.options().length, says: text('.wl-select-box__state > [role="status"]') || text('.wl-select-box__state') };
  b.end();
  assert.equal(said.rows, 0);
  return said.says;
}
test('the airline has no flight from here: the box says so', async () => {
  assert.match(await flightsSay({}), /^Example Air lists no flight from here\./);
});

test('the list of the airline could not be read: the page says that, why, and never that there is no flight', async () => {
  const unread = { readAt: null, from: null };
  // No list comes by itself: the pilot picks the flight in the airline's window, so there is no box, and the line that says how says why.
  for (const [lists, says] of [
    [{ at: 'noAnswer' }, "vAMSYS didn't answer."], [{ at: 'unreadable' }, "wayPoint doesn't know this page of vAMSYS."], [{ at: 'noWindow' }, "wayPoint can't open its own window on this PC."],
    [{ at: 'notInUse', off: 'Its plugin does not work.' }, 'Its plugin does not work.'], [{ at: 'limited', limit: 'Ask again at 10:05Z.', limitSeconds: 600 }, 'Ask again at 10:05Z.'],
  ] as const) {
    const view: BeforeView = { ...beforeViews.unsent(), lists: airlineLists({ flights: [], fleet: null, ...unread, ...lists }) };
    view.snapshot.offer!.kept = undefined;
    const b = await openBefore(view), said = text('.wl-page-before__under');
    assert.ok(said.includes(says), `${lists.at}: ${said}`);
    assert.ok(!/no flight/i.test(said), lists.at);
    assert.equal(b.page.all('.wl-select-box[data-press="fly.lists.aircraft"]').length, 0, lists.at);
    b.end();
  }
  for (const [lists, says] of [
    [{ at: 'signedOut' }, 'They come once you are signed in.'],
    [{ at: 'robotCheck' }, 'They come after your answer in vAMSYS.'], [{ at: 'chooseAirline' }, 'They come after your answer in vAMSYS.'], [{ at: 'none' }, 'Not read yet.'],
  ] as const) assert.equal(await flightsSay({ ...unread, ...lists }), says, lists.at);
});

test('wayPoint stopped answering while the list was read: the box says that nobody can tell', async () => {
  assert.equal(await flightsSay({ at: 'reading', readAt: null, from: null }, true), "Can't tell: wayPoint isn't answering.");
});
