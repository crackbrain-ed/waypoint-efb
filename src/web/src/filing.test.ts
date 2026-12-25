// "File the plan for me" and "Connect vPilot for me" as the page draws them.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { lineOf, openAccount, openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import type { PlanAsk, SetupView, Snapshot } from './state.ts';

after(close);

const tick = () => act(async () => {});
const nav = (page: Page, name: string) => page.click([...page.app.querySelectorAll('a')].find((a) => a.textContent === name)!);
const labels = (page: Page) => page.all('.ol-ask__actions button:not([aria-controls])').map((b) => b.textContent);

/** Flows with the airline flight on VATSIM picked, and vPilot's line open. */
async function vPilotLine(setup: SetupView): Promise<Page> {
  const page = render(load('start-empty'), { setup });
  await openFlows(page);
  page.click(page.button('Change vPilot'));
  await tick();
  return page;
}
const pluginSays = (page: Page) => page.text('.wp-flow-step__panel > .wp-conn__quiet');

test('both switches post to their own routes', async () => {
  // VATSIM's is the line's own; vPilot's own switch starts it, so connecting is in the opened line.
  for (const [which, where, route] of [['VATSIM', '.wp-flow-step__control', 'vatsim/window'], ['vPilot', '.wp-flow-step__panel', 'vpilot/connect']] as const) {
    const page = await vPilotLine({ ...loadSetup('connections'), vatsim: 'saved', vatsimId: '9000001', fileForMe: true });
    const toggle = lineOf(page, which).querySelector(`${where} [role="switch"]`)!;
    assert.equal(toggle.getAttribute('aria-checked'), 'true');
    page.click(toggle);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), [route, { on: false }]);
    page.unmount();
  }
});

test("the vPilot line says where its plugin stands, also when vPilot isn't found", async () => {
  for (const [state, said] of [
    ['ready', /plugin is in vPilot/], ['nextStart', /from vPilot's next start/], ['waits', /once vPilot has closed/],
    ['leftOut', /holds no vPilot plugin/], ['notFound', /can't find vPilot/], ['foreign', /leaves it alone/], ['failed', /couldn't change/],
  ] as const) {
    const view = loadSetup('connections');
    const page = await vPilotLine({ ...view, vPilot: { on: true, state }, detected: view.detected.filter((d) => d.id !== 'vpilot') });
    assert.match(pluginSays(page), said);
    page.unmount();
  }
});

test('the vPilot line says that vPilot still runs the older plugin, in place of where the new one stands', async () => {
  const view = loadSetup('connections');
  const page = await vPilotLine({ ...view, vPilot: { on: true, state: 'waits', older: true } });
  assert.equal(pluginSays(page), "vPilot still runs wayPoint's older plugin. ATC messages start after vPilot's next start.");
  page.unmount();
});

test('a signed-out VATSIM shows on its row with a Sign in', async () => {
  const snapshot = load('start-empty');
  snapshot.sessions = { vatsim: 'signedOut' };
  const page = render(snapshot, { setup: { ...loadSetup('connections'), vatsim: 'saved', vatsimId: '9000001' } });
  await openAccount(page, 'VATSIM');
  page.click(page.button('Sign in to VATSIM'));
  assert.deepEqual(page.signIns, ['vatsim']);
  page.unmount();
});

/** The filing ask while wayPoint files in its own window. */
function filing(window: PlanAsk['window'], more: Partial<PlanAsk> = {}, airline = false): Snapshot {
  const s = load('vatsim-submit');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'submitFiling')!, { window, ...more });
  if (airline) s.flight!.start!.scenario = 'vamsysVatsim';
  return s;
}

test('every button of an ask is the same size, and the one to press now is the only filled one', () => {
  const booking = (window: PlanAsk['window'], more: Partial<PlanAsk> = {}) => {
    const s = load('vamsys-window-stopped');
    Object.assign(s.flight!.asks!.find((a) => a.id === 'makePlan')!, { window, open: undefined, ...more });
    return s;
  };
  const simbrief = (more: Partial<PlanAsk>) => {
    const s = load('plan-sign-in');
    Object.assign(s.flight!.asks!.find((a) => a.id === 'makePlan')!, more);
    return s;
  };
  for (const [snapshot, filled] of [
    [filing('waiting', { open: 'Do the security check' }, true), 'Do the security check'],

    [filing('working', {}, true), null],
    [load('vamsys-submit'), 'File it myself'],
    [booking('stopped', { open: 'Choose the flight', canRetry: true }), 'Choose the flight'],
    [booking('stopped', { canRetry: true }), 'Try again'],
    [booking('working'), null],
    [booking('booked'), null],
    [booking('booked', { reads: true }), "I've booked it"],
    [simbrief({}), 'Sign in to SimBrief'],
    [simbrief({ open: undefined }), "I've generated it"],
    [simbrief({ window: 'working', open: undefined }), null],
    [load('plan-make'), 'Fill in SimBrief'],
    [load('vamsys-pegasus-amber'), 'Open Pegasus'],
  ] as const) {
    const page = render(snapshot);
    const buttons = page.all('.ol-ask__actions > button, .ol-ask__actions > .wp-anchor > button');
    assert.deepEqual(buttons.filter((b) => b.className.includes('--primary')).map((b) => b.textContent), filled ? [filled] : []);
    // The filled one stands last, and while wayPoint works only the skip is left.
    if (filled) assert.equal(buttons.at(-1)!.textContent, filled);
    else assert.equal(buttons.length, 1);
    for (const b of buttons) assert.deepEqual([...b.classList].filter((c) => c !== 'wp-button--primary' && c !== 'wp-button--ghost'), ['wp-button', 'wp-button--sm']);
    page.unmount();
  }
});

