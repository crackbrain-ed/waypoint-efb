// The page before a flight, whole, by the numbered risks of its task. What a press sends is held against the page of today.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import { cleaned, checks } from '../../stage/form.ts';
import { airlineLists, before, beforeViews, manyEvents, quiet, switchedOff, type BeforeView } from '../../testing/beforeViews.ts';
import { openBefore, write } from '../../testing/openBefore.ts';
import { act, close, document, media, pageTools, window } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { debriefViews } from '../../testing/debriefViews.ts';
import { openLine, tick } from '../../testing/line.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { flyLines } from '../../tips.ts';

after(close);
afterEach(() => act(() => pageTools.learn(wholeCatalogue())));

const row = { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' };
const booked = { to: 'XEXB', row, registration: 'XX-AAA' }, own = { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' };
const ways = ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly'] as const;
const whole = (way: (typeof ways)[number]): BeforeView => before(way, way.startsWith('vamsys') ? booked : way === 'justFly' ? { to: 'XEXB' } : own);
type Open = Awaited<ReturnType<typeof openBefore>>;
const dispatch = (b: Open) => b.page.all<HTMLButtonElement>('[data-press="fly.dispatch"], [data-press="fly.missing"]')[0];
const net = (b: Open) => b.page.all('[data-v="pre.net"] [aria-checked="true"], [data-v="pre.net"] :checked, [data-v="pre.net"] [aria-pressed="true"]').map((e) => (e.closest('label') ?? e).textContent!.trim());

/** What the page before the new one posted for the same draft: read from it while it was there. */
const twin = { from: 'XEXA', to: 'XEXB', registration: 'XX-AAA' }, planned = { ...twin, aircraftType: 'XTWN', departureTime: '10:30', callsign: 'XAMPLE1' };
const booking = { ...twin, row: { callsign: 'XAMPLE1', departs: '10:03' }, soon: true };
const posted: Record<string, object> = {
  vamsysVatsim: { scenario: 'vamsysVatsim', ...booking, asks: true }, vamsysOffline: { scenario: 'vamsysOffline', ...booking, asks: true },
  simbriefVatsim: { scenario: 'simbriefVatsim', ...planned, keepProfile: true }, simbriefOffline: { scenario: 'simbriefOffline', ...planned, keepProfile: true },
  justFly: { scenario: 'justFly', from: 'XEXA', to: 'XEXB' },
  'a plan already made': { scenario: 'simbriefVatsim', ...planned, departureTime: '10:15', planId: 'p1' },
  'a typed aircraft': { scenario: 'simbriefVatsim', ...planned, registration: 'XX-ABC', aircraftType: 'XJET', keepProfile: true },
};

test('risk 5: Dispatch posts what the page before posted, field by field, once, for every way to fly', async () => {
  const typed = () => before('simbriefVatsim', { ...own, registration: 'XX-ABC', aircraftType: 'XJET' });
  const all: Record<string, () => BeforeView> = { ...Object.fromEntries(ways.map((w) => [w, () => whole(w)])), 'a plan already made': beforeViews.plan, 'a typed aircraft': typed };
  for (const [name, view] of Object.entries(all)) {
    const b = await openBefore(view());
    assert.equal(b.said().startsWith('Ready.') || name === 'justFly', true, `${name}: ${b.said()}`);
    b.page.click(dispatch(b));
    b.page.click(dispatch(b));
    await tick();
    assert.deepEqual(b.starts(), [posted[name]], name);
    b.end();
  }
});

test('the head of the form never says the type that is only remembered, and leaves no gap or comma for it, wide and on a phone', async () => {
  const views: Record<string, [BeforeView, string[], string?]> = {
    'a free flight with a remembered type and no From': [before('simbriefOffline', { ...own, from: '', to: null, callsign: null }, { from: null }), [], 'Free flight'],
    'my own route': [whole('simbriefVatsim'), ['XAMPLE1', 'XEXA to XEXB']], 'an airline': [whole('vamsysVatsim'), ['XAMPLE1', 'XEXA to XEXB', 'Example Air']],
  };
  for (const phone of [false, true]) for (const [name, [view, says, way]] of Object.entries(views)) {
    media.phone = phone;
    const b = await openBefore(view);
    try {
      if (way) { await b.take('fly.pick.way', way); assert.deepEqual([b.value('fly.pick.from'), b.page.all('[data-press="fly.pick.craft"], [data-press="fly.pick.type"]').length], ['Choose', 0]); }
      assert.deepEqual(b.page.all('.wl-header :is([data-v="head.callsign"], [data-v="head.route"], [data-v="head.meta"])').map((e) => e.textContent), says, `${name}, phone ${phone}`);
    } finally { b.end(); media.phone = false; }
  }
});

test('risk 2: the network that is shown is the one that is sent, for all five ways, and also after a press on the other', async () => {
  for (const way of ways) {
    const b = await openBefore(whole(way)), online = way.endsWith('Vatsim');
    if (way === 'justFly') assert.equal(b.page.all('[data-v="pre.net"]').length, 0);
    else assert.deepEqual(net(b), [online ? 'VATSIM' : 'Offline'], way);
    b.page.click(dispatch(b));
    await tick();
    assert.equal(b.starts()[0].scenario, way);
    b.end();
    if (way === 'justFly') continue;
    const other = await openBefore(whole(way));
    other.page.click(other.page.all<HTMLElement>('[data-v="pre.net"] [role="radio"], [data-v="pre.net"] button, [data-v="pre.net"] input').find((e) => ((e.closest('label') ?? e).textContent ?? '').includes(online ? 'Offline' : 'VATSIM'))!);
    await tick();
    assert.deepEqual(net(other), [online ? 'Offline' : 'VATSIM']);
    other.page.click(dispatch(other));
    await tick();
    assert.equal(other.starts()[0].scenario, online ? way.replace('Vatsim', 'Offline') : way.replace('Offline', 'Vatsim'));
    other.end();
  }
});

test('risk 2: nobody chose and nobody flew yet: wayPoint sets no network', async () => {
  const view = before('vamsysVatsim');
  view.snapshot.setup.featured = null as never;
  const b = await openBefore(view);
  assert.deepEqual(net(b), ['Offline']);
  await b.take('fly.pick.way', 'My own route');
  assert.deepEqual(net(b), ['Offline']);
  b.end();
});

test('risk 1: for a flight of the airline only its listed flights can be taken; an airport without one gets the sentence and no Dispatch', async () => {
  const b = await openBefore({ ...beforeViews.flights(), first: undefined });
  assert.deepEqual(b.options().map((o) => o.querySelector('.wl-select-box__text')!.textContent), airlineLists().flights.map((f) => f.callsign));
  b.end();
  const none = await openBefore(beforeViews.noFlight());
  assert.match(none.said(), /Example Air has no flight from XEXA to XEXE\..*Take one of these, or fly it with SimBrief\./);
  assert.equal(dispatch(none), undefined);
  none.page.click(none.of('fly.ownRoute'));
  await tick();
  assert.deepEqual([none.value('fly.pick.from'), none.value('fly.pick.to'), none.starts().length], ['XEXA', 'XEXE', 0]);
  none.end();
  // One flight there is taken; of several the pilot chooses.
  const one = await openBefore({ ...beforeViews.first(), where: 'XEXB' });
  assert.equal(one.value('fly.lists.aircraft'), 'XAMPLE1');
  one.end();
  const two = await openBefore({ ...beforeViews.first(), where: 'XEXD' });
  assert.equal(two.value('fly.lists.aircraft'), 'Choose');
  assert.deepEqual(two.options().slice(0, 2).map((o) => o.querySelector('.wl-select-box__text')!.textContent), ['XAMPLE5', 'XAMPLE7']);
  two.end();
});

test('risk 1: an aircraft that someone has booked can not be taken', async () => {
  const b = await openBefore(beforeViews.craft()), held = b.options().at(-1)!, was = b.value('fly.pick.craft'), groups = [...document.querySelectorAll('.wl-select-box__group')].map((g) => g.textContent);
  assert.match(held.textContent!, /XX-AAB/);
  assert.deepEqual([groups.at(-1), /booked/.test(held.textContent!)], ['Booked by another pilot', false]);
  assert.equal(held.getAttribute('aria-disabled'), 'true');
  b.page.click(held);
  await tick();
  assert.equal(b.value('fly.pick.craft'), was);
  b.end();
});

test('the flights that are open stay as they are while an hour goes by, and opened again they are sorted anew', async () => {
  const view = beforeViews.hour(), b = await openBefore(view), rows = () => b.options().map((o) => o.textContent), was = rows(), box = b.boxOf('fly.lists.aircraft');
  act(() => b.page.update({ ...view.snapshot, now: '2026-06-10T10:50:00Z' }));
  await tick();
  assert.deepEqual(rows(), was);
  act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  await tick();
  assert.equal(rows().length, 0);
  b.page.click(box);
  await tick();
  assert.match(rows()[0]!, /^XAMPLE9.*5 min ago/);
  b.end();
});

test('a reading that comes by itself waits until the flights are opened again; after the press that reads them again its flights come', async () => {
  const view = beforeViews.hour(), b = await openBefore(view), calls = () => b.options().map((o) => o.querySelector('.wl-select-box__text')!.textContent), was = calls();
  const told = async (version: string, more: object) => { Object.assign(view.lists!, { version, ...more }); act(() => b.page.update({ ...view.snapshot, lists: { version, at: view.lists!.at } } as never)); for (let i = 0; i < 4; i++) await tick(); };
  const more = (callsign: string) => [...view.lists!.flights, { ...view.lists!.flights[0], callsign, departs: '09:52', scheduledAt: '2026-06-10T09:52:00Z' }];
  const again = async () => { b.page.click([...document.querySelectorAll<HTMLElement>('[role="dialog"] [data-press="fly.lists.read"], .wl-select-box__read [data-press="fly.lists.read"]')][0]); await tick(); };
  await told('v2', { readAt: '2026-06-10T09:50:10Z', flights: more('XSELF') });
  assert.deepEqual(calls(), was);
  await again();
  await told('v3', { at: 'reading' });
  assert.deepEqual(calls(), was, 'it still reads');
  await told('v4', { at: 'ready', readAt: '2026-06-10T09:50:40Z', flights: more('XASKED') });
  assert.deepEqual(calls().slice(0, 2), ['XSELF', 'XASKED']);
  // One press takes one reading; one that brought nothing takes none that comes later.
  const now = calls();
  await told('v5', { readAt: '2026-06-10T09:51:00Z', flights: more('XLATER') });
  assert.deepEqual(calls(), now);
  await again();
  await told('v6', { at: 'reading' });
  await told('v7', { at: 'noAnswer' });
  await told('v8', { at: 'ready', readAt: '2026-06-10T09:52:00Z' });
  assert.deepEqual(calls(), now);
  b.end();
});

test('risk 3: of what is typed for where to only four letters are taken, and nothing is asked for less', async () => {
  const b = await openBefore(before('simbriefOffline')), field = b.of('fly.pick.where') as HTMLInputElement, was = b.asked().length;
  for (const text of ['../../x', '<img onerror=alert(1)>', '12 34', 'XE?']) { write(field, text); write(field, ''); }
  write(field, 'X/E');
  await tick();
  assert.equal(b.asked().length, was);
  assert.equal(b.page.all('[data-press="fly.pick.where"]').length > 0, true, 'nothing is chosen yet');
  write(field, 'xexb');
  await tick();
  assert.equal(b.value('fly.pick.to'), 'XEXB');
  b.end();
});

test('risk 3: a typed registration, time and callsign are held to their letters', () => {
  assert.deepEqual([checks.registration('XX-AAA'), checks.time('1040'), checks.call('XAMPLE1')], [null, null, null]);
  assert.equal(cleaned.time('1040'), '10:40');
  for (const [what, bad] of [['registration', '<b>'], ['registration', 'X'], ['time', '25:00'], ['time', 'x'], ['call', 'X'], ['call', 'XAMPLE12'], ['call', '<b>']] as const) assert.notEqual(checks[what](bad), null, `${what} ${bad}`);
});

test('risk 4: each needed field left out in turn names the field, sends nothing, and the quiet Dispatch opens its box', async () => {
  const noType = before('simbriefVatsim', { ...own, registration: 'XX-ABC', aircraftType: null });
  const cases: [string, BeforeView, string, string | null][] = [
    ['the flight', before('vamsysVatsim'), 'Hi Captain, where do you want to go today?', null], ['the aircraft of the airline', before('vamsysVatsim', { ...booked, registration: null }), 'Which aircraft?', 'fly.pick.craft'],
    ['from', before('simbriefVatsim', { ...own, from: '' }, { from: null }), 'Where from?', 'fly.pick.from'], ['to', before('simbriefVatsim', { ...own, to: null }), 'Hi Captain, where do you want to go today?', null],
    ['the aircraft', before('simbriefVatsim', { ...own, registration: null, aircraftType: null }), 'Which aircraft?', 'fly.pick.craft'], ['the type', noType, 'Which type is XX-ABC for SimBrief?', 'fly.pick.type'],
    ['the callsign online', before('simbriefVatsim', { ...own, callsign: null }), 'VATSIM needs a callsign.', 'fly.pick.call'], ['from of a free flight', before('justFly', { from: '' }, { from: null }), 'Where from?', 'fly.pick.from'],
    ['two that are the same', before('simbriefVatsim', { ...own, to: 'XEXA' }), 'From and To are the same airport. SimBrief needs two.', 'fly.pick.to'],
  ];
  for (const [name, view, says, press] of cases) {
    const b = await openBefore(view), go = dispatch(b);
    assert.ok(b.said().includes(says), `${name}: ${b.said()}`);
    assert.deepEqual(b.page.all<HTMLElement>('.wl-select-box[data-need="true"]').map((e) => e.dataset.press), press ? [press] : [], name);
    // While the greeting asks where to, the large field is the one place that is lit.
    if (!press) assert.equal(b.page.all('.wl-where-to').length, 1, name);
    if (go) {
      assert.equal(go.dataset.press, 'fly.missing', name);
      b.page.click(go);
      await tick();
      assert.equal(b.boxOf(press!).getAttribute('aria-expanded'), 'true', name);
    }
    assert.equal(b.starts().length, 0, name);
    b.end();
  }
});

test('offline no callsign is asked for', async () => {
  const b = await openBefore(before('simbriefOffline', { ...own, callsign: null }));
  assert.match(b.said(), /Ready\./);
  assert.equal(b.value('fly.pick.call'), 'Not needed');
  b.end();
});

test('risk 7: Dispatch comes before the boxes on a wide page and is never inside what closes', async () => {
  // Where it stands on the screen is held by the gallery's scene at 1024 x 768 and 390 (ui/gallery/scenes/before.tsx, check).
  const b = await openBefore(whole('simbriefVatsim'));
  assert.ok(dispatch(b).closest('.wl-app-shell__side'));
  assert.equal(b.page.all('.wl-select-box').length, 7);
  b.end();
});

test('risk 8: the name is only text, and a device is not told it', async () => {
  const view = beforeViews.first();
  view.setup.callMe = '<b>x</b>';
  const b = await openBefore(view);
  assert.match(b.said(), /^Hi <b>x<\/b>, where/);
  assert.equal(b.page.all('.wl-greeting b').length, 0);
  b.end();
  const long = beforeViews.first();
  long.setup.callMe = 'x'.repeat(40);
  const l = await openBefore(long);
  assert.ok(l.said().startsWith(`Hi ${'x'.repeat(20)}, where`));
  l.end();
  const phone = await openBefore({ ...beforeViews.first(), device: true });
  assert.equal(phone.said().trim(), `Hi, where do you want to go today? ${flyLines.airline}`);
  assert.equal(phone.page.all('*').some((e) => e.textContent!.includes('Captain')), false);
  phone.end();
});

test('risk 9: what is off is not offered, a flight that needs it says so with the press to Plugins, and there is no Dispatch', async () => {
  for (const [id, way, says] of [['vamsys', 'vamsysVatsim', 'This flight needs vAMSYS, which is off.'], ['simbrief', 'simbriefVatsim', 'This flight needs SimBrief, which is off.'], ['vatsim', 'simbriefVatsim', 'This flight needs VATSIM, which is off.']] as const) {
    const view = switchedOff(whole(way), [id]);
    if (id === 'simbrief') view.snapshot.needs!.vamsysVatsim = view.snapshot.needs!.vamsysOffline = [];
    const b = await openBefore(view);
    assert.ok(b.said().includes(says), b.said());
    assert.equal(dispatch(b), undefined, id);
    assert.equal(b.of('plg.toPlugins').textContent, 'Go to Plugins');
    if (id === 'vatsim') assert.equal(b.page.all('[data-v="pre.net"] [aria-disabled="true"], [data-v="pre.net"] :disabled').length, 1);
    assert.equal(b.starts().length, 0);
    b.end();
    if (id === 'vatsim') continue;
    // Whoever has not chosen it is not offered it.
    const free = switchedOff(whole('justFly'), [id]);
    if (id === 'simbrief') free.snapshot.needs!.vamsysVatsim = free.snapshot.needs!.vamsysOffline = [];
    const other = await openBefore(free);
    other.page.click(other.boxOf('fly.pick.way'));
    await tick();
    assert.deepEqual(other.options().map((o) => o.querySelector('.wl-select-box__text')!.textContent), id === 'vamsys' ? ['My own route', 'Free flight'] : ['Example Air', 'Free flight']);
    other.end();
  }
});

test('risk 10: every product is named by the catalogue: an invented one, none at all, an empty one, one that lacks a name, and the shipped one', async () => {
  const shipped = /VATSIM|vPilot|SimBrief|vAMSYS|Volanta|Pegasus|GSX/i;
  const drawn = async () => {
    const out: string[] = [];
    for (const view of [beforeViews.first(), beforeViews.noFlight(), beforeViews.ownCall(), beforeViews.plan(), beforeViews.off(), beforeViews.ways()]) {
      const b = await openBefore(view);
      out.push(document.body.textContent!, ...[...document.querySelectorAll('[aria-label], [placeholder], title')].map((e) => [e.getAttribute('aria-label'), e.getAttribute('placeholder'), e.textContent].filter(Boolean).join(' ')));
      b.end();
    }
    return out.join('\n');
  };
  assert.match(await drawn(), /VATSIM needs a callsign\./);
  const invented = wholeCatalogue();
  const name = (text: string) => text.replace(/VATSIM/g, 'Example Net').replace(/vPilot/g, 'Example Client').replace(/SimBrief/g, 'Example Planner').replace(/vAMSYS/g, 'Example Bookings').replace(/Volanta/g, 'Example Tracker');
  for (const p of invented.plugins) p.name = name(p.name);
  for (const a of invented.page!.about as { name?: string; called?: string }[]) { if (a.name) a.name = name(a.name); if (a.called) a.called = name(a.called); }
  pageTools.learn(invented);
  const now = await drawn();
  assert.match(now, /Example Net needs a callsign\./);
  assert.match(now, /fly it with Example Planner/);
  assert.doesNotMatch(now, shipped);
  const hostile = wholeCatalogue(), bad = '<img src=x onerror=alert(1)>';
  for (const p of hostile.plugins) p.name = bad;
  for (const a of hostile.page!.about as { name?: string }[]) if (a.name) a.name = bad;
  pageTools.learn(hostile);
  const b = await openBefore(beforeViews.ownCall());
  assert.equal(document.querySelectorAll('img[src="x"]').length, 0);
  assert.ok(b.said().includes(`${bad} needs a callsign.`));
  b.end();
  pageTools.learn(null);
  assert.doesNotMatch(await drawn(), shipped);
  const lacks = wholeCatalogue();
  lacks.plugins = lacks.plugins.filter((p) => !/VATSIM/.test(p.name));
  lacks.page!.about = lacks.page!.about.filter((a) => !/VATSIM/.test(a.name ?? ''));
  pageTools.learn(lacks);
  assert.doesNotMatch(await drawn(), /VATSIM needs|undefined|null/);
});

test('the settings can not be read: that line stands first, and the form keeps its presses', async () => {
  const view = whole('vamsysVatsim');
  view.snapshot.plugins = [{ id: 'gsx', state: 'off', reason: "wayPoint can't read its settings." }] as never;
  const b = await openBefore(view), first = b.page.all('[data-v="set.unread"]')[0], boxes = b.page.find('.wl-app-shell__boxes');
  assert.ok(first, 'the line is there');
  assert.ok(first.compareDocumentPosition(b.page.find('.wl-app-shell__stage')) & window.Node.DOCUMENT_POSITION_FOLLOWING);
  assert.ok(boxes.querySelectorAll('button:not(:disabled)').length > 3);
  b.end();
});

test('nothing is read by itself but the lists, and the sign-in once; opening the lists posts nothing', async () => {
  const b = await openBefore(whole('simbriefVatsim')), was = b.asked();
  assert.deepEqual(was.filter((u) => u !== '/api/sessions/check'), []);
  for (const box of b.page.all<HTMLButtonElement>('.wl-select-box')) { b.page.click(box); await tick(); b.page.click(box); await tick(); }
  assert.deepEqual(b.asked(), was);
  b.end();
});

test('a choice moves the focus to the box that is still missing, and keys alone go through a list', async () => {
  const b = await openBefore(beforeViews.first());
  await b.take('fly.lists.aircraft', 'XAMPLE1');
  assert.ok(document.activeElement === b.boxOf('fly.pick.craft'));
  await b.sent.find((x) => x.url === '/api/airline/aircraft')!.answer(airlineLists());
  act(() => b.boxOf('fly.pick.craft').click());
  await tick();
  const key = (name: string) => act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
  key('ArrowDown');
  // Enter presses the row that has the focus, as the browser does it for a button.
  assert.equal(document.activeElement!.getAttribute('role'), 'option');
  act(() => (document.activeElement as HTMLElement).click());
  await tick(); await tick();
  assert.equal(b.value('fly.pick.craft').startsWith('XX-AAA'), true, b.value('fly.pick.craft'));
  assert.match(b.said(), /Ready\./);
  b.end();
});

test('every box can be changed: from, to, aircraft, type, time, callsign and profile go into the request', async () => {
  const b = await openBefore(before('simbriefOffline', own));
  await b.take('fly.pick.to', 'XEXC');
  await b.typed('fly.pick.craft', 'XX-ABC');
  await b.take('fly.pick.type', 'XJET');
  await b.typed('fly.pick.time', '1145');
  await b.typed('fly.pick.call', 'XAMPLE9');
  b.page.click(dispatch(b));
  await tick();
  const { from, to, registration, aircraftType, departureTime, callsign } = b.starts()[0];
  assert.deepEqual([from, to, registration, aircraftType, departureTime, callsign], ['XEXA', 'XEXC', 'XX-ABC', 'XJET', '11:45', 'XAMPLE9']);
  b.end();
});

/** The airline's flight on Fly at a minute of that clock, with the time its list has for it. */
function listedAt(now: string, scheduledAt: string) {
  const departs = scheduledAt.slice(11, 16), its = { ...row, departs }, view = before('vamsysVatsim', { to: 'XEXB', row: its, registration: 'XX-AAA' }), lists = airlineLists();
  view.snapshot.now = now;
  view.lists = { ...lists, flights: [{ ...lists.flights[0], departs, scheduledAt }, ...lists.flights.slice(1)], fleet: { ...lists.fleet!, flight: its } };
  return view;
}
const TIME = 'fly.pick.time', sentTime = async (b: Open) => { b.page.click(dispatch(b)); await tick(); const { departureAt, departureTime, soon } = b.starts().at(-1)!; return { departureAt, departureTime, soon }; };
const chosenAt = (departureAt: string) => ({ departureAt, departureTime: undefined, soon: undefined }), SOON = { departureAt: undefined, departureTime: undefined, soon: true };
/** The clock goes on, and the airline's list is read again. */
const later = async (b: Open, view: BeforeView, now: string) => { view.lists!.version = now; act(() => b.page.update({ ...view.snapshot, now, lists: { version: now, at: 'ready' } } as never)); for (let i = 0; i < 4; i++) await tick(); };

const menu = (b: Open) => b.options().map((o) => o.textContent!.trim().replace(/\s+/g, ' '));
test('the scheduled time stands in the menu only while it is ahead, and once where it is half an hour from now', async () => {
  for (const [now, rows] of [['2026-06-10T10:00:00Z', ['10:10 Z company time', '10:30 Z in 30 min']], ['2026-06-10T09:30:00Z', ['09:40 Z company time', '10:00 Z scheduled']]] as const) {
    const b = await openBefore({ ...listedAt(now, '2026-06-10T10:00:00Z'), open: TIME });
    assert.deepEqual([menu(b), document.querySelector('.wl-select-box__explain')], [rows, null]);
    b.end();
  }
});

test('no word counts down to a time that moves on with the clock, in the box or in the menu, and a chosen time counts', async () => {
  const mine = ['time to prepare', 'as soon as possible'];
  for (const [view, rows, pick] of [[listedAt('2026-06-10T09:50:00Z', '2026-06-10T13:00:00Z'), ['company time', 'in 30 min', 'scheduled'], '13:00 Z'], [before('simbriefVatsim', { ...own, departureTime: null }), mine, '10:05 Z']] as const) {
    const b = await openBefore(view), at = (now: string, departureTime: string) => { act(() => b.page.update({ ...view.snapshot, now, offer: { ...view.snapshot.offer, departureTime } } as never)); return tick(); };
    // At 09:52 the time of the offer has not moved yet.
    for (const [now, offered, words] of [['09:50', '10:30', rows], ['09:52', '10:30', rows === mine ? [...mine, 'more time to prepare'] : rows], ['09:54', '10:35', rows], ['09:56', '10:40', rows]] as const) {
      await at(`2026-06-10T${now}:00Z`, `2026-06-10T${offered}:00Z`);
      assert.match(b.value(TIME), /^\d\d:\d\dZ$/, now);
      b.page.click(b.boxOf(TIME));
      await tick();
      assert.deepEqual(menu(b).map((text) => text.slice('00:00 Z '.length)), words, now);
      act(() => document.querySelector('.wl-select-box__typed')!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })));
      await tick();
    }
    await at('2026-06-10T09:54:00Z', '2026-06-10T10:35:00Z');
    await b.take(TIME, pick);
    const first = b.value(TIME);
    await at('2026-06-10T09:57:00Z', '2026-06-10T10:40:00Z');
    assert.deepEqual([first, b.value(TIME)], rows === mine ? ['10:05Z in 11 min', '10:05Z in 8 min'] : ['13:00Z in 3 h 6 min', '13:00Z in 3 h 3 min']);
    b.end();
  }
});

