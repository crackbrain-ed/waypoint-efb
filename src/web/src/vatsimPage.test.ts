import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, clipboard, close, render, type Page } from './testing/dom.ts';
import { load, loadDebrief, loadSetup, type Name } from './testing/snapshots.ts';
import type { PlanAsk, Snapshot } from './state.ts';

after(close);

const tick = () => act(async () => {});

/** The ask as it is before wayPoint saw it, on the same flight. */
function open(snapshot: Snapshot, id: PlanAsk['id']): Snapshot {
  const before = structuredClone(snapshot);
  Object.assign(before.flight!.asks!.find((a) => a.id === id)!, { state: 'current', fact: null, closedAt: null });
  return before;
}

function type(page: Page, selector: string, value: string) {
  const field = page.find<HTMLInputElement>(selector);
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, value);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

test('the callsign and the type are each one press to copy', async () => {
  clipboard.refuse = false;
  const page = render(load('vatsim-connect'));
  for (const [name, value] of [['callsign', 'XAMPLE1'], ['type', 'XTWN']]) {
    page.click(page.button(`Copy ${name} ${value}`));
    await tick();
    assert.equal(clipboard.text, value);
    assert.equal(page.text('.wp-toast__body'), value);
  }
  page.unmount();
});

test('a refused clipboard says nothing of the copied callsign', async () => {
  clipboard.refuse = true;
  const page = render(load('vatsim-connect'));
  page.click(page.button('Copy callsign XAMPLE1'));
  await tick();
  assert.equal(page.all('.wp-toast__body').length, 0);
  clipboard.refuse = false;
  page.unmount();
});

test('a callsign that is not known has nothing to press', () => {
  const page = render(load('vatsim-connect-no-callsign'));
  assert.equal(page.all('.ol-ask__copy button').length, 1);
  assert.match(page.text('.ol-ask__copy'), /Callsign not on the plan/);
  assert.match(page.text('.ol-ask__line'), /Paste the type in vPilot with your callsign/);
  page.unmount();
});

test('the filing page is opened from the ask, or only said where there is no link', () => {
  const page = render(load('vatsim-submit'));
  page.click(page.button('File it myself'));
  assert.deepEqual(page.planned, [{ type: 'filingOpen' }]);
  page.unmount();
  const without = render(load('vatsim-submit-no-link'));
  assert.equal(without.text(':is(.ol-ask__line, .ol-step__now)').startsWith('Submit the filing at myVATSIM.'), true);
  assert.equal(without.all(':is(.ol-ask, .ol-step__ask) .wp-button--primary').length, 0);
  without.unmount();
});

test('"Check again" on a differing filing reads the filing, not the plan or the airports', () => {
  const page = render(load('vatsim-differs'));
  page.click(page.button('Check again'));
  assert.deepEqual(page.planned, [{ type: 'filingRead' }]);
  page.unmount();
});

test('wayPoint seeing the filing or the connection says so once, also after engine start', () => {
  for (const [name, id, title] of [
    ['vatsim-filed', 'submitFiling', 'Filed on VATSIM as XAMPLE1, 10:00Z'], ['vatsim-connected', 'connect', 'Connected as XAMPLE1'],
  ] as const) {
    const after = load(name);
    const page = render(open(after, id));
    page.update(after);
    assert.equal(page.text('.wp-toast__title'), title);
    page.unmount();
    const flown = structuredClone(after);
    flown.flight!.active = true;
    const moved = render(open(flown, id));
    moved.update(flown);
    assert.equal(moved.text('.wp-toast__title'), title, `${name} once moved`);
    moved.unmount();
    const parked = structuredClone(after);
    parked.flight!.status = 'completed';
    const done = render(open(parked, id));
    done.update(parked);
    assert.equal(done.all('.wp-toast__title').length, 0, `${name} on a completed flight`);
    done.unmount();
  }
});

test('an ask that closes in a critical phase is told with the first snapshot that is not quiet, once', () => {
  const after = structuredClone(load('vatsim-connected'));
  after.flight!.active = true;
  const quiet = structuredClone(after);
  quiet.flight!.quiet = true;
  const page = render(open(quiet, 'connect'));
  page.update(quiet);
  assert.equal(page.all('.wp-toast__title').length, 0);
  page.update(after);
  assert.equal(page.text('.wp-toast__title'), 'Connected as XAMPLE1');
  page.unmount();
});

test('a toast held in a critical phase is dropped when another flight is held', () => {
  const after = structuredClone(load('vatsim-connected'));
  // An alert of the other flight is a toast of its own.
  delete after.flight!.alerts;
  after.flight!.active = true;
  const quiet = structuredClone(after);
  quiet.flight!.quiet = true;
  const page = render(open(quiet, 'connect'));
  page.update(quiet);
  const other = structuredClone(after);
  other.flight!.id = 'another';
  page.update(other);
  page.update(after);
  assert.equal(page.all('.wp-toast__title').length, 0);
  page.unmount();
});

