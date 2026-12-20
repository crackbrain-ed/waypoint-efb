import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { airport } from './testing/airports.ts';
import { act, close, document, render, window } from './testing/dom.ts';
import { openAccount } from './testing/flows.ts';
import { load, loadDebrief, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});

test("Fill in SimBrief, I've generated it and Skip the plan post what they say", async () => {
  const page = render(load('plan-make'));
  for (const name of ['Fill in SimBrief', "I've generated it", 'Skip the plan']) {
    page.click(page.button(name));
    await tick();
  }
  assert.deepEqual(page.planned, [{ type: 'open' }, { type: 'read' }, { type: 'skip', ask: 'makePlan' }]);
  page.unmount();
});

test('a refused press says why', async () => {
  const page = render(load('plan-make'), { plan: async () => { throw new Error("wayPoint isn't answering"); } });
  page.click(page.button('Fill in SimBrief'));
  await tick();
  assert.match(page.text('.wp-banner'), /wayPoint isn't answering/);
  page.unmount();
});

test("the plan's airport is used with what was on the screen", async () => {
  const page = render(load('plan-differs'));
  page.click(page.button("Use the plan's airport"));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'useAirports', requestId: '900000003', from: 'XEXA', to: 'XEXB' }]);
  page.unmount();
});

test('an ask wayPoint can see the end of has no Done, one it cannot has', async () => {
  const snapshot = load('plan-load-ask');
  snapshot.flight!.asks!.at(-1)!.kind = 'done';
  const page = render(snapshot);
  page.click(page.button('Done'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'done', ask: 'loadAtOrigin' }]);
  page.update(load('plan-load-ask'));
  assert.equal(page.all('.wp-ask__actions button').length, 1);
  page.unmount();
});

test('what wayPoint saw is told as the ask closes', () => {
  const page = render(load('plan-make'));
  page.update(load('plan-picked'));
  assert.match(page.text('.wp-toast'), /Generate the plan.*Plan made 10:00Z, XEXA to XEXB\./);
  page.unmount();
});

const leaveAndReturn = () => act(() => {
  window.dispatchEvent(new window.Event('blur'));
  window.dispatchEvent(new window.Event('focus'));
});

test('coming back to the page reads nothing, in any scenario', async () => {
  for (const name of ['plan-make', 'vatsim-make-plan', 'vamsys-book', 'vamsys-book-offline', 'plan-status-current', 'start-empty'] as const) {
    const page = render(load(name));
    leaveAndReturn();
    act(() => { document.dispatchEvent(new window.Event('visibilitychange')); });
    leaveAndReturn();
    await tick();
    assert.deepEqual(page.planned, [], name);
    assert.equal(page.planChecks, 0, name);
    page.unmount();
  }
});

test('the queue lists every ask and the record keeps them under Prepare', () => {
  const page = render(load('plan-make'));
  // The load ask and, with the sim off, the ask to start it.
  assert.equal(page.text('.wp-ask__later-count'), '2');
  assert.equal(page.all('.wp-ask-queue__item').length, 3);
  assert.equal(page.all('.wp-stage--ask').length, 2);
  assert.match(page.text('.wp-flight-header__meta'), /SimBrief offline/);
  assert.doesNotMatch(page.text(), /Free flight/);
  page.unmount();
});

test('the strip draws the plan, and the next fix in flight', () => {
  const page = render(load('plan-cruise'));
  assert.equal(page.all('.wp-profile__stage').length, 6);
  assert.equal(page.all('.wp-profile__marker').length, 4);
  assert.match(page.text('.wp-profile__next'), /^Next XAAAC, 2 nm, 1 min$/);
  assert.equal(page.text('.wp-flight-header__callsign'), 'XAMPLE1');
  page.unmount();
});

test('the debrief sets the plan beside what was recorded, and never in its place', async () => {
  const debrief = loadDebrief('example-plan');
  debrief.figures.landedAt = null;
  const snapshot = load('plan-on-stand');
  snapshot.flight!.id = debrief.id;
  const page = render(snapshot, { debrief: async () => debrief });
  page.click(page.button('Open debrief'));
  await tick();
  assert.equal(page.app.querySelector('.wp-flight-header__callsign')?.textContent, debrief.plan!.callsign);
  assert.equal(page.all('.wp-times__plan').length, 4);
  const landing = page.all('.wp-times__stop')[2];
  assert.equal(landing.querySelector('.wp-times__actual')!.textContent, 'Not recorded');
  assert.equal(landing.querySelector('.wp-times__delta'), null);
  assert.match(page.text('.wp-facts--3'), /Block fuelplan6,500 kg/);
  assert.match(page.text('.wp-facts--4'), /plan FL250/);
  page.unmount();
});