test('a flight without an airline has the small menu too, with its own rows', async () => {
  const b = await openBefore({ ...before('simbriefVatsim', own), open: TIME });
  assert.deepEqual(menu(b), ['10:30 Z time to prepare', '10:00 Z as soon as possible']);
  assert.ok(document.querySelector('.wl-select-box__panel--short') && !document.querySelector('.wl-select-box__explain'));
  b.end();
});

test('"in 30 min" is to the minute, in the menu and in the box, whatever the seconds', async () => {
  for (const [at, half] of [['06:01:00', '06:31'], ['06:01:20', '06:31'], ['06:01:30', '06:31'], ['06:01:40', '06:32'], ['23:45:00', '00:15']]) {
    const b = await openBefore({ ...listedAt(`2026-06-10T${at}Z`, '2026-06-11T10:00:00Z'), open: TIME });
    assert.equal(menu(b)[1], `${half} Z in 30 min`, at);
    b.page.click(b.options()[1]);
    await tick();
    assert.equal(b.value(TIME), `${half}Z in 30 min`, at);
    b.end();
  }
});

test('risk 8: opening the menu and choosing each of its rows asks for nothing', async () => {
  const b = await openBefore(listedAt('2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z')), was = globalThis.fetch, asked: string[] = [];
  globalThis.fetch = (url, init) => { asked.push(String(url)); return was(url, init); };
  try {
    for (const [text, says] of [['06:30 Z', '06:30Z in 30 min'], ['10:00 Z', '10:00Z in 4 h'], ['06:10 Z', '06:10Z']]) { await b.take(TIME, text); await tick(); assert.equal(b.value(TIME), says); }
    // The count is not blind: Dispatch is a request.
    assert.deepEqual(asked, []);
    b.page.click(dispatch(b));
    await tick();
    assert.ok(asked.includes('/api/flights'));
  } finally { globalThis.fetch = was; b.end(); }
});