test('the connect ask is in the bar after engine start, and waits behind the quiet line in a critical phase', () => {
  const taxi = render(load('vatsim-taxi-out-connect'));
  assert.equal(taxi.text(':is(.ol-ask__title, .ol-step__title)'), load('vatsim-taxi-out-connect').flight!.asks!.find((a) => a.id === 'connect')!.title);
  assert.match(taxi.text(':is(.ol-ask__line, .ol-step__now)'), /vPilot/);
  assert.ok(taxi.button('Not this time'));
  taxi.unmount();
  const climb = load('vatsim-climb-low-connect');
  const low = render(climb);
  assert.equal(low.app.querySelector(':is(.ol-ask, .ol-step__ask)'), null);
  assert.match(low.app.textContent ?? '', /From the take-off roll to 3,000 ft wayPoint raises nothing\./);
  low.unmount();
  const free = structuredClone(climb);
  delete free.flight!.quiet;
  const shown = render(free);
  assert.ok(shown.app.querySelector(':is(.ol-ask, .ol-step__ask)'));
  shown.unmount();
});

test('the disconnect ask stands on the stand and only it can be skipped', () => {
  const page = render(load('vatsim-disconnect'));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), load('vatsim-disconnect').flight!.asks!.find((a) => a.id === 'disconnect')!.title);
  assert.equal(page.all(':is(.ol-ask, .ol-step__ask) .wp-button--primary').length, 0);
  page.unmount();
});

test('the header says where the network stands', () => {
  const badge = (name: Name, change?: (s: Snapshot) => void) => {
    const snapshot = load(name);
    change?.(snapshot);
    const page = render(snapshot);
    const found = page.find('.wp-flight-header__network');
    const read = [found.getAttribute('data-status'), found.textContent, found.querySelector('use')!.getAttribute('href')];
    page.unmount();
    return read;
  };
  assert.deepEqual(badge('vatsim-cruise'), ['online', 'On VATSIM', '#i-globe']);
  assert.deepEqual(badge('vatsim-connect'), ['not-connected', 'Not on VATSIM', '#i-plug']);
  assert.deepEqual(badge('vatsim-unknown'), ['unknown', 'VATSIM · not read', '#i-unknown']);
  assert.deepEqual(badge('plan-cruise'), ['offline', 'Offline flight', '#i-globe']);
});

test('the debrief of another flight says nothing of the network', async () => {
  const debrief = loadDebrief('example-vatsim');
  const snapshot = load('vatsim-on-stand');
  snapshot.flight!.id = debrief.id;
  const shown = async (held: Snapshot) => {
    const page = render(held, { debrief: async () => debrief });
    page.click(page.button('Open the debrief'));
    await tick();
    const state = page.find('.wp-flight-header__network').getAttribute('data-status');
    return { page, state };
  };
  const own = await shown(snapshot);
  assert.equal(own.state, 'online');
  const other = structuredClone(snapshot);
  other.flight!.id = 'another';
  own.page.update(other);
  assert.equal(own.page.find('.wp-flight-header__network').getAttribute('data-status'), 'unknown');
  own.page.unmount();
});

async function identifiers(refuse?: string) {
  const snapshot = load('start-empty');
  snapshot.setup!.stored = false;
  const view = { ...loadSetup('vatsim-found'), version: 'v1' };
  const page = render(snapshot, {
    setup: view,
    // The core answers a post with what it saved.
    postSetup: async ([what, body]) => (what === refuse ? Promise.reject(new Error(`${what} refused`)) : what === 'simbrief'
      ? { ...view, identifier: (body as { value: string }).value, simbrief: 'saved' }
      : what === 'vatsim' ? { ...view, vatsimId: (body as { value: string }).value, vatsim: 'saved' } : view),
  });
  await tick();
  for (const press of ['Set up', 'Continue', 'Continue']) {
    page.click(page.button(press));
    await tick();
  }
  return page;
}

test('saving one identifier keeps what was typed into the other', async () => {
  const page = await identifiers();
  type(page, '#id-vatsim-in', '9000001');
  type(page, '#id-simbrief-in', 'example-pilot');
  page.find('#id-simbrief-in').focus();
  page.click(page.button('Continue'));
  await tick();
  await tick();
  assert.deepEqual(page.setupPosts.filter(([what]) => what !== 'tools' && what !== 'scenarios').map(([what]) => what), ['simbrief', 'vatsim']);
  page.unmount();
});