test('SimBrief offline without a name says so in the bar, which leads to Flows, and Dispatch is off', async () => {
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, simbrief: 'skipped', featured: 'simbriefOffline' };
  const page = render(snapshot, { setup: loadSetup('connections-skipped') });
  assert.equal(page.button('Dispatch').getAttribute('aria-disabled'), 'true');
  assert.match(page.text('.fx-connect'), /Add your SimBrief name in Flows\./);
  page.click(page.button('Connect SimBrief'));
  await tick();
  assert.equal(page.text('h1'), 'Flows');
  page.unmount();
});

test('SimBrief offline needs a destination and starts that scenario', async () => {
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, simbrief: 'saved', featured: 'simbriefOffline' };
  const page = render(snapshot);
  airport(page, '#fly-from', 'XEXA');
  assert.match(page.text('.fx-go'), /One thing missing: where to/);
  airport(page, '#fly-to', 'XEXB');
  // The scan has ended and one aircraft is offered: it is the pick.
  snapshot.offer = { ...snapshot.offer!, scan: 'read' };
  page.update(snapshot);
  page.click(page.button('Dispatch'));
  await tick();
  assert.deepEqual(page.started, [{
    scenario: 'simbriefOffline', from: 'XEXA', to: 'XEXB', registration: 'X-EXMP', aircraftType: 'XTWN', callsign: '', departureTime: '10:45',
  }]);
  page.unmount();
});

const fresh = () => {
  const s = load('start-empty');
  s.setup.stored = false;
  return s;
};

test('first run walks its steps and posts each answer', async () => {
  const page = render(fresh(), { setup: loadSetup('identifier') });
  await tick();
  assert.match(page.text(), /Welcome to wayPoint.*4 short steps/);
  page.click(page.button('Set up'));
  assert.match(page.text('.wp-wizard__progress'), /^Step 1 of 4 · Next: Found on this PC/);
  for (let i = 0; i < 4; i++) {
    page.click(page.button('Continue'));
    await tick();
  }
  assert.equal(page.text('h1'), 'You are set');
  assert.match(page.text(), /latest plan there: XEXA to XEXB|latest plan there XEXA to XEXB|Latest plan there/i);
  page.click(page.button('Start a flight'));
  await tick();
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['scenarios', 'tools', 'done']);
  page.unmount();
});

test('Finish later posts it, and Skip says what waits', async () => {
  const later = render(fresh(), { setup: loadSetup('welcome') });
  await tick();
  later.click([...later.app.querySelectorAll('a')].find((a) => a.textContent === 'Finish later')!);
  await tick();
  assert.deepEqual(later.setupPosts, [['done', { later: true }]]);
  later.unmount();
  const page = render(fresh(), { setup: loadSetup('identifier-skipped') });
  await tick();
  for (const name of ['Set up', 'Continue', 'Continue']) {
    page.click(page.button(name));
    await tick();
  }
  assert.match(page.text('.wp-setup-id__skipped'), /Finish setup for this scenario/);
  page.unmount();
});

test('the SimBrief account saves the name from where it is', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections') });
  await openAccount(page, 'SimBrief');
  assert.equal(page.all('.wp-conn').length, 1);
  assert.equal(page.find<HTMLElement>('.wp-conn__edit').hidden, true);
  page.click(page.button('Change SimBrief'));
  const field = page.find<HTMLInputElement>('#simbrief-in');
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, 'example-other');
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
  page.click(page.button('Save'));
  await tick();
  assert.deepEqual(page.setupPosts, [['simbrief', { value: 'example-other', from: 'connections' }]]);
  assert.equal(document.querySelectorAll('[data-tone="error"]').length, 0);
  page.unmount();
});

test('a missing identifier is the row that needs you', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections-skipped') });
  await openAccount(page, 'SimBrief');
  const row = page.find('.wp-conn[data-status="needs-you"]');
  assert.match(row.textContent!, /Not added yet/);
  assert.ok(row.querySelector('.wp-button--primary'));
  page.unmount();
});

test('the status of the plan is a row of "The plan", with nothing to press', () => {
  for (const [name, words] of [
    ['plan-status-current', 'Plan is current'],
    ['plan-status-other-flight', "SimBrief's latest plan is another flight"],
    ['plan-status-any2gsx-other', 'Any2GSX holds another plan'],
  ] as const) {
    const page = render(load(name));
    assert.match(page.text('main'), new RegExp(words), name);
    assert.doesNotMatch(page.app.textContent!, /import/i, name);
    assert.throws(() => page.button('Check again'), name);
    page.unmount();
  }
});