test('a flight of the airline is booked for now: that is the preset and the first row, also hours before its time, and no time is sent for it', async () => {
  const view = listedAt('2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z'), b = await openBefore(view);
  assert.equal(b.value(TIME), '06:10Z');
  b.page.click(b.boxOf(TIME));
  await tick();
  assert.deepEqual(menu(b), ['06:10 Z company time', '06:30 Z in 30 min', '10:00 Z scheduled']);
  b.page.click(b.options()[0]);
  await later(b, view, '2026-06-10T06:30:00Z');
  assert.equal(b.value(TIME), '06:40Z');
  assert.deepEqual(await sentTime(b), SOON);
  b.end();
});

test('the scheduled time that was chosen is sent with its day, after hours, another reading of the list and over midnight', async () => {
  for (const [now, scheduled, then, says] of [
    ['2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z', '2026-06-10T09:55:00Z', '10:00Z in 5 min'],
    ['2026-06-10T23:50:00Z', '2026-06-11T00:30:00Z', '2026-06-11T00:10:00Z', '00:30Z in 20 min'],
    // Tomorrow's, at a time of day that is near today too.
    ['2026-06-10T09:50:00Z', '2026-06-11T09:40:00Z', '2026-06-10T09:55:00Z', '09:40Z in 23 h 45 min'],
    // It has gone by when Dispatch is pressed: it is said so, and it stays the time that was chosen.
    ['2026-06-10T09:50:00Z', '2026-06-10T10:20:00Z', '2026-06-10T10:25:00Z', '10:20Z 5 min ago'],
  ]) {
    const view = listedAt(now, scheduled), b = await openBefore(view);
    await b.take(TIME, `${scheduled.slice(11, 16)} Z`);
    await later(b, view, then);
    assert.equal(b.value(TIME), says);
    assert.deepEqual(await sentTime(b), chosenAt(scheduled.replace('Z', '.000Z')));
    b.end();
  }
});