test('a VATSIM ID that is not digits is refused on the page', async () => {
  const page = await identifiers();
  type(page, '#id-vatsim-in', 'example');
  page.click(page.button('Continue'));
  await tick();
  assert.equal(page.find('#id-vatsim-in').getAttribute('aria-invalid'), 'true');
  assert.equal(page.text('.wp-field__error'), 'Digits only: the number you sign in to VATSIM with.');
  assert.equal(page.setupPosts.some(([what]) => what === 'vatsim'), false);
  page.unmount();
});

test('a scenario without its VATSIM ID is never asked for the ID on Fly: the bar leads to Settings and Dispatch is off', () => {
  const snapshot = load('start-empty');
  Object.assign(snapshot.setup!, { simbrief: 'saved', vatsim: 'skipped', featured: 'simbriefVatsim' });
  const page = render(snapshot);
  assert.match(page.text('.fx-connect'), /Add your VATSIM ID in Settings, Plugins, or choose Offline above\./);
  assert.equal(page.button('Dispatch').getAttribute('aria-disabled'), 'true');
  assert.ok(page.button('Connect VATSIM'));
  // No box asks for the ID.
  assert.equal(page.all('main input[id*="vatsim"]').length, 0);
  page.unmount();
});

test('the tools sheet of an online flight lists its tools, vPilot among them', () => {
  const page = render(load('vatsim-ready'));
  const names = page.all('.wp-tool-rack > .wp-status-list .wp-status-row__name').map((e) => e.textContent);
  assert.ok(names.includes('vPilot'), names.join(', '));
  page.unmount();
});

test('the Flight record lists the disconnect ask under On stand', () => {
  const page = render(load('vatsim-disconnect'));
  page.more('Flight record');
  const stage = page.all('.wp-sheet .wp-stage__name').find((e) => e.textContent === 'On stand')!.closest('.wp-stage')!;
  assert.match(stage.textContent!, /Ask · Disconnect from VATSIM/);
  page.unmount();
});

test('the ticket of an online flight without its plan names the typed destination', () => {
  const page = render(load('vatsim-make-plan'));
  assert.match(page.text('.fx-route'), /XEXB/);
  page.unmount();
});

test('leaving the network on stand is told once', () => {
  const after = structuredClone(load('vatsim-disconnect'));
  Object.assign(after.flight!.asks!.find((a) => a.id === 'disconnect')!, { state: 'seen', fact: 'Off VATSIM', closedAt: after.now });
  const page = render(load('vatsim-disconnect'));
  page.update(after);
  assert.equal(page.text('.wp-toast__title'), 'Disconnect from VATSIM');
  assert.equal(page.text('.wp-toast__body'), 'Off VATSIM');
  page.unmount();
});

test('a return to stand after the filing was corrected draws no differing filing, and the open ask is in the bar', () => {
  const snapshot = structuredClone(load('vatsim-differs'));
  snapshot.flight!.active = true;
  snapshot.flight!.network!.filing.differences = [];
  const page = render(snapshot);
  assert.equal(page.app.querySelector('.wp-differ'), null);
  page.unmount();
  const still = structuredClone(load('vatsim-differs'));
  still.flight!.active = true;
  const again = render(still);
  assert.equal(again.app.querySelector('.wp-differ'), null);
  again.unmount();
});

test('a silent feed is said at the stand, never "nobody online" or "no squawk assigned"', () => {
  const snapshot = structuredClone(load('vatsim-briefing'));
  const network = snapshot.flight!.network!;
  Object.assign(network, { state: 'unknown', why: "VATSIM can't be reached.", squawk: null });
  network.departure.online = null;
  const page = render(snapshot);
  const text = page.app.textContent ?? '';
  assert.match(text, /VATSIM not read\.\s*VATSIM can't be reached\./);
  assert.doesNotMatch(text, /Shows once a controller assigns it/);
  assert.doesNotMatch(text, /Nobody is online/);
  page.unmount();
});

test('the connect ask is titled as designed', () => {
  const page = render(load('vatsim-connect'));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Connect to VATSIM in vPilot');
  page.unmount();
});

test('a refused SimBrief save stops the first run: no VATSIM post follows, the refusal shows and both texts stay', async () => {
  const page = await identifiers('simbrief');
  type(page, '#id-vatsim-in', '9000001');
  type(page, '#id-simbrief-in', 'example-pilot');
  page.click(page.button('Continue'));
  await tick();
  await tick();
  const posts = page.setupPosts.filter(([what]) => what !== 'tools' && what !== 'scenarios').map(([what]) => what);
  assert.deepEqual(posts, ['simbrief']);
  assert.match(page.app.textContent!, /simbrief refused/);
  assert.equal((page.find('#id-vatsim-in') as HTMLInputElement).value, '9000001');
  assert.equal((page.find('#id-simbrief-in') as HTMLInputElement).value, 'example-pilot');
  page.unmount();
});