test('still connected under another callsign: nothing to open, the ways round only, none filled', () => {
  const line = 'You are still connected as WPT101. Disconnect in vPilot: wayPoint files after that.';
  const page = render(filing('waiting', { open: undefined, line }));
  assert.match(page.text('.ol-step__now'), /You are still connected as WPT101\. Disconnect in vPilot: wayPoint files after that\./);
  assert.deepEqual(labels(page), ['File it myself', 'Skip filing']);
  assert.equal(page.all(':is(.ol-ask, .ol-step__ask) .wp-button--primary').length, 0);
  page.unmount();
});

test('the filing ask has no button to open anything while wayPoint works', () => {
  const page = render(filing('working', { line: 'wayPoint is filing your plan.' }));
  assert.deepEqual(labels(page), ['Skip filing']);
  assert.equal(page.all(':is(.ol-ask, .ol-step__ask) .wp-button--primary').length, 0);
  assert.doesNotMatch(page.text(':is(.ol-ask, .ol-step__ask)'), /after Submit|press Submit/);
  page.unmount();
});

test('a sign-in and a stop have the words of the core on their button', () => {
  for (const [window, words] of [['waiting', 'Sign in to VATSIM'], ['stopped', 'Look at the form']] as const) {
    const page = render(filing(window, { open: words }));
    page.click(page.button(words));
    assert.deepEqual(page.planned, [{ type: 'filingOpen' }]);
    page.unmount();
  }
});

test('a stopped filing gives the values to copy, and an airline flight may file by itself', () => {
  const s = filing('stopped', { open: 'Look at the form' }, true);
  s.flight!.network!.filing = { ...s.flight!.network!.filing, canOpen: true, copy: [{ name: 'callsign', value: 'XAMPLE1' }, { name: 'route', value: 'XAAAB XAAAC' }] };
  const page = render(s);
  assert.deepEqual(page.all('.ol-ask__copy button').map((b) => b.getAttribute('aria-label')), ['Copy callsign XAMPLE1', 'Copy route XAAAB XAAAC']);
  page.click(page.button('Other ways'));
  page.click(page.button('File it myself'));
  assert.deepEqual(page.planned, [{ type: 'filingOpen', site: true }]);
  // It may be filed already: nothing offers a second filing.
  s.flight!.asks!.find((a) => a.id === 'submitFiling')!.mayBeFiled = true;
  page.update(structuredClone(s));
  assert.deepEqual(labels(page), ['Report a problem', 'Skip filing', 'Look at the form']);
  page.unmount();
});

test('within its own limit the pilot files, and wayPoint\'s window is the quiet one', () => {
  for (const airline of [true, false]) {
    const page = render(filing('stopped', { open: 'File it myself', canRetry: true }, airline));
    assert.deepEqual(labels(page), ['Look at the form', 'Report a problem', 'Skip filing', 'File it myself']);
    assert.deepEqual(page.all(':is(.ol-ask, .ol-step__ask) .wp-button--primary').map((b) => b.textContent), ['File it myself']);
    page.click(page.button('File it myself'));
    assert.deepEqual(page.planned, [{ type: 'filingOpen', site: true }]);
    page.unmount();
  }
});

const counting = { round: 2, secondsLeft: 7 };

/** The connect ask while wayPoint counts down. */
function countdown(): Snapshot {
  const s = load('vatsim-connect');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'connect')!, {
    state: 'current', title: 'Connecting as XAMPLE1', line: 'Press Stop to connect yourself.', said: true, countdown: counting,
  });
  return s;
}

test('the countdown is on the card with one button, and each second is not read out', () => {
  const page = render(countdown());
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Connecting as XAMPLE1');
  assert.equal(page.text('.ol-ask__ring'), '7');
  assert.equal(page.find('.ol-ask__ring').closest('[aria-live]'), null);
  assert.deepEqual(labels(page), ['Stop']);
  // Not said twice.
  assert.equal(page.all('.wp-banner').length, 0);
  page.click(page.button('Stop'));
  assert.deepEqual(page.stops, [[countdown().flight!.id, 2]]);
  page.unmount();
});