test('a time that is typed is chosen, also the one that stands there', async () => {
  for (const text of ['0610', '06:10 Z']) {
    const view = listedAt('2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z'), b = await openBefore(view);
    await b.typed(TIME, text);
    await later(b, view, '2026-06-10T06:08:00Z');
    assert.equal(b.value(TIME), '06:10Z in 2 min', text);
    assert.deepEqual(await sentTime(b), chosenAt('2026-06-10T06:10:00.000Z'), text);
    b.end();
  }
});

test('a typed time that is over an hour gone is tomorrow\'s, and says how long that is', async () => {
  for (const [now, text, says, sent] of [
    ['2026-06-10T06:00:00Z', '0300', '03:00Z in 21 h', '2026-06-11T03:00:00.000Z'], ['2026-06-10T06:00:00Z', '0530', '05:30Z 30 min ago', '2026-06-10T05:30:00.000Z'],
    // The nearest one is of the day before.
    ['2026-06-10T00:10:00Z', '1300', '13:00Z in 12 h 50 min', '2026-06-10T13:00:00.000Z'], ['2026-06-10T00:10:00Z', '2350', '23:50Z 20 min ago', '2026-06-09T23:50:00.000Z'],
  ]) {
    const b = await openBefore(listedAt(now, '2026-06-10T10:00:00Z'));
    await b.typed(TIME, text);
    assert.equal(b.value(TIME), says);
    assert.deepEqual(await sentTime(b), chosenAt(sent));
    b.end();
  }
});

