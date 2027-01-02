// The cases before Dispatch, whole, by the numbered risks of their task: each has a sentence and a way on, and what is sent is what the page of today sends.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { jumpseatSays } from '../../jumpseat.ts';
import type { AirlineLists, AirlineSwitchAt, JumpseatAt, ListsAt, Snapshot } from '../../state.ts';
import { airlineLists, away, before, beforeViews, caseViews, events, foundViews, twoAirlines, jumpsTo, recent, switchedOff, type BeforeView } from '../../testing/beforeViews.ts';
import { openBefore as openPage } from '../../testing/openBefore.ts';
import { act, close, document, media, pageTools } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { activities } from '../../wire/activities.ts';

after(close);
// A test that fails leaves its page open, and its clocks would keep the run from ending.
const left = new Set<() => void>();
afterEach(() => { left.forEach((end) => end()); act(() => pageTools.learn(wholeCatalogue())); });
async function openBefore(...how: Parameters<typeof openPage>) {
  const b = await openPage(...how), end = () => { left.delete(end); b.end(); };
  left.add(end);
  return { ...b, end };
}

type Open = Awaited<ReturnType<typeof openBefore>>;
const booked = { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' }, registration: 'XX-AAA' };
/** The presses under the words, and those at the side. */
const side = (b: Open) => b.page.all<HTMLButtonElement>('.wl-app-shell__said :is(.wl-score-parts, .wl-step-note__outs, .wl-step-note__presses) button, .wl-app-shell__side button');
const labels = (b: Open) => side(b).map((e) => e.textContent!.trim());
const text = (b: Open, at: string) => b.page.all(at).map((e) => e.textContent!.trim().replace(/\s+/g, ' ')).join(' | ');
const words = (b: Open) => b.page.all('.wl-app-shell__stage :is(.wl-greeting, .wl-sentence__words)').map((e) => { const own = e.cloneNode(true) as Element; for (const x of own.querySelectorAll('.wl-score-parts, .wl-step-note__outs')) x.remove(); return own.textContent!.trim().replace(/\s+/g, ' '); }).join(' | ');
const dispatch = (b: Open) => side(b).filter((e) => e.textContent!.trim() === 'Dispatch')[0];
const press = async (b: Open, label: string) => { const at = b.page.all<HTMLButtonElement>('.wl-app-shell__stage button').find((e) => e.textContent!.trim() === label); assert.ok(at, `${label}: ${labels(b).join(', ')}`); b.page.click(at); await tick(); };
const posts = (b: Open) => b.sent.filter((x) => !['/api/sessions/check', '/api/airline/read'].includes(x.url)).map((x) => [x.url, x.body]);
/** Whether anything helps: a press at the side, one under the boxes, or the field for where to. */
const waysOn = (b: Open) => b.page.all<HTMLButtonElement>('.wl-app-shell__said button, .wl-app-shell__side button, .wl-page-before__under button, .wl-where-to__field, .wl-page-before__ask button').filter((e) => !e.disabled).length;
const steps = (b: Open) => b.page.all('.wl-line__steps li').map((e) => e.textContent!.trim());

const LISTS: ListsAt[] = ['none', 'reading', 'ready', 'signedOut', 'chooseAirline', 'robotCheck', 'unreadable', 'noAnswer', 'noWindow', 'limited', 'notInUse', 'noticesFirst'];
const JUMPS: JumpseatAt[] = ['working', 'signedOut', 'chooseAirline', 'robotCheck', 'reading', 'noAnswer', 'done', 'notDone', 'refused', 'unknown', 'noAirport', 'alreadyThere', 'notOffered', 'several', 'bookingOpen', 'noButton', 'unknownPage', 'notPressed', 'notLoaded', 'notSaved', 'limited', 'noWindow', 'otherAirline', 'openedAnew', 'elsewhere', 'noticesFirst'];
const SWITCHES: AirlineSwitchAt[] = ['working', 'done', 'already', 'bookingOpen', 'bookingUnknown', 'notListed', 'unreadable', 'notConfirmed', 'signedOut', 'chooseInWindow', 'noAnswer', 'notPressed'];
const extra: Partial<AirlineLists> = { limit: 'Ask again at 10:05Z.', off: 'Its plugin does not work.' };

test('risk 3: every state of the lists has a sentence and a way on, with flights and without, and none has the page of today', async () => {
  for (const at of LISTS) for (const flights of [true, false]) for (const kept of [null, booked]) {
    const b = await openBefore({ ...before('vamsysVatsim', kept), lists: airlineLists({ at, ...(at === 'limited' && { limit: extra.limit }), ...(at === 'notInUse' && { off: extra.off }), ...(!flights && { flights: [], fleet: null, readAt: null }) }) }), name = `${at}, ${flights ? 'flights' : 'none'}, ${kept ? 'chosen' : 'open'}`;
    assert.ok(words(b).length > 5, name);
    assert.ok(waysOn(b) > 0, name);
    // A list that asks for the pilot has no Dispatch, and one that can't be read leaves the booking to them.
    if (['signedOut', 'chooseAirline', 'robotCheck', 'noticesFirst'].includes(at)) assert.ok(!dispatch(b), name);
    else if (!flights && ['unreadable', 'noAnswer', 'noWindow', 'limited', 'notInUse'].includes(at)) assert.ok(!dispatch(b).disabled, name);
    b.end();
  }
});

test('NOTAMs to read: their number, one button in the place of Dispatch, and nothing starts once they are read', async () => {
  for (const [notices, text1, text2] of [[3, '3 NOTAMs', 'them'], [1, '1 NOTAM', 'it'], [undefined, 'NOTAMs', 'them']] as const) for (const flights of [true, false]) {
    const b = await openBefore({ ...before('vamsysVatsim', booked), lists: airlineLists({ at: 'noticesFirst', notices, ...(!flights && { flights: [], fleet: null, readAt: null }) }) });
    assert.equal(words(b), `vAMSYS has ${text1} you must read first. Read ${text2} there, then press Dispatch.`);
    assert.deepEqual(labels(b), ['Open the NOTAMs']);
    assert.doesNotMatch(b.page.find('.wl-app-shell__stage').textContent!, /sign in|signed out|know this page/i);
    b.end();
  }
  const view = caseViews.notices(), b = await openBefore(view);
  Object.assign(view.lists, airlineLists());
  b.page.update({ ...view.snapshot, lists: { version: 'v2', at: 'ready' } as never });
  await tick(); await tick();
  assert.deepEqual([labels(b), dispatch(b)?.disabled, b.starts().length], [['Dispatch'], false, 0]);
  b.end();
  // A jumpseat that waits for the same has said it already.
  const j = await openBefore(jumpsTo('noticesFirst', { notices: 2 }, { at: 'noticesFirst', notices: 2 }));
  assert.equal(text(j, '.wl-sentence__words, .wl-page-before__under').split('vAMSYS has 2 NOTAMs you must').length, 2);
  assert.deepEqual(labels(j), ['Open the NOTAMs']);
  j.end();
});

test('"Fly with" has each airline once in every state of a switch, and no value where none is known to be current', async () => {
  for (const at of [null, ...SWITCHES]) for (const now of ['a1', 'a2', null] as const) for (const list of ['ready', 'noticesFirst'] as const) {
    const airline = { ...twoAirlines(now), ...(at && { switch: { at, name: 'Sample Air' } }) }, b = await openBefore({ ...before('vamsysVatsim'), lists: airlineLists({ at: list, notices: 3, airline }) }), name = `${at}, ${now}, ${list}`;
    const box = b.boxOf('fly.pick.way');
    assert.equal(/Example Air|Sample Air|Your airline/.test(box.textContent!), now !== null, name);
    if (at !== 'working') {
      b.page.click(box);
      await tick();
      const all = b.options().map((o) => o.textContent!);
      for (const one of ['Example Air', 'Sample Air']) assert.equal(all.filter((o) => o.includes(one)).length, 1, name);
      assert.equal(all.filter((o) => o.includes('3 NOTAMs to read')).length, list === 'noticesFirst' && now ? 1 : 0, name);
    }
    b.end();
  }
});

test('after a switch with no look for a booking that is said, with both names, and nothing says there is none', async () => {
  const b = await openBefore(caseViews.switchedUnlooked());
  assert.match(text(b, '.wl-page-before__under'), /vAMSYS now has you at Sample Air\. wayPoint doesn't know if a booking is open at Example Air\./);
  assert.doesNotMatch(b.page.find('.wl-app-shell__stage').textContent!, /No booking/);
  assert.ok(['fly.lists.aircraft', 'fly.pick.craft'].every((p) => /Choose/.test(b.boxOf(p).textContent!)));
  b.end();
});

test('risk 3: every state of an aircraft list that asks for the pilot is seen too', async () => {
  for (const at of ['signedOut', 'chooseAirline', 'robotCheck'] as const) {
    const lists = airlineLists(), b = await openBefore({ ...before('vamsysVatsim', booked), lists: { ...lists, fleet: { ...lists.fleet!, at } } });
    assert.deepEqual([labels(b), !!dispatch(b)], [[at === 'signedOut' ? 'Sign in' : 'Open the window'], false], at);
    b.end();
  }
});

test('risks 1, 3 and 5: every state of the jumpseat has the words and the presses of today, and only done is drawn as done', async () => {
  for (const at of JUMPS) {
    const view = jumpsTo(at, { says: 'Example words.' }), b = await openBefore(view), row = activities['act.jumpseat'] as { done: readonly string[] };
    const of = jumpseatSays(view.snapshot.jumpseat!, 'XEXD', 'Example Air', view.snapshot.now), all = `${words(b)} ${text(b, '.wl-page-before__under')}`;
    assert.ok(all.includes(`${of.words}${of.as ?? ''}`.replace('{airline}', 'vAMSYS').replaceAll('*', '').replace(/\.$/, '').trim()), `${at}: ${all}`);
    const shown = b.page.all('.wl-app-shell__side button, .wl-page-before__under button').map((e) => e.textContent!.trim());
    for (const p of of.presses) assert.ok(shown.includes(p.words), `${at}: ${p.words} in ${shown.join(', ')}`);
    assert.ok(waysOn(b) > 0 || at === 'reading' || at === 'noAnswer', at);
    // While the core is at it, or waits for the pilot, no flight is started beside it.
    assert.equal(!!dispatch(b) && !dispatch(b).disabled && ['working', 'reading', 'noAnswer', 'signedOut', 'chooseAirline', 'robotCheck', 'noticesFirst'].includes(at), false, at);
    assert.ok(!steps(b).some((x) => /^You are at.*done/.test(x)) || row.done.includes(at), at);
    b.end();
  }
});

test('the steps of the jumpseat move with the core: at work, read, there', async () => {
  const at = async (view: BeforeView) => { const b = await openBefore(view), out = [steps(b).map((x) => x.replace(/^.*, /, '')), b.page.all('.wl-line-node')[0]?.getAttribute('data-state')]; b.end(); return out; };
  assert.deepEqual((await at(jumpsTo('working')))[0], ['at work', 'to come', 'to come']);
  assert.deepEqual((await at(jumpsTo('reading')))[0], ['done', 'at work', 'to come']);
  assert.deepEqual((await at(jumpsTo('done', {}, { at: 'reading' })))[0], ['done', 'done', 'done']);
  for (const no of ['notDone', 'refused', 'unknown', 'notPressed'] as const) assert.deepEqual((await at(jumpsTo(no)))[0], [], no);
});

test('risk 1: with a booking open nothing starts a jumpseat, in no state of it and wherever the aircraft stands', async () => {
  for (const at of [null, ...JUMPS]) for (const listed of ['ready', 'reading', 'noAnswer'] as const) {
    const open = { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXD' }, view = at ? jumpsTo(at, {}, { open, at: listed }) : away({ open, at: listed });
    view.snapshot.found = foundViews.planUnread().snapshot.found;
    const b = await openBefore(view), name = `${at}, ${listed}`;
    const starts = b.page.all<HTMLButtonElement>('[data-press="fly.jumpseat.other"], [data-press="fly.pick.jumpseat"], [data-press="fly.jumpseat"]').filter((e) => !/did not go through/.test(e.textContent!));
    assert.deepEqual(starts.map((e) => e.textContent), [], name);
    assert.ok(!dispatch(b), `${name}: no booking beside it`);
    b.end();
  }
});

test('the jumpseat goes to the exact airport, by the request of today, once; "It did not go through" says so and no more', async () => {
  const b = await openBefore(caseViews.jump());
  assert.equal(words(b), 'Example Air has you at XEXD, your aircraft is at XEXA. No flight from XEXA in vAMSYS.');
  const [button] = side(b);
  b.page.click(button);
  await tick();
  assert.deepEqual(posts(b), [['/api/airline/jumpseat', { icao: 'XEXA', notThrough: false }]]);
  b.end();
  const n = await openBefore(jumpsTo('noAirport'));
  await press(n, 'It did not go through');
  assert.deepEqual(posts(n), [['/api/airline/jumpseat', { icao: 'XEXA', notThrough: true }]]);
  n.end();
  const other = await openBefore(caseViews.jump());
  await press(other, 'Another airport');
  assert.ok(!dispatch(other));
  await other.typed('fly.pick.jumpseat', 'XEXC');
  assert.deepEqual(posts(other), [], 'choosing sends nothing');
  assert.equal(labels(other)[0], 'Jumpseat to XEXC');
  other.page.click(side(other)[0]);
  await tick();
  assert.deepEqual(posts(other), [['/api/airline/jumpseat', { icao: 'XEXC', notThrough: false }]]);
  other.end();
});

test('an airport near the aircraft is not another one, and a position of an earlier session is none', async () => {
  for (const change of [(s: Snapshot) => { s.offer!.near = ['XEXA', 'XEXD']; }, (s: Snapshot) => { s.sim.mainMenu = true; }]) {
    const view = away();
    change(view.snapshot);
    const b = await openBefore(view);
    assert.ok(!/your aircraft is at/.test(words(b)), words(b));
    assert.equal(b.page.all('[data-press="fly.jumpseat"]').length, 0);
    b.end();
  }
});

test('risk 2: after an unclear answer wayPoint only looks, and nothing on the page asks for a booking', async () => {
  const { dispatchViews } = await import('../../testing/dispatchViews.ts');
  const views = { unsure: 'Look for the booking', looked: 'Look for the booking', lookedAt: 'Look at vAMSYS', pageUnknown: 'Look at vAMSYS', refused: 'Look at vAMSYS', lookHeld: 'Do the security check', earlier: 'Look for the booking', earlierLooked: 'Look for the booking', earlierLookedAt: 'Look at vAMSYS',
    inOwnBrowser: 'Look at vAMSYS', locked: 'Try again', unread: 'Look at vAMSYS' } as const;
  for (const [view, button] of Object.entries(views) as [keyof typeof views, string][]) {
    const { page, sent, end } = await openLine(dispatchViews[view]()[0]);
    const [first, ...more] = [...page.all<HTMLButtonElement>('.wl-app-shell__side button'), ...page.all<HTMLButtonElement>('.wl-step-note__outs button')], labels = [first, ...more].map((e) => e.textContent!.trim());
    assert.equal(labels[0], button, view);
    assert.equal(new Set(labels).size, labels.length, `${view}: a button twice: ${labels}`);
    // The word that ends the press is there where a look has ended or none can be made, and is never the filled button.
    assert.equal(labels.includes('No booking there'), !['unsure', 'earlier', 'locked'].includes(view), view);
    // What the tracker does with a booking helps nobody while it is not known whether there is one.
    assert.doesNotMatch(document.body.textContent!, /flies your oldest open booking/, view);
    assert.ok(more.every((e) => !e.className.includes('wl-button') || /quiet|link/.test(e.className)));
    // The values stay to be copied, without the press that books.
    page.click(page.all<HTMLButtonElement>('[data-press="dis.values"]')[0]);
    const all = document.body.textContent!;
    assert.match(all, /Off blocks|Departure/);
    assert.doesNotMatch(all, /Then press|[Pp]ress Create Booking|Book it for me|Choose the flight|book there/);
    assert.deepEqual(sent, []);
    end();
  }
});

test('no other airline is offered while a booking is open, and the ways without one are', async () => {
  const airline: AirlineLists['airline'] = { name: 'Example Air', from: 'select', choices: 2, list: [{ id: 'a1', name: 'Example Air', prefix: 'XEA', current: true }, { id: 'a2', name: 'Sample Wings', prefix: 'XWS', current: false }] }, b = await openBefore({ ...foundViews.routeUnread(), lists: airlineLists({ open: { from: null, to: null, listName: '<img onerror=x>', listCode: null }, airline }) });
  b.page.click(b.boxOf('fly.pick.way'));
  await tick();
  assert.ok(!b.options().some((o) => /Sample Wings/.test(o.textContent!)));
  assert.ok(b.options().some((o) => /My own route/.test(o.textContent!)));
  b.end();
});

test('each other press sends what today sends: a sign-in, the window, the report, the plan and the site', async () => {
  const wants: [keyof typeof caseViews, string, unknown[]][] = [
    ['signedOut', 'Sign in', [['/api/sessions/vamsys/sign-in', null]]], ['asks', 'Open the window', [['/api/airline/show', null]]], ['notices', 'Open the NOTAMs', [['/api/airline/notices', null]]], ['jumping', 'Show the window', [['/api/airline/show', null]]],
    ['unsent', "It's sent", [['/api/flights/example-9/report/sent', null]]], ['unsent', 'Finish without it', [['/api/flights/example-9/done', { without: true }]]], ['unsent', 'Open Pegasus', [['/api/flights/example-9/pegasus/open', null]]], ['unsentOff', "It's sent", [['/api/flights/example-9/report/sent', null]]], ['byHand', 'Open vAMSYS', [['/api/airline/open', null]]], ['jumpFailed', 'Try again', [['/api/airline/jumpseat', { icao: 'XEXA', notThrough: false }]]],
  ];
  for (const [view, label, want] of wants) {
    const b = await openBefore(caseViews[view]());
    await press(b, label);
    assert.deepEqual(posts(b).map(([url, body]) => [url, body && Object.keys(body as object).length ? body : null]), want, view);
    b.end();
  }
});

test("another plan of the planner's: nothing starts before the pilot has chosen, and both ways lead on", async () => {
  for (const [label, to] of [['Generate a new plan', null], ['Fly that plan', 'XEXC']] as const) {
    const b = await openBefore(caseViews.otherPlan());
    assert.equal(words(b), "SimBrief's latest plan is XEXA to XEXC.");
    assert.ok(!dispatch(b));
    assert.match(text(b, '.wl-page-before__under'), /Made 09:40Z/);
    assert.ok(!/XEXC/.test(text(b, '.wl-page-before__under')), 'the route is said once');
    await press(b, label);
    assert.ok(!/latest plan is/.test(words(b)));
    if (to) { await press(b, 'Dispatch'); assert.deepEqual(b.starts().map((x) => [x.from, x.to, x.planId]), [['XEXA', to, 'p2']]); }
    b.end();
  }
});

const UNLISTED: [string, Partial<AirlineLists>][] = [['unreadable', { at: 'unreadable', readAt: null, flights: [], fleet: null, from: null }], ['silent', { at: 'noAnswer', readAt: null, flights: [], fleet: null, from: null }], ['no window', { at: 'noWindow', readAt: null, flights: [], fleet: null, from: null }]];
test('risks 1 and 3: a jumpseat is said also where the list can not be read: it holds Dispatch while it works or waits for the pilot, and nothing starts one', async () => {
  for (const at of JUMPS) for (const [name, lists] of UNLISTED) {
    const b = await openBefore(jumpsTo(at, { says: 'Example words.' }, lists)), view = jumpsTo(at, { says: 'Example words.' }), all = `${words(b)} ${text(b, '.wl-page-before__under')}`, of = `${at}, ${name}`;
    const said = jumpseatSays(view.snapshot.jumpseat!, null, 'Example Air', view.snapshot.now);
    assert.ok(all.includes(`${said.words}${said.as ?? ''}`.replace('{airline}', 'vAMSYS').replaceAll('*', '').replace(/\.$/, '').trim().slice(0, 25)), `${of}: ${all}`);
    assert.equal(!!dispatch(b), !['working', 'reading', 'noAnswer', 'signedOut', 'chooseAirline', 'robotCheck', 'noticesFirst'].includes(at), of);
    if (dispatch(b)) assert.ok(!dispatch(b).disabled, of);
    else assert.ok(!/Press Dispatch/.test(all), of);
    const shown = b.page.all<HTMLElement>('.wl-app-shell__side button, .wl-page-before__under button');
    for (const p of said.presses.filter((x) => !['jumpseat', 'another'].includes(x.does))) assert.ok(shown.some((e) => e.textContent!.trim() === p.words), `${of}: ${p.words}`);
    assert.deepEqual(shown.filter((e) => /^fly\.(jumpseat|pick\.jumpseat)/.test(e.dataset.press!) && !/did not go through/.test(e.textContent!)).map((e) => e.textContent), [], of);
    assert.equal(b.page.all('[data-press="fly.lists.aircraft"], [data-press="fly.pick.craft"]').length, 0, `${of}: no box for a list that is not there`);
    b.end();
  }
});

test('signed out by now: what became of the jumpseat is still said, and nothing starts another', async () => {
  for (const at of JUMPS.filter((x) => !['working', 'signedOut', 'chooseAirline', 'robotCheck', 'reading', 'noAnswer', 'noticesFirst'].includes(x))) {
    const view = jumpsTo(at, { says: 'No seat.' });
    Object.assign(view.snapshot, { sessions: { ...view.snapshot.sessions, vamsys: 'signedOut' } });
    const b = await openBefore(view);
    assert.equal(words(b), "You're signed out of vAMSYS.");
    const said = jumpseatSays(view.snapshot.jumpseat!, 'XEXD', 'Example Air', view.snapshot.now), under = text(b, '.wl-page-before__under');
    assert.ok(under.includes(`${said.words}${said.as ?? ''}`.replaceAll('*', '')), `${at}: ${under}`);
    assert.equal(b.page.all('[data-press="fly.jumpseat"], [data-press="fly.jumpseat.other"]').filter((e) => !/did not go through/.test(e.textContent!)).length, 0, at);
    b.end();
  }
});

test('a jumpseat that waits for the pilot and a list that asks the same say it once, with one press', async () => {
  for (const at of ['signedOut', 'robotCheck', 'chooseAirline'] as const) for (const list of ['signedOut', 'robotCheck', 'chooseAirline'] as const) {
    const b = await openBefore(jumpsTo(at, {}, airlineLists({ at: list }))), under = text(b, '.wl-page-before__under'), same = at === list || (at !== 'signedOut' && list !== 'signedOut');
    assert.equal(/You're signed out of|asks whether|asks which/.test(under), !same, `${at}, ${list}: ${under}`);
    assert.equal(b.page.all('.wl-app-shell__side button, .wl-page-before__under button').filter((e) => /^fly\.(signIn|lists\.show)$/.test((e as HTMLElement).dataset.press!)).length, same ? 1 : 2, `${at}, ${list}`);
    assert.ok(!dispatch(b), at);
    b.end();
  }
});

test('nothing hides behind a case that holds: a booking behind a sign-in or a question, the last flight behind an unknown way', async () => {
  const open = { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXB' };
  for (const at of ['signedOut', 'robotCheck', 'chooseAirline'] as const) {
    const b = await openBefore({ ...foundViews.planUnread(), lists: airlineLists({ at, open }) });
    assert.deepEqual([b.said().includes('You have a booking, XEXA to XEXB.'), labels(b)], [true, ['Another flight', 'Fly this booking']], at);
    assert.ok(!dispatch(b), at);
    b.end();
  }
  const view = caseViews.unknownWay();
  Object.assign(view.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', stillConnected: 'XAMPLE1' });
  const b = await openBefore(view);
  assert.match(text(b, '.wl-page-before__under'), /The report for XAMPLE9 was not seen as sent\..*It's sent.*XAMPLE1 is still connected\./);
  assert.deepEqual([labels(b), !!dispatch(b)], [[], false]);
  b.end();
});

/** The presses at the side with their kinds. */
const kinds = (b: Open) => side(b).map((e) => [e.textContent!.trim(), /wl-button--(\w+)|data-kind="(\w+)"/.exec(e.outerHTML)?.slice(1).find(Boolean) ?? 'filled']);

test('an unsent report: looking in its tracker is the filled button, Dispatch the quiet one that still works, and "It\'s sent" the quietest', async () => {
  const b = await openBefore(caseViews.unsent());
  assert.deepEqual([words(b), kinds(b)], ['The report for XAMPLE9 was not seen as sent. Look in Pegasus before you fly.', [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link'], ['Dispatch', 'quiet']]]);
  await press(b, 'Dispatch');
  assert.equal(b.starts().length, 1);
  b.end();
  // "It's sent" ends the reminder: Dispatch is the filled one again.
  const s = await openBefore(caseViews.unsent());
  s.page.update({ ...caseViews.unsent().snapshot, unsentReport: undefined, unsentReportFlight: undefined, unsentReportTracker: undefined, lists: { version: 'v1', at: 'ready' } as never });
  await tick();
  assert.deepEqual(kinds(s), [['Dispatch', 'filled']]);
  s.end();
});

test('several unsent reports: one line with their count and the newest, "It\'s sent" answers that one, and a double click no other', async () => {
  const view = caseViews.unsentSeveral(), b = await openBefore(view), now = (more: Partial<Snapshot>) => ({ ...view.snapshot, lists: { version: 'v1', at: 'ready' } as never, ...more });
  assert.deepEqual([words(b), kinds(b)], ['Report 1 of 5 was not seen as sent: XAMPLE9, 9 Jun. Look in Pegasus before you fly.', [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link'], ['Dispatch', 'quiet']]]);
  const answers = () => b.sent.filter((x) => /report\/sent/.test(x.url)), clock = Date.now;
  try {
    let at = 1000;
    Date.now = () => at;
    await press(b, "It's sent");
    const next = now({ unsentReportFlight: 'example-8', unsentReportCount: 2, unsentReportAt: undefined });
    await answers()[0].answer(next);
    b.page.update(next);
    await tick();
    assert.match(words(b), /^Report 1 of 2 was not seen as sent: XAMPLE9\. /);
    at += 200;
    await press(b, "It's sent");
    await press(b, 'Finish without it');
    assert.deepEqual(answers().map((x) => x.url), ['/api/flights/example-9/report/sent']);
    at += 800;
    await press(b, "It's sent");
    assert.deepEqual(answers().map((x) => x.url), ['/api/flights/example-9/report/sent', '/api/flights/example-8/report/sent']);
  } finally { Date.now = clock; }
  b.page.update(now({ unsentReport: '', unsentReportCount: 2, unsentReportAt: undefined }));
  await tick();
  assert.match(words(b), /^Report 1 of 2 was not seen as sent\. /);
  b.end();
});

test('after flying on, the reminder says whether Submit was pressed, and "Finish without it" waits until the press is over', async () => {
  const pressed = 'wayPoint pressed Submit. Look in Pegasus whether it was sent.';
  for (const [unsentReportStands, says, without] of [['goes', pressed, false], ['maybe', pressed, true], ['notSent', 'It is not sent yet. Send it in Pegasus.', true]] as const) {
    const view = caseViews.unsent(), b = await openBefore({ ...view, snapshot: { ...view.snapshot, unsentReportStands } });
    assert.deepEqual([words(b), labels(b)], [`The report for XAMPLE9 was not seen as sent. ${says}`, ['Open Pegasus', 'Dispatch', "It's sent", ...(without ? ['Finish without it'] : [])]]);
    b.end();
  }
});

test('the report of a flight that ended elsewhere: the pilot sends it, and why', async () => {
  const b = await openBefore(caseViews.unsentElsewhere());
  assert.deepEqual([words(b), labels(b)], ['The report for XAMPLE9 was not seen as sent. That flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.', ['Open Pegasus', "It's sent", 'Finish without it', 'Dispatch']]);
  b.end();
});

test('C3-R2: without a tracker that can be opened there is no button for it, and Dispatch stays the filled one', async () => {
  const b = await openBefore(caseViews.unsentOff());
  assert.deepEqual([words(b), kinds(b)], ['The report for XAMPLE9 was not seen as sent. Look in Pegasus before you fly.', [["It's sent", 'link'], ['Finish without it', 'link'], ['Dispatch', 'filled']]]);
  assert.equal(b.page.all('[data-press="fly.openTracker"]').length, 0);
  b.end();
});

test('C3-R2: the button and the sentence name the tracker of that flight, not today\'s', async () => {
  const view = caseViews.unsent(), c = wholeCatalogue();
  c.plugins.push({ ...c.plugins.find((p) => p.id === 'pegasus')!, id: 'othertracker', name: 'Other {airline}<b>' });
  c.page!.about.push({ id: 'othertracker', role: 'tracker' });
  act(() => pageTools.learn(c));
  Object.assign(view.snapshot, { unsentReportTracker: 'othertracker' });
  const b = await openBefore(view);
  assert.match(words(b), /Look in Other \{airline\}<b> before you fly\./);
  assert.equal(labels(b)[0], 'Open Other {airline}<b>');
  b.end();
});

test('an unsent report: one filled button at most, whatever stands beside it', async () => {
  const chosen = caseViews.unsent, nothing = () => { const v = before('vamsysVatsim'); Object.assign(v.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' }); return v; };
  const wants: [string, BeforeView, string[][]][] = [
    ['nothing chosen', nothing(), [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link']]],
    ['nothing chosen and an app off', switchedOff(nothing(), ['vpilot']), [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link']]],
    ['an app off', switchedOff(chosen(), ['vpilot']), [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link'], ['Dispatch', 'quiet']]],
  ];
  for (const [name, view, want] of wants) { const b = await openBefore(view); assert.deepEqual(kinds(b), want, name); b.end(); }
  // Without the reminder the app that is off has its words and its way.
  const b = await openBefore(switchedOff(before('vamsysVatsim', { ...booked }), ['vpilot']));
  assert.match(words(b), /Switch it on in Settings/);
  assert.deepEqual(kinds(b), [['Dispatch', 'filled'], ['Go to Plugins', 'link']]);
  b.end();
  // The jumpseat is a filled button too.
  const jump = await openBefore(switchedOff(away(), ['vpilot']));
  assert.deepEqual(kinds(jump).filter(([, kind]) => kind === 'filled'), [['Jumpseat', 'filled']]);
  jump.end();
});

test('a button that is named is in the view, in every case with an unsent report, with its tracker and without', async () => {
  const reads: ListsAt[] = ['unreadable', 'noAnswer', 'noWindow', 'limited', 'notInUse', 'ready', 'signedOut', 'robotCheck'], none = { readAt: null, flights: [], fleet: null, from: null }, open = { from: null, to: null, listName: null, listCode: null };
  const views: Record<string, () => BeforeView> = { ...caseViews, 'books alone': () => before('vamsysVatsim', null, {}, { bookForMe: false }), 'an app off': () => switchedOff(before('vamsysVatsim'), ['vpilot']), 'the network off': () => switchedOff(before('vamsysVatsim'), ['vatsim']), 'free': () => before('justFly') };
  for (const at of reads) { views[`list ${at}`] = () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at, ...none }) }); views[`list ${at}, booked`] = () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at, ...none, open }) }); }
  for (const at of JUMPS) views[`jumpseat ${at}, unread`] = () => jumpsTo(at, {}, { at: 'unreadable', ...none });
  let named = 0;
  for (const [name, view] of Object.entries(views)) for (const tracker of ['pegasus', undefined]) {
    const v = view();
    Object.assign(v.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: tracker });
    const b = await openBefore(v), of = `${name}, ${tracker}`, said = `${words(b)} ${text(b, '.wl-page-before__under')}`;
    const there = b.page.all<HTMLButtonElement>('.wl-app-shell__stage button').filter((e) => !e.disabled).map((e) => e.textContent!.trim());
    assert.match(said, /not seen as sent/, of);
    if (/Press Dispatch/.test(said)) { named++; assert.ok(there.includes('Dispatch'), `${of}: ${there.join(', ')}`); }
    if (/Open vAMSYS shows/.test(said)) assert.ok(there.includes('Open vAMSYS'), of);
    assert.equal(there.includes('Open Pegasus'), !!tracker, of);
    assert.ok(kinds(b).filter(([, kind]) => kind === 'filled').length <= 1, of);
    b.end();
  }
  assert.ok(named > 10, `${named}`);
  // With the reminder in front it is the start the pilot who books alone has without it.
  const v = caseViews.byHand();
  Object.assign(v.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', unsentReportTracker: 'pegasus' });
  const b = await openBefore(v);
  assert.deepEqual(kinds(b), [['Open Pegasus', 'filled'], ["It's sent", 'link'], ['Finish without it', 'link'], ['Dispatch', 'quiet']]);
  await press(b, 'Dispatch');
  assert.deepEqual(b.starts(), [{ scenario: 'vamsysVatsim', from: '', to: '', asks: true }]);
  b.end();
});

test('the tracker that can not be opened is said, and the reminder keeps its presses', async () => {
  const b = await openBefore(caseViews.unsent());
  await press(b, 'Open Pegasus');
  await b.sent.find((x) => /pegasus\/open/.test(x.url))!.answer({ error: { message: "Pegasus's window is hidden: open it from its tray icon.", code: 'tool-hidden' } }, 409);
  await tick();
  assert.match(words(b), /^Pegasus's window is hidden: open it from its tray icon\./);
  assert.deepEqual(labels(b), ['Open Pegasus', "It's sent", 'Finish without it', 'Dispatch']);
  b.end();
});

test('risk 7: a way this page does not know is named so, is no free flight, and has no Dispatch until another one is chosen', async () => {
  for (const known of [false, true]) {
    if (known) { const c = wholeCatalogue(); c.page!.scenarios.push({ id: 'sampleWay', tools: ['x'], asks: {} }); act(() => pageTools.learn(c)); }
    const b = await openBefore(caseViews.unknownWay());
    assert.match(words(b), /^wayPoint doesn't know this way of flying yet\./);
    assert.deepEqual([labels(b), b.value('fly.pick.way')], [[], 'Choose']);
    assert.equal(b.boxOf('fly.pick.way').dataset.need, 'true', 'the way on is lit');
    assert.equal(b.page.all('.wl-select-box').length, 1);
    b.page.click(b.boxOf('fly.pick.way'));
    await tick();
    assert.deepEqual(b.options().map((o) => o.querySelector('.wl-select-box__text')!.textContent), ['Example Air', 'My own route', 'Free flight']);
    assert.deepEqual(b.starts(), []);
    b.end();
  }
});

test('the pilot books alone: Dispatch sends what the page of today sends, with no flight chosen', async () => {
  for (const view of [caseViews.byHand(), before('vamsysOffline', null, {}, { bookForMe: false })]) {
    const b = await openBefore(view);
    await press(b, 'Dispatch');
    assert.deepEqual(b.starts(), [{ scenario: view.snapshot.setup.featured, from: '', to: '', asks: true }]);
    b.end();
  }
});

test('an account that is missing leads to its place in Settings, for each way that needs one', async () => {
  for (const [way, more, says] of [['vamsysVatsim', { airline: 'none' }, 'vAMSYS'], ['simbriefOffline', { simbrief: 'none' }, 'SimBrief'], ['simbriefVatsim', { vatsim: 'none' }, 'VATSIM']] as const) {
    const b = await openBefore(before(way, null, {}, more as never));
    assert.deepEqual([words(b), labels(b)], [`${says} is not set up yet.`, ['Add it in Settings']]);
    b.end();
  }
});

test('what is not in front is said under the boxes with its press, and nothing hides behind a case', async () => {
  const view = away();
  Object.assign(view.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9', stillConnected: 'XAMPLE1' });
  const b = await openBefore(view), under = text(b, '.wl-page-before__under');
  assert.match(words(b), /^The report for XAMPLE9/);
  assert.match(under, /XAMPLE1 is still connected\..*Example Air has you at XEXD, your aircraft is at XEXA\./);
  assert.ok(b.page.all('.wl-page-before__under [data-press="fly.jumpseat"]').length === 1);
  b.end();
});

test('a press that is refused is said, and the case keeps its presses', async () => {
  const b = await openBefore(caseViews.unsent());
  await press(b, "It's sent");
  await b.sent.find((x) => /report\/sent/.test(x.url))!.answer({ error: { message: 'Not now.', code: 'x' } }, 409);
  await tick();
  assert.match(words(b), /^Not now\./);
  assert.ok(labels(b).includes("It's sent"));
  b.end();
});

test('every case comes and goes while the page stands: one look at the sign-in, one read of the airline, the same choices', async () => {
  Object.defineProperty(document, 'hasFocus', { value: () => true, configurable: true });
  const plain = before('vamsysVatsim', booked), b = await openBefore(plain), urls = (u: string) => b.asked().filter((x) => x === u).length;
  const cases: Partial<Snapshot>[] = [{ unsentReport: 'XAMPLE9' }, { stillConnected: 'XAMPLE1' }, { jumpseat: { at: 'working', icao: 'XEXA' } }, { jumpseat: { at: 'notPressed', icao: 'XEXA' } }, { sessions: { ...plain.snapshot.sessions, vamsys: 'signedOut' } as Snapshot['sessions'] }, { setup: { ...plain.snapshot.setup, airline: 'none' as never } }];
  for (const more of cases) {
    b.page.update(Object.assign(structuredClone(plain.snapshot), more));
    await tick(); await tick();
    assert.notEqual(words(b), 'Ready.', JSON.stringify(more));
    b.page.update(structuredClone(plain.snapshot));
    await tick(); await tick();
    assert.deepEqual([words(b), b.value('fly.lists.aircraft'), dispatch(b).disabled], ['Ready.', 'XAMPLE1', false], JSON.stringify(more));
  }
  assert.deepEqual([urls('/api/sessions/check'), urls('/api/airline/read')], [1, 1]);
  await press(b, 'Dispatch');
  assert.equal(b.starts().length, 1);
  b.end();
});

test('E9b.7: every outcome of a switch of the airline is said, also beside a case', async () => {
  const list = [{ id: 'a1', name: 'Example Air', prefix: 'XEA', current: true }, { id: 'a2', name: 'Sample Wings', prefix: 'XWS', current: false }];
  for (const at of SWITCHES) {
    const airline = { name: 'Example Air', from: 'select' as const, choices: 2, list, switch: { at, name: 'Sample Wings' } }, seen: string[] = [];
    for (const view of [before('vamsysVatsim', booked), caseViews.unsent()]) { const b = await openBefore({ ...view, lists: airlineLists({ airline }) }); seen.push(`${words(b)} ${text(b, '.wl-page-before__under')}`); assert.ok(waysOn(b) > 0 || b.page.all('.wl-select-box').length > 1, at); b.end(); }
    const said = (await import('../../flyModel.ts')).airlineSays(airline).words;
    if (said) for (const one of seen) assert.ok(one.includes(said.replace(/\.$/, '')), `${at}: ${said} in ${one}`);
  }
});

test('risk 4: a name with markup is text: of an event, of the airline, of the callsign', async () => {
  const bad = '<img src=x onerror=alert(1)>', view: BeforeView = { ...before('vamsysVatsim', booked), events: events(bad), lists: airlineLists({ airline: { name: bad, from: 'select', choices: 1 } }) };
  Object.assign(view.snapshot, { stillConnected: bad });
  const b = await openBefore(view);
  assert.equal(document.querySelectorAll('img[src="x"], [onerror]').length, 0);
  assert.ok(text(b, '.wl-page-before__under').includes(`Focus airport, ${bad}, +50 points, 8 Jun to 14 Jun`), text(b, '.wl-page-before__under'));
  assert.ok(words(b).startsWith(`${bad} is still connected.`));
  b.page.click(b.boxOf('fly.lists.aircraft'));
  await tick();
  assert.match(b.options()[0].textContent!, /Focus \+50/);
  b.end();
});

test('risk 6: the cases name what the catalogue has, and a plain word where it has none', async () => {
  const old = /vAMSYS|SimBrief|VATSIM|vPilot|Pegasus/, view = (name: keyof typeof caseViews) => { const v = caseViews[name](); return v; };
  const invented = wholeCatalogue();
  const names: Record<string, string> = { airline: 'Example Crew', planner: 'Example Plans', network: 'Example Net', client: 'Example Client', tracker: '{planner}<b>' };
  for (const a of invented.page!.about) if (a.role && names[a.role]) { const name = names[a.role]; delete a.called; for (const x of [...invented.plugins, ...invented.page!.tiles]) if (x.id === a.id) x.name = name; }
  for (const catalogue of [invented, null, { ...wholeCatalogue(), page: { tiles: [], about: [], scenarios: [], asks: {} } }]) for (const name of Object.keys(caseViews) as (keyof typeof caseViews)[]) {
    act(() => pageTools.learn(catalogue as never));
    const b = await openBefore(view(name)), all = `${words(b)} ${labels(b).join(' ')} ${text(b, '.wl-page-before__under')} ${steps(b).join(' ')} ${text(b, '.wl-app-shell__boxes')}`;
    assert.ok(!old.test(all), `${name}: ${all}`);
    assert.ok(!/undefined|null|\{(airline|network|client)\}/.test(all), `${name}: ${all}`);
    b.end();
  }
});

test('the last flights stand under the first screen: three rows, a finished one opens its debrief, and what is not there is said', async () => {
  const b = await openBefore(beforeViews.recent()), rows = b.page.all('.wl-app-shell__below li');
  assert.deepEqual(rows.map((r) => !!r.querySelector('button')), [true, false, true]);
  assert.match(rows[1].textContent!, /XEXC to XEXB.*Ended incomplete/);
  b.end();
  // The second row is the incomplete one: a stopped flight is.
  for (const kinds of [
    [['returned', 'XEXB', /Turned back to XEXB/], ['stoppedInFlight', null, /Stopped in flight/], ['awayFromAirport', null, /Landed away from any airport/]],
    [['diverted', 'XEXC', /Diverted to XEXC/], ['stoppedAfterLanding', 'XEXB', /Stopped after landing at XEXB/]],
  ] as const) {
    const judged = beforeViews.recent();
    kinds.forEach(([kind, airport], i) => Object.assign(judged.snapshot.recent![i], { ended: { kind, airport } }));
    const told = await openBefore(judged), says = told.page.all('.wl-app-shell__below li');
    assert.deepEqual(says.map((r) => !!r.querySelector('button')), [true, true, true]);
    kinds.forEach(([, , said], i) => assert.match(says[i].textContent!, said));
    told.end();
  }
  // Without flights the words stand in the empty part under the line, and nothing is under the page: it does not scroll.
  for (const [value, says] of [[[], 'No flights yet.'], [null, 'Your flights file was not read.']] as const) {
    const view = before('vamsysVatsim');
    view.snapshot.recent = value as never;
    const one = await openBefore(view);
    assert.ok(text(one, '.wl-app-shell__free').includes(says));
    assert.equal(one.page.all('.wl-app-shell__below').length, 0);
    one.end();
  }
  assert.equal(recent.length, 4);
});

test('risk 2: while a Dispatch runs no press beside it sends anything, whatever case stands or comes', async () => {
  const signedOut = (v: BeforeView) => { Object.assign(v.snapshot, { sessions: { ...v.snapshot.sessions, vamsys: 'signedOut', simbrief: 'signedOut' } }); return v; };
  const jumps = Object.fromEntries(JUMPS.map((at) => [`jumpseat ${at}`, () => jumpsTo(at)]));
  const comes: Record<string, () => BeforeView> = { ...caseViews, 'two at once': () => { const v = away(); Object.assign(v.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9' }); return v; }, 'signed out twice': () => signedOut(before('vamsysVatsim', booked)), ...jumps };
  // From each view that can be dispatched, and from a plain one that changes into the case while it runs.
  for (const [name, view] of Object.entries(comes)) for (const inFront of [true, false]) {
    const start = inFront ? view() : before('vamsysVatsim', booked), b = await openBefore(start), go = dispatch(b);
    if (inFront && (!go || go.disabled || go.dataset.press !== 'fly.dispatch')) { b.end(); continue; }
    b.page.click(go);
    await tick();
    assert.equal(b.starts().length, 1, name);
    if (!inFront) { b.page.update(Object.assign(structuredClone(view().snapshot), { offer: structuredClone(start.snapshot.offer) })); await tick(); await tick(); }
    const was = posts(b).length;
    for (const press of [...document.querySelectorAll<HTMLButtonElement>('.wl-page-before__under button, .wl-app-shell__side button, .wl-page-before__ask button')]) { assert.ok(press.disabled, `${name}: ${press.textContent}`); b.page.click(press); }
    await tick();
    assert.equal(posts(b).length, was, name);
    b.end();
  }
});
test('risk 2: the wrong airport and an unsent report, then Dispatch: the jumpseat of the line is not sent after the start', async () => {
  const row = { to: 'XEXC', callsign: 'XAMPLE4', departs: '10:40' }, from = away({ fleet: { ...airlineLists().fleet!, flight: row, from: 'XEXD' } }), view = { ...before('vamsysVatsim', { to: 'XEXC', row, registration: 'XX-AAA' }), lists: from.lists };
  Object.assign(view.snapshot, { sim: from.snapshot.sim, unsentReport: 'XAMPLE9', unsentReportFlight: 'example-9' });
  const b = await openBefore(view), jump = () => b.page.all<HTMLButtonElement>('.wl-page-before__under [data-press="fly.jumpseat"]')[0];
  assert.ok(jump() && !jump().disabled);
  assert.deepEqual([b.value('fly.lists.aircraft'), b.value('fly.pick.craft'), dispatch(b).dataset.press], ['XAMPLE4', 'XX-AAA XTWN', 'fly.dispatch']);
  assert.ok(!dispatch(b).disabled);
  b.page.click(dispatch(b));
  await tick();
  assert.match(text(b, '.wl-page-before__under'), /your aircraft is at XEXA/, 'its words stay');
  b.page.click(jump());
  await tick();
  assert.deepEqual(posts(b).map(([url]) => url), ['/api/flights']);
  b.end();
});

test('a phone has every button of the wide page, the way to the tracker before Dispatch, and Dispatch stays the same button when it is pressed', async () => {
  const jumps = Object.fromEntries((['several', 'notPressed', 'noWindow'] as const).map((at) => [at, () => ({ ...jumpsTo(at), where: 'XEXC' })]));
  const shown = async (view: BeforeView, phone: boolean) => {
    media.phone = phone;
    const b = await openBefore(view);
    try { return labels(b); } finally { b.end(); media.phone = false; }
  };
  for (const [name, view] of Object.entries({ ...caseViews, ...jumps }) as [string, () => BeforeView][]) assert.deepEqual((await shown(view(), true)).sort(), (await shown(view(), false)).sort(), name);
  for (const view of Object.values(jumps)) assert.ok((await shown(view(), true)).includes('Dispatch'));
  assert.deepEqual((await shown(caseViews.unsentOwn(), true)), ['Open Pegasus', "It's sent", 'Finish without it', 'Dispatch']);
  media.phone = true;
  const b = await openBefore(caseViews.unsentOwn()), button = dispatch(b);
  try { await press(b, 'Dispatch'); assert.ok(button.isConnected); } finally { b.end(); media.phone = false; }
});