test('a read under way or without an answer is said, with a plan and without', () => {
  for (const name of ['plan-make', 'plan-status-other-flight'] as const) {
    for (const [state, message, words] of [['checking', null, /Reading your plan from SimBrief…/], ['failed', 'No answer from SimBrief', /No answer from SimBrief\./]] as const) {
      const snapshot = load(name);
      Object.assign(snapshot.flight!.planRead!, { state, message });
      const page = render(snapshot);
      assert.match(page.text('.wp-now-band'), words, `${name} ${state}`);
      if (name === 'plan-make' && state === 'failed') assert.match(page.text('.wp-now-band'), /SimBrief not read/);
      page.unmount();
    }
  }
});

test('the tool strip of a planned flight names who asks and each tool that is not running', () => {
  const snapshot = load('plan-picked');
  snapshot.tools!.find((t) => t.id === 'gsx')!.state = 'notRunning';
  const page = render(snapshot);
  assert.match(page.text('.wp-tool-strip'), /MSFS 2024 is asking\..*Apps: MSFS 2024: Loading, not ready yet, GSX: Not running$/);
  page.unmount();
});

test('the record keeps what the plan says is still to come', () => {
  const page = render(load('plan-climb'));
  assert.match(page.text('.wp-sheet'), /Landing, plan 10:43Z/);
  assert.match(page.text('.wp-sheet'), /On blocks, plan 10:47Z/);
  page.unmount();
});

test('a gap in the recording is drawn over the plan', () => {
  const snapshot = load('plan-cruise');
  const points = snapshot.flight!.profile!.points;
  snapshot.flight!.profile!.gaps = [{ from: points[40].at, to: points[60].at }];
  const page = render(snapshot);
  assert.ok(page.find('.wp-profile__plan'));
  assert.ok(page.find('.wp-profile__gap'));
  page.unmount();
});

test('Ahead draws each fix with its distance and time', () => {
  const page = render(load('plan-descent'));
  assert.match(page.text('.wp-ahead'), /XAAAE.*19 nm.*3 min.*XAAAF.*46 nm.*XEXB.*55 nm.*9 min/s);
  page.unmount();
});

const facts = (page: ReturnType<typeof render>) => page.all('.wp-ask__fact').map((f) => f.textContent);

test('the planning ask lists the values passed on, in order, under its group label', () => {
  const page = render(load('plan-differs'));
  assert.deepEqual(facts(page), ['FromXEXA', 'ToXEXB', 'TypeXTWN', 'RegX-EXMP', 'CallsignXMP123', 'Off blocks10 Jan 11:00Z']);
  assert.equal(page.find('.wp-ask__values').getAttribute('aria-label'), 'wayPoint will fill in');
  page.unmount();
});

test('each optional fact is left out in turn, and a flight with the sim off lists all six', () => {
  const slots = ['aircraftType', 'registration', 'callsign', 'departureTime'] as const;
  const names = { aircraftType: 'Type', registration: 'Reg', callsign: 'Callsign', departureTime: 'Off blocks' };
  for (const slot of slots) {
    const snapshot = load('plan-differs');
    snapshot.flight!.values![slot] = { value: null, source: null, reason: 'notRead' };
    const page = render(snapshot);
    assert.equal(facts(page).length, 5, slot);
    assert.ok(!facts(page).some((f) => f!.startsWith(names[slot])), slot);
    page.unmount();
  }
  const page = render(load('plan-make'));
  assert.deepEqual(facts(page), ['FromXEXA', 'ToXEXB', 'TypeXTWN', 'RegX-EXMP', 'CallsignXMP123', 'Off blocks10 Jan 11:00Z']);
  page.unmount();
});

test('a registration that can\'t be told, a radio name for the airline: no fact for them and none for the callsign built from them', () => {
  const page = render(load('plan-make-cant-tell'));
  assert.deepEqual(facts(page), ['FromXEXA', 'ToXEXB', 'TypeXTWN', 'RegX-EXMP', 'Off blocks10 Jan 11:00Z']);
  page.unmount();
});

test('without any values the ask has no fact group', () => {
  const snapshot = load('plan-make');
  delete snapshot.flight!.values;
  const page = render(snapshot);
  assert.equal(page.all('.wp-ask__values').length, 0);
  page.unmount();
});