test('an event counts for the time that is booked: not for now, and for the airline\'s time once that is chosen', async () => {
  const view = listedAt('2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z');
  view.events = { ...quiet, airline: { ...quiet.airline, events: [{ ...manyEvents().airline.events[0], name: 'Morning', kind: 'event', start: '2026-06-10T10:00:00Z', end: '2026-06-10T11:00:00Z' }] } };
  const b = await openBefore(view);
  const marked = async () => {
    const line = b.page.all('[data-v="pre.events"]').some((e) => e.textContent!.includes('Morning'));
    b.page.click(b.boxOf('fly.lists.aircraft'));
    await tick();
    const rows = b.options().filter((o) => o.textContent!.includes('Morning')).map((o) => o.querySelector('.wl-select-box__text')!.textContent);
    b.page.click(b.options().find((o) => o.textContent!.includes('XAMPLE1'))!);
    await tick();
    return [line, rows];
  };
  assert.deepEqual(await marked(), [false, []]);
  await b.take(TIME, '10:00 Z');
  assert.deepEqual(await marked(), [true, ['XAMPLE1']]);
  b.end();
});

test('a chosen time that is over an hour gone is dropped, and the flight is for now again', async () => {
  for (const [then, says, sent] of [['2026-06-10T10:59:00Z', '10:00Z 59 min ago', chosenAt('2026-06-10T10:00:00.000Z')], ['2026-06-10T11:01:00Z', '11:15Z', SOON]] as const) {
    const view = listedAt('2026-06-10T09:30:00Z', '2026-06-10T10:00:00Z'), b = await openBefore(view);
    await b.take(TIME, '10:00 Z');
    await later(b, view, then);
    assert.equal(b.value(TIME), says);
    assert.deepEqual(await sentTime(b), sent);
    b.end();
  }
});

test('the scheduled time goes with its flight, and a time of the pilot\'s own stays for the next one', async () => {
  for (const [choose, says] of [[(b: Open) => b.take(TIME, '10:00 Z'), '06:10Z'], [(b: Open) => b.typed(TIME, '0900'), '09:00Z in 3 h']] as const) {
    const b = await openBefore(listedAt('2026-06-10T06:00:00Z', '2026-06-10T10:00:00Z'));
    await choose(b);
    await b.take('fly.lists.aircraft', 'XAMPLE3');
    assert.equal(b.value(TIME), says);
    // The first flight again: its hour was let go with it, and is chosen anew.
    await b.take('fly.lists.aircraft', 'XAMPLE1');
    assert.equal(b.value(TIME), says);
    b.end();
  }
});

test('another airline is set by its own press, by the airline that is chosen', async () => {
  const view = { ...beforeViews.first(), lists: airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, list: [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }] } as never }) }, b = await openBefore(view);
  await b.take('fly.pick.way', 'Sample Wings');
  assert.deepEqual(b.sent.filter((x) => /switch/.test(x.url)).map((x) => x.body), [{ id: 'a2', name: 'Sample Wings' }]);
  assert.equal(b.starts().length, 0);
  b.end();
});

test('the page of today stands in for no case any more: each has its sentence and a way on', async () => {
  const views: Record<string, () => BeforeView> = {
    'no account': () => before('vamsysVatsim', null, {}, { airline: 'none' as never }),
    'the pilot books alone': () => before('vamsysVatsim', null, {}, { bookForMe: false, airlineTerms: false } as never),
    'signed out': () => { const v = before('vamsysVatsim'); v.lists = airlineLists({ at: 'signedOut', flights: [], fleet: null }); return v; },
    'a robot check': () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'robotCheck', flights: [], fleet: null }) }),
  };
  for (const [name, view] of Object.entries(views)) {
    const b = await openLine(view().snapshot, { gets: { '/api/airline/lists': () => view().lists }, lists: { view: async () => view().lists! } });
    for (let i = 0; i < 6; i++) await tick();
    assert.ok(b.page.all('.wl-app-shell__side button').length > 0 && b.page.text('.wl-sentence__words').length > 5, name);
    b.end();
  }
});