const taken = (anyway: boolean): Snapshot => {
  const s = countdown();
  const ask = s.flight!.asks!.find((a) => a.id === 'connect')!;
  Object.assign(ask, { title: 'XAMPLE1 is already online, flown by someone else', line: anyway ? 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.' : 'wayPoint keeps looking. Nothing to press.', anyway });
  delete ask.countdown;
  return s;
};

test('a callsign in use: the one filled button connects anyway', () => {
  const page = render(taken(true));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'XAMPLE1 is already online, flown by someone else');
  assert.ok(page.text(':is(.ol-ask__line, .ol-step__now)').startsWith('wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.'));
  assert.deepEqual(labels(page), ['Not this time', 'Connect anyway']);
  assert.deepEqual(page.all('.wp-button--primary').map((b) => b.textContent), ['Connect anyway']);
  page.click(page.button('Connect anyway'));
  assert.deepEqual(page.planned, [{ type: 'connectAnyway' }]);
  page.unmount();
});

test('a callsign in use that wayPoint does not connect with has no such button', () => {
  const page = render(taken(false));
  assert.match(page.text(':is(.ol-ask__line, .ol-step__now)'), /^wayPoint keeps looking\. Nothing to press\./);
  assert.ok(!labels(page).includes('Connect anyway'));
  page.unmount();
});

test('after a stop the connect ask says the core\'s line', () => {
  const s = countdown();
  const ask = s.flight!.asks!.find((a) => a.id === 'connect')!;
  delete ask.countdown;
  ask.line = 'Stopped. Connect in vPilot with this callsign and type.';
  const page = render(s);
  assert.equal(page.text(':is(.ol-ask__line, .ol-step__now)').startsWith(ask.line), true);
  page.unmount();
});

test('a refused Stop is told in the banner', async () => {
  const page = render(countdown(), { stopVPilot: () => Promise.reject(Object.assign(new Error('That countdown is over. Look in vPilot.'), { code: 'vpilot-over' })) });
  page.click(page.button('Stop'));
  await tick();
  assert.match(page.text('.wp-app__banner'), /That countdown is over/);
  page.unmount();
});

test('the countdown beats an ask brought forward', () => {
  const s = countdown();
  const other = s.flight!.asks!.find((a) => a.id !== 'connect')!;
  Object.assign(other, { state: 'waiting' });
  assert.equal(askQueue(s, null, other.id).current!.id, 'connect');
});

for (const name of ['Start', 'Flows', 'Settings']) {
  test(`${name}: the countdown is a banner with its Stop`, async () => {
    const s = countdown();
    const start = load('start-empty');
    const page = render({ ...start, flight: s.flight });
    if (name !== 'Start') nav(page, name);
    await tick();
    if (name !== 'Start') {
      assert.match(page.text('.wp-app__banner'), /Connecting as XAMPLE1 in 7 s/);
      page.click(page.button('Stop'));
      assert.deepEqual(page.stops, [[s.flight!.id, 2]]);
    }
    page.unmount();
  });
}

test('with the socket lost no countdown is offered and Stop can not be pressed', () => {
  const page = render(countdown(), { lost: true });
  assert.equal(page.button('Stop').disabled, true);
  page.unmount();
});

test('with the network off the pilot says that the filing and the connection are done: nothing promises that wayPoint sees them', () => {
  const s = load('vamsys-submit');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'submitFiling')!, { kind: 'done', canDone: true });
  let page = render(s);
  assert.deepEqual(labels(page), ['File it myself', 'Skip filing', 'Done']);
  assert.ok(!/wayPoint will see it/.test(page.text('.ol-step__now')));
  page.unmount();
  // Sent by wayPoint before the switch: nothing opens a page to file it again, and the core's words stay.
  const line = "wayPoint pressed File Plan. VATSIM is switched off, so it can't see whether the plan was filed. Look at myVATSIM in your browser, then press Done.";
  Object.assign(s.flight!.asks!.find((a) => a.id === 'submitFiling')!, { window: null, open: null, mayBeFiled: true, line });
  page = render(s);
  assert.deepEqual(labels(page), ['Skip filing', 'Done']);
  assert.ok(page.text('.ol-step__now').includes(line));
  assert.ok(!/wayPoint will see it|File it myself/.test(page.text('.ol-step__now')));
  page.unmount();
  const c = load('vatsim-connect');
  Object.assign(c.flight!.asks!.find((a) => a.id === 'connect')!, { kind: 'done', canDone: true });
  page = render(c);
  assert.deepEqual(labels(page), ['Not this time', 'Done']);
  page.unmount();
});
