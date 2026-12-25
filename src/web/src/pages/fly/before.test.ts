// The page before a flight, whole, by the numbered risks of its task. What a press sends is held against the page of today.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { cleaned, checks } from '../../stage/form.ts';
import { airlineLists, before, beforeViews, openBefore, switchedOff, write, type BeforeView } from '../../testing/beforeViews.ts';
import { act, close, document, pageTools, render, window } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { debriefViews } from '../../testing/debriefViews.ts';
import { openLine, tick } from '../../testing/line.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';

after(close);
afterEach(() => act(() => pageTools.learn(wholeCatalogue())));

const row = { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' };
const booked = { to: 'XEXB', row, registration: 'XX-AAA' }, own = { to: 'XEXB', registration: 'XX-AAA', aircraftType: 'XTWN', callsign: 'XAMPLE1', departureTime: '10:30' };
const ways = ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly'] as const;
const whole = (way: (typeof ways)[number]): BeforeView => before(way, way.startsWith('vamsys') ? booked : way === 'justFly' ? { to: 'XEXB' } : own);
type Open = Awaited<ReturnType<typeof openBefore>>;
const dispatch = (b: Open) => b.page.all<HTMLButtonElement>('[data-press="fly.dispatch"], [data-press="fly.missing"]')[0];
const net = (b: Open) => b.page.all('[data-v="pre.net"] [aria-checked="true"], [data-v="pre.net"] :checked, [data-v="pre.net"] [aria-pressed="true"]').map((e) => (e.closest('label') ?? e).textContent!.trim());

/** What the page of today posts for the same draft. */
async function today(view: BeforeView) {
  const answered = async () => structuredClone(view.lists!);
  const page = render(structuredClone(view.snapshot), { lists: { view: answered, read: answered, aircraft: answered, show: answered, choose: answered, profiles: async () => ({ state: 'ready', listed: [{ id: 'l1', name: 'Example Twinjet, long range' }], saved: [], remembered: null, readAt: null }) as never } });
  for (let i = 0; i < 6; i++) await tick();
  const go = page.all<HTMLButtonElement>('button').find((b) => /^Dispatch/.test(b.textContent!.trim()));
  assert.ok(go && !go.disabled, `today: ${page.all('main').map((m) => m.textContent).join().slice(0, 300)}`);
  page.click(go);
  await tick();
  const { started } = page;
  page.unmount();
  return JSON.parse(JSON.stringify(started));
}

test('risk 5: Dispatch posts what the page of today posts, field by field, once, for every way to fly', async () => {
  const typed = () => before('simbriefVatsim', { ...own, registration: 'XX-ABC', aircraftType: 'XJET' });
  const all: Record<string, () => BeforeView> = { ...Object.fromEntries(ways.map((w) => [w, () => whole(w)])), 'a plan already made': beforeViews.plan, 'a typed aircraft': typed };
  for (const [name, view] of Object.entries(all)) {
    const was = await today(view()), b = await openBefore(view());
    assert.equal(b.said().startsWith('Ready.') || name === 'justFly', true, `${name}: ${b.said()}`);
    b.page.click(dispatch(b));
    b.page.click(dispatch(b));
    await tick();
    assert.equal(was.length, 1, name);
    assert.deepEqual(b.starts(), was, name);
    b.end();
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
  const b = await openBefore(beforeViews.flights());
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
  const b = await openBefore(beforeViews.craft()), held = b.options()[1];
  assert.match(held.textContent!, /XX-AAB.*booked by someone/);
  assert.equal(held.getAttribute('aria-disabled'), 'true');
  b.page.click(held);
  await tick();
  assert.equal(b.value('fly.pick.craft'), 'Choose');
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
    ['the flight', before('vamsysVatsim'), 'Hi Captain, where do you want to go today?', 'fly.lists.aircraft'], ['the aircraft of the airline', before('vamsysVatsim', { ...booked, registration: null }), 'Which aircraft?', 'fly.pick.craft'],
    ['from', before('simbriefVatsim', { ...own, from: '' }, { from: null }), 'Where from?', 'fly.pick.from'], ['to', before('simbriefVatsim', { ...own, to: null }), 'Hi Captain, where do you want to go today?', 'fly.pick.to'],
    ['the aircraft', before('simbriefVatsim', { ...own, registration: null, aircraftType: null }), 'Which aircraft?', 'fly.pick.craft'], ['the type', noType, 'Which type is XX-ABC for SimBrief?', 'fly.pick.type'],
    ['the callsign online', before('simbriefVatsim', { ...own, callsign: null }), 'VATSIM needs a callsign.', 'fly.pick.call'], ['from of a free flight', before('justFly', { from: '' }, { from: null }), 'Where from?', 'fly.pick.from'],
    ['two that are the same', before('simbriefVatsim', { ...own, to: 'XEXA' }), 'From and To are the same airport. SimBrief needs two.', 'fly.pick.to'],
  ];
  for (const [name, view, says, press] of cases) {
    const b = await openBefore(view), go = dispatch(b);
    assert.ok(b.said().includes(says), `${name}: ${b.said()}`);
    assert.deepEqual(b.page.all<HTMLElement>('.wl-select-box[data-need="true"]').map((e) => e.dataset.press), [press], name);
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
  assert.equal(phone.said().trim(), 'Hi, where do you want to go today?');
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

test('another airline is set by its own press, by the airline that is chosen', async () => {
  const view = { ...beforeViews.first(), lists: airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, list: [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }] } as never }) }, b = await openBefore(view);
  await b.take('fly.pick.way', 'Sample Wings');
  assert.deepEqual(b.sent.filter((x) => /switch/.test(x.url)).map((x) => x.body), [{ id: 'a2', name: 'Sample Wings' }]);
  assert.equal(b.starts().length, 0);
  b.end();
});

test('the page of today stands in for each case that is not built here yet', async () => {
  const views: Record<string, () => BeforeView> = {
    'no account': () => before('vamsysVatsim', null, {}, { airline: 'none' as never }),
    'the pilot books alone': () => before('vamsysVatsim', null, {}, { bookForMe: false, airlineTerms: false } as never),
    'signed out': () => { const v = before('vamsysVatsim'); v.lists = airlineLists({ at: 'signedOut', flights: [], fleet: null }); return v; },
    'a robot check': () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'robotCheck', flights: [], fleet: null }) }),
  };
  for (const [name, view] of Object.entries(views)) {
    const b = await openLine(view().snapshot, { gets: { '/api/airline/lists': () => view().lists }, lists: { view: async () => view().lists! } });
    for (let i = 0; i < 6; i++) await tick();
    assert.equal(b.page.all('.wl-page-around__today').length, 1, name);
    assert.ok(b.page.all('.wl-page-around__today button').length > 3, name);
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
  assert.match(b.said(), /^Ready\. wayPoint could not make the press in vAMSYS/);
  b.end();
});