test('"Fly on from here" of the debrief arrives here: from where the aircraft stands, nothing kept of the last flight, the cursor in where to', async () => { for (const early of [false, true]) {
  const last = debriefViews.done(), { snapshot } = before('simbriefOffline', null, { from: { icao: 'XEXC', source: 'sim' } }), { page, sent, end } = await openDebrief(last);
  page.click(page.find('[data-press="deb.flyOn"]'));
  await tick();
  // The closed flight may be on the page before the answer of the press, or after it.
  const closed = { ...snapshot, now: last.told.now };
  if (early) { page.update(closed); await tick(); }
  await sent[0].answer(closed);
  if (!early) page.update(closed);
  for (let i = 0; i < 8; i++) await tick();
  const field = page.find<HTMLInputElement>('.wl-where-to__field');
  assert.ok(document.activeElement === field, document.activeElement!.className);
  assert.match(page.find('.wl-where-to__route').textContent!, /^XEXC to/);
  assert.equal(field.value, '');
  assert.equal(sent.filter((x) => x.url === '/api/flights').length, 0);
  end();
} });

test('what became of a switch of the airline is said, also beside "Ready."', async () => {
  const view = { ...whole('vamsysVatsim'), lists: airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, switch: { at: 'notPressed', name: 'Sample Wings' }, list: [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }] } as never }) }, b = await openBefore(view);
  assert.match(b.said(), /^wayPoint could not make the press in vAMSYS\. Nothing was pressed\. You can still press Dispatch\./);
  assert.equal(b.page.find('.wl-app-shell__stage .wl-sentence').getAttribute('data-tone'), 'failed');
  assert.ok(dispatch(b) && !dispatch(b).disabled);
  b.end();
});

const sw = (at: string, name = 'Sample Wings') => airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, switch: { at, name }, list: [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }] } as never });
const urls = (b: Open, end: string) => b.asked().filter((u) => u.endsWith(end)).length;

test('the outcome of a switch never goes unsaid, and "Open the window" is there where today has it', async () => {
  const plain = await openBefore({ ...whole('vamsysVatsim'), lists: sw('done') });
  assert.match(plain.said(), /^Ready\. vAMSYS now has you at Sample Wings\./);
  assert.equal(plain.page.all('[data-press="fly.airline.choose"]').length, 0);
  plain.end();
  const says = {
    unreadable: 'Your airlines were not read, so wayPoint pressed nothing.', signedOut: "You're signed out of vAMSYS, so wayPoint pressed nothing. Sign in in the window.",
    bookingUnknown: "wayPoint doesn't know if a booking is open in vAMSYS. It did not switch your airline.",
    chooseInWindow: 'vAMSYS asks which airline. Choose it in the window.', notPressed: 'wayPoint could not make the press in vAMSYS. Nothing was pressed.',
  };
  for (const [at, words] of Object.entries(says)) for (const other of [false, true]) {
    // Beside a sentence of its own, too: a plugin that is off, and an airport without a flight.
    const view = { ...whole('vamsysVatsim'), lists: sw(at) }, b = await openBefore(other ? switchedOff(view, ['vatsim']) : view);
    if (!other) assert.ok(b.said().startsWith(`${words} You can still press Dispatch.`) && !b.said().includes('Ready.'), `${at}: ${b.said()}`);
    assert.ok(b.page.find('.wl-app-shell__stage').textContent!.includes(words), at);
    if (other) assert.match(b.said(), /This flight needs VATSIM, which is off\./);
    const open = b.page.all('[data-press="fly.airline.choose"]');
    assert.deepEqual(open.map((e) => e.textContent), ['Open the window'], at);
    b.page.click(open[0]);
    await tick();
    assert.deepEqual([urls(b, '/api/airline/choose'), b.starts().length], [1, 0]);
    b.end();
  }
});

test('signed out of the planner or the network: it says so with "Sign in", which opens that sign-in and starts nothing', async () => {
  for (const [site, way, name] of [['simbrief', 'simbriefOffline', 'SimBrief'], ['vatsim', 'vamsysVatsim', 'VATSIM']] as const) for (const device of [undefined, true] as const) {
    const view = { ...whole(way), device };
    view.snapshot.sessions![site] = 'signedOut';
    const b = await openBefore(view);
    assert.match(b.page.find('.wl-page-before__under').textContent!, new RegExp(`You're signed out of ${name}\\.`));
    b.page.click(b.of('fly.signIn'));
    await tick();
    assert.deepEqual([urls(b, `/api/sessions/${site}/sign-in`), b.starts().length], [1, 0]);
    assert.ok(!dispatch(b).disabled);
    b.end();
  }
});

test('while the flights are read "Show the window" shows it', async () => {
  const b = await openBefore({ ...beforeViews.first(), lists: airlineLists({ at: 'reading' }) });
  b.page.click(b.of('fly.lists.show'));
  await tick();
  assert.deepEqual([urls(b, '/api/airline/show'), b.starts().length], [1, 0]);
  b.end();
});

test('a reading that brought nothing is said beside the older flights, with "Check again" where it helps', async () => {
  const view = (at: string, more = {}) => ({ ...beforeViews.first(), lists: airlineLists({ at: at as never, ...more }) });
  for (const [at, says, again, more] of [['noAnswer', "vAMSYS didn't answer.", 1, {}], ['noWindow', "wayPoint can't open its own window on this PC.", 0, {}], ['unreadable', "wayPoint doesn't know this page of vAMSYS.", 1, {}], ['limited', 'Ask again at 10:05Z.', 0, { limit: 'Ask again at 10:05Z.', limitSeconds: 600 }], ['notInUse', 'Its plugin does not work.', 0, { off: 'Its plugin does not work.' }], ['ready', null, 0, {}]] as const) {
    const b = await openBefore(view(at, more)), under = b.page.find('.wl-page-before__under').textContent!;
    assert.equal(under.includes(`${says} These are the flights from before.`), says !== null, `${at}: ${under}`);
    assert.equal(b.page.all('.wl-page-before__under [data-press="fly.lists.read"]').length, again, at);
    assert.equal(b.page.all('.wl-where-to__idea').length, 3, 'the older flights stay');
    b.page.click(b.boxOf('fly.lists.aircraft'));
    await tick();
    // The list stands beside that line, so it says only when it was read, and has the press where the line has none.
    assert.equal(document.body.textContent!.split(says ?? 'Read 09:48Z.').length, 2, at);
    assert.equal(document.querySelectorAll('.wl-select-box__state [data-press="fly.lists.read"]').length, at === 'ready' || at === 'noWindow' ? 1 : 0, at);
    b.end();
  }
});