test('the close line of the plan ask is absent on an active flight and present on a waiting one', () => {
  const waiting = render(load('plan-make'));
  assert.equal(waiting.all('.wp-ask__close').length, 1);
  assert.match(waiting.text('.wp-ask__close'), /Nothing is read until you press/);
  waiting.unmount();
  const snapshot = load('plan-make');
  snapshot.flight!.active = true;
  const active = render(snapshot);
  assert.equal(active.all('.wp-ask__close').length, 0);
  active.unmount();
});

const withCancel = (name: string, canCancel = true) => {
  const snapshot = load(name);
  snapshot.flight!.canCancel = canCancel;
  return snapshot;
};

test('More holds Cancel this flight beside an ask and without one, and only while the core allows it', () => {
  const asking = render(withCancel('plan-make'));
  assert.ok(asking.find('.wp-action-bar .wp-ask'));
  assert.equal(asking.find('.wp-action-bar').lastElementChild!.className, 'wp-action-bar__actions');
  asking.click(asking.button('More'));
  assert.deepEqual(asking.all('#more [role="menuitem"]').map((i) => i.textContent), ['Cancel this flight']);
  assert.ok(asking.find('#more [role="menuitem"]').classList.contains('wp-menu__item--danger'));
  asking.unmount();

  const quiet = withCancel('plan-make');
  quiet.flight!.asks = [];
  quiet.sim = { ...quiet.sim, state: 'running' };
  const page = render(quiet);
  assert.equal(page.all('.wp-ask').length, 0);
  assert.ok(page.button('More'));
  // Once it can't be cancelled it can be ended.
  page.update(withCancel('plan-make', false));
  page.click(page.button('More'));
  assert.deepEqual(page.all('#more [role="menuitem"]').map((i) => i.textContent), ['End this flight']);
  page.unmount();
});

test('a flight that leaves Prepare closes the dialog for good, and the menu does not stay open', () => {
  const page = render(withCancel('plan-make'));
  page.click(page.button('More'));
  page.click(page.button('Cancel this flight'));
  page.update(withCancel('plan-make', false));
  assert.equal(page.all('.wp-dialog').length, 0);
  page.update(withCancel('plan-make'));
  assert.equal(page.all('.wp-dialog').length, 0);

  page.click(page.button('More'));
  const climb = load('plan-climb');
  climb.flight!.id = load('plan-make').flight!.id;
  page.update(climb);
  assert.equal(page.button('More').getAttribute('aria-expanded'), 'false');
  assert.ok(page.find('#more').hidden);
  page.unmount();
});

test('one press reads the plan; it is not filled while it is read, or with something to do first', () => {
  for (const [name, filled, at, last] of [['plan-make', 'Fill in SimBrief', '.wp-ask', false], ['vamsys-book', "I've booked it", '.wp-ask', true]] as const) {
    const snapshot = load(name);
    const page = render(snapshot);
    assert.deepEqual(page.all('.wp-button--primary').map((b) => b.textContent), [filled]);
    assert.equal(page.text('.wp-ask__close'), 'Nothing is read until you press');
    snapshot.flight!.planRead!.state = 'checking';
    page.update(structuredClone(snapshot));
    const reading = page.all<HTMLButtonElement>(`${at} button`).find((b) => b.textContent === 'Reading your plan from SimBrief…')!;
    assert.deepEqual([reading.disabled, reading.getAttribute('aria-busy'), !!reading.querySelector('.wp-reading__ring')], [true, 'true', true]);
    assert.equal(page.all('.wp-button--primary').length, last ? 0 : 1);
    assert.match(page.text('.fx-chain'), /Reading your plan from SimBrief…/);
    page.unmount();
  }
});

test("the row ahead takes the ask's title", () => {
  const snapshot = load('plan-make');
  snapshot.flight!.asks!.find((a) => a.id === 'makePlan')!.title = 'Your plan is being made';
  const page = render(snapshot);
  assert.match(page.app.textContent!, /Your plan is being made/);
  assert.doesNotMatch(page.app.textContent!, /Generate the plan/);
  page.unmount();
});

test('Fill in SimBrief opens the filled page, and is left out while wayPoint works there', async () => {
  const page = render(load('plan-make'));
  page.click(page.button('Fill in SimBrief'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'open' }]);
  const working = load('plan-make');
  const ask = working.flight!.asks!.find((a) => a.id === 'makePlan')!;
  Object.assign(ask, { window: 'working', open: undefined });
  page.update(working);
  assert.throws(() => page.button('Fill in SimBrief'));
  page.unmount();
});