test('only an airport the directory holds is taken: ROME is none, and nothing goes out with it', async () => {
  for (const way of ['simbriefOffline', 'justFly', 'vamsysVatsim'] as const) {
    const b = await openBefore({ ...before(way), where: 'ROME' });
    await tick(); await tick();
    assert.match(b.said(), /wayPoint knows no airport ROME\./, way);
    assert.equal(dispatch(b), undefined);
    assert.equal(b.page.all('.wl-where-to__field').length, 1, 'where to stays open');
    write(b.of('fly.pick.where') as HTMLInputElement, 'ROM');
    await tick();
    assert.doesNotMatch(b.said(), /ROME/);
    if (way !== 'vamsysVatsim') {
      write(b.of('fly.pick.where') as HTMLInputElement, 'XEXB');
      await tick(); await tick();
      assert.equal(b.value('fly.pick.to'), 'XEXB');
    }
    assert.equal(b.starts().length, 0);
    b.end();
  }
});

/** The reads of airports by their code, held back until the test answers. After the page is open: it brings its own reads. */
function heldNames() {
  const real = globalThis.fetch, out: { code: string; ok: (r: Response) => void; no: (e: Error) => void }[] = [];
  globalThis.fetch = ((url: string, init?: RequestInit) => (String(url).startsWith('/api/airports/names') ? new Promise<Response>((ok, no) => { out.push({ code: String(url).slice(-4), ok, no }); }) : real(url, init))) as typeof fetch;
  const steady = async () => { for (let i = 0; i < 4; i++) await tick(); };
  return {
    /** Every read of the code that waits is answered: found, unknown, or not at all. */
    answer: async (code: string, how: 'found' | 'none' | 'lost') => {
      const mine = out.filter((o) => o.code === code);
      assert.ok(mine.length > 0, `${code} was asked for`);
      for (const o of mine) { out.splice(out.indexOf(o), 1); if (how === 'lost') o.no(new Error('lost')); else o.ok(Response.json(how === 'found' ? { [code]: { icao: code, name: 'Testfield', lat: 1, lon: 1 } } : {})); }
      await steady();
    },
    steady, back: () => { globalThis.fetch = real; },
  };
}
const field = (b: Open) => b.page.all<HTMLInputElement>('.wl-where-to__field')[0];
/** Where to as the page shows it: the field, or the route in its place. */
const shownTo = (b: Open) => field(b)?.value ?? /to (\w{4})$/.exec(b.page.find('[data-v="pre.to"]').textContent!)![1];
/** The one rule of a free flight: Dispatch is on when nothing is typed, or an airport that is known. */
const holds = (b: Open, at: string) => assert.equal(!!dispatch(b) && !dispatch(b).disabled, !field(b) || field(b).value === '', `${at}: "${shownTo(b)}"`);

test('risk 3: letters in where to hold Dispatch back also after a choice in From', async () => {
  for (const [text, how] of [['RO', null], ['ZZZZ', 'none'], ['ZZZY', 'lost'], ['ZZZX', 'out']] as const) {
    const b = await openBefore(before('justFly')), names = heldNames();
    try {
      write(field(b), text);
      await names.steady();
      if (how === 'none' || how === 'lost') await names.answer(text, how);
      holds(b, 'typed');
      await b.take('fly.pick.from', 'XEXD');
      await names.steady();
      assert.deepEqual([b.value('fly.pick.from'), shownTo(b)], ['XEXD', text]);
      holds(b, 'after From');
      if (dispatch(b)) b.page.click(dispatch(b));
      await tick();
      assert.equal(b.starts().length, 0, text);
      if (how === 'out') {
        // The answer takes the airport, and the choice in From stays.
        await names.answer(text, 'found');
        assert.deepEqual([b.value('fly.pick.from'), shownTo(b)], ['XEXD', text]);
        b.page.click(dispatch(b));
        await tick();
        assert.deepEqual(b.starts().map((x) => [x.from, x.to]), [['XEXD', text]]);
      }
    } finally { names.back(); }
    b.end();
  }
});

test('risk 3: letters in where to stay in the field, and hold Dispatch back, when a case stood in between', async () => {
  const view = before('justFly'), b = await openBefore(view);
  write(field(b), 'RO');
  await tick();
  for (const on of [true, false]) { b.page.update(unsent(view, on)); await tick(); await tick(); }
  assert.equal(forms(b), 1);
  assert.equal(shownTo(b), 'RO');
  holds(b, 'back');
  assert.match(b.said(), /Type all four letters, or leave it empty\./);
  write(field(b), '');
  holds(b, 'emptied');
  b.page.click(dispatch(b));
  await tick();
  assert.deepEqual(b.starts().map((x) => x.to || ''), ['']);
  b.end();
});

test('risk 3: on every way in and out of where to, Dispatch is on only for an empty field or a known airport, and sends what is shown', async () => {
  let names: ReturnType<typeof heldNames>, n = 0;
  const view = before('justFly'), type = async (b: Open, text: string) => { write(field(b), text); await names.steady(); };
  const between = async (b: Open) => { for (const on of [true, false]) { b.page.update(unsent(view, on)); await names.steady(); } };
  const steps: Record<string, (b: Open) => Promise<unknown>> = {
    nothing: async () => {}, typed: (b) => type(b, 'RO'), out: (b) => type(b, 'ZZYA'),
    known: async (b) => { await type(b, 'XEXB'); }, unknown: async (b) => { await type(b, 'ZZYB'); await names.answer('ZZYB', 'none'); },
    failed: async (b) => { await type(b, 'ZZYC'); await names.answer('ZZYC', 'lost'); },
    'an answer for letters that are gone': async (b) => { const code = `ZY${String.fromCharCode(65 + (n >> 4), 65 + (n++ & 15))}`; await type(b, code); await type(b, 'ZZY'); await names.answer(code, 'found'); assert.equal(shownTo(b), 'ZZY'); },
  };
  const then: Record<string, (b: Open) => Promise<unknown>> = {
    nothing: async () => {}, emptied: async (b) => { if (field(b)) await type(b, ''); }, 'picked in To': (b) => b.take('fly.pick.to', 'XEXC'), 'picked in From': (b) => b.take('fly.pick.from', 'XEXD'),
    swap: async (b) => { const link = b.page.all('[data-press="fly.swap"]')[0]; if (link) b.page.click(link); },
    'another way and back': async (b) => { await b.take('fly.pick.way', 'My own route'); await b.take('fly.pick.way', 'Free flight'); },
    'the airline and back': async (b) => { await b.take('fly.pick.way', 'Example Air'); await b.take('fly.pick.way', 'Free flight'); },
    'another airline and back': async (b) => { await b.take('fly.pick.way', 'Sample Wings'); await b.take('fly.pick.way', 'Free flight'); },
    'a case in between': between,
  };
  // Also from the ways of the airline: the pilot goes on to a free flight, and what they typed before must not come with them unseen.
  for (const start of [null, 'vamsysVatsim', 'vamsysOffline'] as const) for (const [first, one] of Object.entries(steps)) for (const [second, two] of Object.entries(then)) {
    const from = start ? before(start) : view, b = await openBefore({ ...from, lists: sw('done') }), at = `${start}, ${first}, ${second}`;
    names = heldNames();
    if (start) { await type(b, 'RO'); await b.take('fly.pick.way', 'Free flight'); await names.steady(); holds(b, at); if (!field(b)) await b.take('fly.pick.from', 'XEXA'); }
    if (!field(b)) assert.fail(`${at}: no field`);
    await one(b);
    holds(b, at);
    await two(b);
    await names.steady();
    holds(b, at);
    const shown = shownTo(b), on = !!dispatch(b) && !dispatch(b).disabled;
    if (dispatch(b)) b.page.click(dispatch(b));
    await tick();
    assert.deepEqual(b.starts().map((x) => x.to || ''), on ? [shown] : [], at);
    names.back();
    b.end();
  }
});

test('while a typed airport is looked up Dispatch waits and the page says so; a free flight never starts without it', async () => {
  for (const [ends, says] of [['XEXF', null], ['ROME', /wayPoint knows no airport ROME\./], ['late', /wayPoint could not look up XEXH\./]] as const) {
    const code = ends === 'late' ? 'XEXH' : ends, b = await openBefore(before('justFly')), field = b.of('fly.pick.where') as HTMLInputElement;
    assert.ok(!dispatch(b).disabled, 'where to may stay empty');
    for (const typed of ['X', 'XEX']) {
      write(field, typed);
      assert.match(b.said(), /Type all four letters, or leave it empty\./);
      assert.ok(dispatch(b).disabled);
      b.page.click(dispatch(b));
    }
    write(field, '');
    assert.ok(!dispatch(b).disabled);
    // The answer is held back.
    const real = globalThis.fetch;
    let answer: (r: Response) => void = () => {}, refuse: (e: Error) => void = () => {};
    globalThis.fetch = ((url: string, init?: RequestInit) => (String(url).startsWith('/api/airports/names') ? new Promise<Response>((ok, no) => { answer = ok; refuse = no; }) : real(url, init))) as typeof fetch;
    try {
      write(field, code);
      await tick();
      assert.match(b.said(), new RegExp(`Looking up ${code}`));
      assert.ok(dispatch(b).disabled);
      b.page.click(dispatch(b));
      await tick();
      assert.equal(b.starts().length, 0);
      if (ends === 'late') refuse(new Error('lost'));
      else answer(new Response(JSON.stringify(ends === 'XEXF' ? { XEXF: { icao: 'XEXF', name: 'Testfield', lat: 0, lon: 0 } } : {})));
      await tick(); await tick(); await tick();
    } finally { globalThis.fetch = real; }
    if (says) assert.match(b.said(), says);
    else {
      b.page.click(dispatch(b));
      await tick();
      assert.deepEqual(b.starts().map((x) => x.to), ['XEXF']);
    }
    b.end();
  }
});

/** The page with a report that was not seen as sent, or without. */
const unsent = (view: BeforeView, on: boolean) => Object.assign(structuredClone(view.snapshot), { lists: { version: 'v1', at: 'ready' }, unsentReport: on ? 'XAMPLE1' : undefined });
const forms = (b: Open) => b.page.all('.wl-app-shell').length;

test('a case comes and goes on one form: one look at the sign-in, one reading, the same draft', async () => {
  Object.defineProperty(document, 'hasFocus', { value: () => true, configurable: true });
  const view = whole('vamsysVatsim'), b = await openBefore({ ...view, snapshot: unsent(view, true) });
  assert.equal(forms(b), 1);
  assert.match(b.said(), /The report for XAMPLE1 was not seen as sent\./);
  assert.deepEqual([urls(b, '/api/sessions/check'), urls(b, '/api/airline/read')], [1, 1]);
  b.page.update(unsent(view, false));
  await tick(); await tick();
  assert.equal(forms(b), 1);
  assert.deepEqual([net(b), b.value('fly.lists.aircraft'), b.value('fly.pick.craft').slice(0, 6)], [['VATSIM'], 'XAMPLE1', 'XX-AAA']);
  await b.take('fly.pick.way', 'My own route');
  assert.deepEqual(net(b), ['VATSIM'], 'as on the page of today, which has the network of who has one');
  b.page.update(unsent(view, true));
  await tick(); await tick();
  assert.match(b.said(), /The report for XAMPLE1 was not seen as sent\./);
  assert.deepEqual(net(b), ['VATSIM']);
  assert.deepEqual([urls(b, '/api/sessions/check'), urls(b, '/api/airline/read')], [1, 1]);
  b.end();
});

test('while a Dispatch runs the page does not change, and a second one can not be pressed', async () => {
  for (const first of [false, true]) {
    const view = whole('simbriefOffline'), b = await openBefore({ ...view, snapshot: unsent(view, first) }), go = () => b.page.all<HTMLButtonElement>('button').filter((e) => /^(Dispatch|Starting)/.test(e.textContent!.trim()));
    b.page.click(go()[0]);
    await tick();
    assert.equal(b.starts().length, 1);
    b.page.update(unsent(view, !first));
    await tick(); await tick();
    // The words of the case may come and go; what is sent does not change.
    assert.equal(forms(b), 1);
    for (const again of go()) b.page.click(again);
    await tick();
    assert.equal(b.starts().length, 1);
    await b.sent.find((x) => x.url === '/api/flights')!.answer({ error: { message: 'Not now.', code: 'x' } }, 409);
    await tick(); await tick();
    assert.equal(/not seen as sent/.test(b.said()), !first);
    assert.match(document.body.textContent!, /Not now\./);
    b.end();
  }
});

test('where the two airports came from is said, and when the plan was read', async () => {
  const under = (b: Open) => b.page.find('.wl-page-before__under').textContent!;
  const kept = await openBefore(whole('simbriefOffline'));
  assert.match(under(kept), /XEXA and XEXB are from the flight you cancelled\./);
  kept.end();
  const typed = await openBefore({ ...before('simbriefOffline'), where: 'XEXD' });
  await tick(); await tick();
  assert.match(under(typed), /XEXA is where your aircraft stands, XEXD is typed by you\./);
  typed.end();
  const flown = await openBefore(before('simbriefOffline'));
  flown.page.click(flown.page.all('.wl-where-to__idea')[0]);
  await tick(); await tick();
  assert.match(under(flown), /XEXB is from a flight before\./);
  flown.end();
  const plan = await openBefore(beforeViews.plan());
  assert.match(under(plan), /Your plan XEXA to XEXB, made 09:12Z, .*, read 09:49Z\./);
  plan.end();
});

test('on a phone the way to a jumpseat stands in the row of the link to the events, which breaks where there is no room; a wide window keeps its line', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const b = await openBefore(beforeViews.eventsJump());
    try {
      const jump = b.page.all('[data-press="fly.jumpseat.other"]');
      assert.deepEqual(jump.map((e) => e.textContent), ['Jumpseat to another airport']);
      const row = [...jump[0].closest('.wl-page-before__line')!.querySelectorAll('button')].map((e) => e.textContent);
      assert.deepEqual(row, phone ? ['Events, 2 more', 'Jumpseat to another airport'] : ['Jumpseat to another airport']);
    } finally { b.end(); media.phone = false; }
  }
  const css = readFileSync(new URL('../../../../../design-system/line/pages/before.css', import.meta.url), 'utf8').split('@media (max-width: 700px)')[1];
  assert.match(css, /\.wl-page-before__line\[data-row\] \.wl-page-before__links \{ display: block;[^}]*white-space: normal; \}/);
});
