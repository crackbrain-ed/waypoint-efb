import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, render, source, type Page, window } from './testing/dom.ts';
import type { LockState } from './answer.ts';
import type { Debrief, FlightAlert } from './state.ts';
import { load, loadDebrief } from './testing/snapshots.ts';

after(close);

const focused = () => document.activeElement as HTMLElement;
const inert = (page: Page) => [...page.app.children].filter((child) => child.hasAttribute('inert')).flatMap((child) => [...child.classList]);
const openPopovers = (page: Page) => page.all('.wp-measure:not([hidden]), .wp-menu:not([hidden])').map((e) => e.id);
const press = (page: Page, target: HTMLElement) => {
  target.focus();
  page.click(target);
};

test('the flight record opens from the strip, holds the keyboard and gives the focus back', () => {
  const page = render(load('cruise'));
  const opener = page.button('Flight record');
  press(page, opener);
  const sheet = page.find('.wp-sheet');
  assert.ok(sheet.hasAttribute('data-open') && !sheet.hidden);
  // In the cruise only what was flown is listed: there is no plan to name what comes.
  assert.equal(sheet.querySelectorAll('.wp-stage-rail__list > li').length, 4);
  assert.equal(focused().textContent, 'Flight record');
  assert.ok(inert(page).includes('wp-app__main') && inert(page).includes('wp-app__line'));
  assert.ok(!inert(page).includes('wp-sheet') && !inert(page).includes('wp-app__scrim'));
  page.key('Tab');
  assert.equal(focused(), page.button('Close flight record'));
  page.key('Tab');
  assert.equal(focused(), page.button('Close flight record'), 'the only control: Tab stays in the sheet');
  page.key('Escape');
  assert.ok(sheet.hidden);
  assert.equal(focused(), opener);
  assert.deepEqual(inert(page), []);
  page.unmount();
});

test('the sim ask closes when the sim connects, with a toast for four seconds', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const page = render(load('started-sim-off'));
  assert.equal(page.text('.wp-ask__title'), 'Start MSFS 2024');
  page.update(load('connected-no-sample'));
  assert.equal(page.all('.wp-ask').length, 0);
  assert.equal(page.text('.wp-toast__title'), 'MSFS 2024 is running');
  act(() => t.mock.timers.tick(3999));
  assert.equal(page.all('.wp-toast').length, 1);
  act(() => t.mock.timers.tick(1));
  assert.equal(page.all('.wp-toast').length, 0);
  page.unmount();
});

test('an alert is a toast of its title, once, and none is told of what was there as the page opened', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const alert = (id: string, kind: FlightAlert['kind'], title: string): FlightAlert => ({ id, kind, title, body: 'Not shown here', at: '2026-01-10T10:00:00Z' });
  const climb = load('climb');
  const withAlerts = (...alerts: FlightAlert[]) => ({ ...climb, flight: { ...climb.flight!, alerts } });
  const old = alert('old', 'atcOnline', 'EDDM_TWR is online');
  const page = render(withAlerts(old));
  assert.equal(page.all('.wp-toast').length, 0);
  const off = alert('off', 'offVatsim', 'You are off VATSIM');
  page.update(withAlerts(off, alert('next', 'atcAhead', 'ATC ahead in 10 min'), old));
  assert.equal(page.text('.wp-toast__title'), 'You are off VATSIM');
  assert.equal(page.all('.wp-toast__body').length, 0);
  act(() => t.mock.timers.tick(4000));
  page.update(withAlerts(off, old));
  assert.equal(page.all('.wp-toast').length, 0);
  page.unmount();
});

test('an alert is told on every page, never on the lock screen, and not again after the unlock', () => {
  const alert = (id: string, title: string): FlightAlert => ({ id, kind: 'atcMessage', title, body: '', at: '2026-01-10T10:00:00Z' });
  const climb = load('climb');
  const withAlerts = (...alerts: FlightAlert[]) => ({ ...climb, flight: { ...climb.flight!, alerts } });
  const page = render(withAlerts());
  page.click(page.all('.wp-nav-rail__item').find((b) => b.textContent!.includes('Settings'))!);
  assert.equal(page.all('.wp-action-bar__actions').length, 0);
  page.update(withAlerts(alert('a', 'EDDF_APP is calling you')));
  assert.equal(page.text('.wp-toast__title'), 'EDDF_APP is calling you');
  const locked: LockState = { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0 };
  page.update(null, false, locked);
  assert.equal(page.all('.wp-toast').length, 0);
  // Told by the Windows notification meanwhile.
  page.update(withAlerts(alert('b', 'EDDF_TWR is calling you'), alert('a', 'EDDF_APP is calling you')), false, { ...locked, locked: false });
  assert.equal(page.all('.wp-toast').length, 0);
  page.update(withAlerts(alert('c', 'EDGG_CTR is calling you')), false, { ...locked, locked: false });
  assert.equal(page.text('.wp-toast__title'), 'EDGG_CTR is calling you');
  page.unmount();
});

test('what controllers sent is a card above Ahead, and Clear empties it', async () => {
  const cruise = load('vatsim-cruise');
  const at = '2026-01-10T10:21:00Z';
  const page = render({ ...cruise, flight: { ...cruise.flight!, messages: [
    { n: 3, kind: 'selcal', from: 'EDGG_CTR', frequency: '136.130', at },
    { n: 2, kind: 'radio', from: 'EDDF_TWR', frequency: '120.805', at, text: 'WPT101 contact <b>me</b>' },
    { n: 1, kind: 'private', from: 'EDDF_APP', at, text: 'WPT101, hello' },
  ] } });
  assert.ok(page.find('.wp-board__aside').firstElementChild!.classList.contains('wp-atc'));
  assert.equal(page.text('#atc-title'), 'ATC is calling you');
  assert.deepEqual(page.all('.wp-atc__item').map((row) => [...row.children].map((line) => line.textContent)), [
    ['SELCAL from EDGG_CTR · 136.130 · 10:21Z'], ['EDDF_TWR · 120.805 · 10:21Z', 'WPT101 contact <b>me</b>'], ['EDDF_APP · 10:21Z', 'WPT101, hello'],
  ]);
  page.click(page.button('Clear'));
  await act(async () => {});
  assert.deepEqual(page.planned, [{ type: 'clearMessages' }]);
  page.update(cruise);
  assert.equal(page.all('.wp-atc').length, 0);
  page.unmount();
});

test('off VATSIM is a banner for as long as it lasts', () => {
  const cruise = load('vatsim-cruise');
  const page = render({ ...cruise, flight: { ...cruise.flight!, offSince: '2026-01-10T10:21:00Z' } });
  assert.match(page.text('.wp-banner'), /You are off VATSIM since 10:21Z\.\s*wayPoint doesn't see why\. Check vPilot and connect again\./);
  page.update(cruise);
  assert.equal(page.all('.wp-banner').filter((b) => b.textContent!.includes('off VATSIM')).length, 0);
  page.unmount();
});

test('no toast when the page never saw the ask, or after Not this time', () => {
  const loaded = render(load('connected-no-sample'));
  assert.equal(loaded.all('.wp-toast').length, 0);
  loaded.unmount();

  const page = render(load('started-sim-off'));
  page.click(page.button('Not this time'));
  assert.equal(page.all('.wp-ask').length, 0);
  assert.match(page.text('.wp-action-bar'), /Free flight asks nothing of you\./);
  page.update(load('started-sim-off'));
  assert.equal(page.all('.wp-ask').length, 0);
  page.update(load('connected-no-sample'));
  assert.equal(page.all('.wp-toast').length, 0);
  page.unmount();
});

test('on stand, the debrief opens from its card, and Done posts and goes back to Start', async () => {
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  // The closed snapshot comes with Done's answer: Start follows, with nothing else from the socket.
  const page = render(stand, { debrief: async () => debrief, closed: load('start-empty') });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  assert.deepEqual(page.asked, [debrief.id]);
  assert.equal(page.text('h1'), 'Debrief');
  assert.equal(focused(), page.find('h1'), 'a page change moves the focus to the new heading');
  page.click(page.button('Done'));
  await act(async () => {});
  assert.deepEqual(page.done, [debrief.id]);
  assert.equal(page.text('h1'), 'Fly');
  page.unmount();
});

test('the answer to Done is on the page before the debrief is put away', async () => {
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  let answered!: () => void;
  const page = render(stand, {
    debrief: async () => debrief, done: () => new Promise<void>((resolve) => { answered = resolve; }), closed: load('start-empty'),
  });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  page.click(page.button('Done'));
  await act(async () => {});
  assert.equal(page.text('h1'), 'Debrief', 'put away before the answer, On stand would show again');
  await act(async () => answered());
  assert.equal(page.text('h1'), 'Fly');
  page.unmount();
});

test('a debrief that answers for another flight, or after the page was left, is ignored', async () => {
  const { DebriefScreen } = await source('/src/components/DebriefScreen.tsx');
  const example = loadDebrief('example');
  const reads = new Map<string, (debrief: Debrief) => void>();
  const loader = (id: string) => new Promise<Debrief>((resolve) => { reads.set(id, resolve); });
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const open = (id: string) => act(() => root.render(createElement(DebriefScreen, {
    id, snapshot: load('start-empty'), lost: false, load: loader, done: async () => {}, onClose: () => {},
  })));
  const meta = () => host.querySelector('.wp-flight-header__meta')?.textContent ?? null;

  open('a');
  open('b');
  await act(async () => reads.get('b')!({ ...example, id: 'b', aircraft: 'Second' }));
  await act(async () => reads.get('a')!({ ...example, id: 'a', aircraft: 'First' }));
  assert.match(meta()!, /Second/);

  open('c');
  act(() => root.unmount());
  await act(async () => reads.get('c')!({ ...example, id: 'c' }));
  assert.equal(host.textContent, '');
});

test('a refused Done stays on the debrief and says why', async () => {
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief, done: async () => { throw new Error('The flight is not finished.'); } });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  page.click(page.button('Done'));
  await act(async () => {});
  assert.equal(page.text('h1'), 'Debrief');
  assert.match(page.text('.wp-banner'), /The flight is not finished\./);
  page.unmount();
});

test('a flight that starts takes the page from a debrief, which does not come back', async () => {
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  page.update(load('climb-by-itself'));
  assert.equal(page.all('.wp-debrief-head').length, 0);
  page.update(load('start-empty'));
  assert.equal(page.text('h1'), 'Fly');
  page.unmount();
});

test('the flight record opens from More and gives the focus back to More', () => {
  const page = render(load('cruise'));
  const more = page.button('More');
  press(page, more);
  assert.equal(more.getAttribute('aria-expanded'), 'true');
  press(page, page.find('.wp-menu__item'));
  assert.ok(!page.find('.wp-sheet').hidden);
  assert.equal(page.find('.wp-menu').hidden, true);
  page.click('.wp-dialog-backdrop');
  assert.ok(page.find('.wp-sheet').hidden);
  assert.equal(focused(), more);
  page.unmount();
});

test('the tools sheet is the same column, a dialog only while it is open', () => {
  const page = render(load('cruise'));
  const side = page.find('.wp-app__side');
  assert.equal(side.getAttribute('role'), null);
  assert.equal(side.hidden, false);
  const opener = page.find('.wp-tool-strip');
  press(page, opener);
  assert.equal(side.getAttribute('role'), 'dialog');
  assert.equal(opener.getAttribute('aria-expanded'), 'true');
  assert.equal(focused().textContent, 'Apps');
  assert.equal(side.querySelectorAll('.wp-status-row').length, 2);
  page.click('.wp-app__scrim');
  assert.equal(side.getAttribute('role'), null);
  assert.equal(focused(), opener);
  press(page, opener);
  press(page, page.button('Close tools'));
  assert.equal(side.hasAttribute('data-open'), false);
  page.unmount();
});

test('one popover at a time; a click outside closes it where the focus is, Esc returns to its button', () => {
  const page = render(load('cruise'));
  const [first, second] = page.all('.wp-vital__main');
  press(page, first);
  press(page, second);
  assert.deepEqual(openPopovers(page), [second.getAttribute('aria-controls')]);
  assert.equal(first.getAttribute('aria-expanded'), 'false');
  page.click(`#${second.getAttribute('aria-controls')}`);
  assert.equal(openPopovers(page).length, 1, 'a click inside keeps it');
  first.focus();
  page.click('.wp-app__main');
  assert.deepEqual(openPopovers(page), []);
  assert.equal(focused(), first);
  press(page, second);
  first.focus();
  page.key('Escape');
  assert.deepEqual(openPopovers(page), []);
  assert.equal(focused(), second);
  page.unmount();
});

test('a new snapshot leaves the open sheet and the focus alone', () => {
  const page = render(load('cruise'));
  press(page, page.button('Flight record'));
  const title = focused();
  page.update(load('descent'));
  assert.equal(focused(), title);
  assert.ok(!page.find('.wp-sheet').hidden);
  page.unmount();
});

test('a popover stays open over a new snapshot', () => {
  const page = render(load('cruise'));
  press(page, page.find('.wp-vital__main'));
  const [id] = openPopovers(page);
  page.update(load('cruise'));
  assert.deepEqual(openPopovers(page), [id]);
  page.unmount();
});

test('an interruption arriving over an open sheet closes it and asks', () => {
  const page = render(load('cruise'));
  press(page, page.button('Flight record'));
  page.update(load('interrupted-sim-closed'));
  assert.ok(page.find('.wp-sheet').hidden);
  assert.equal(page.all('[data-open]').length, 1);
  assert.equal(focused(), page.find('.wp-dialog__title'));
  page.unmount();
});

test('the arrows pin the probe on the profile and Esc takes it away', () => {
  const page = render(load('cruise'));
  const chart = page.find<SVGElement>('.wp-profile__svg');
  const probe = () => page.find('.wp-profile__probe');
  assert.ok(probe().hasAttribute('hidden'));
  act(() => { chart.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true })); });
  assert.ok(!probe().hasAttribute('hidden'));
  const first = probe().textContent!;
  assert.match(first, /^\d\d:\d\dZ · /);
  act(() => { chart.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true })); });
  assert.notEqual(probe().textContent, first);
  page.key('Escape');
  assert.ok(probe().hasAttribute('hidden'));
  chart.getBoundingClientRect = () => ({ left: 0, width: 100 }) as DOMRect;
  page.click(chart);
  assert.ok(!probe().hasAttribute('hidden'));
  page.click('.wp-app__main');
  assert.ok(probe().hasAttribute('hidden'));
  page.unmount();
});

test('the tool strip is quiet while all is well and says what is wrong when the sim is not', () => {
  const page = render(load('cruise'));
  assert.equal(page.text('.wp-tool-strip'), 'Apps: Apps: all running');
  page.update(load('sim-silent'));
  assert.match(page.text('.wp-tool-strip__forward'), /sim.*No data, /);
  assert.equal(page.find('.wp-tool-strip__forward').dataset.status, 'stale');
  page.update(load('interrupted-sim-closed'));
  assert.match(page.text('.wp-tool-strip__forward'), /Stopped \d\d:\d\dZ/);
  const paused = load('cruise');
  paused.sim.state = 'paused';
  page.update(paused);
  assert.match(page.text('.wp-tool-strip__forward'), /Paused, /);
  page.unmount();
});

test('the recorder failing is a warning, never an error colour', () => {
  const failed = load('cruise');
  failed.recorder.state = 'failed';
  const page = render(failed);
  const row = page.find('.wp-tool-rack__foot .wp-status-row');
  assert.equal(row.dataset.status, 'needs-you');
  assert.match(row.textContent!, /Not saving/);
  assert.match(page.text('.wp-tool-strip'), /isn't being saved/);
  assert.equal(page.all('[data-status="error"], [data-tone="error"]').length, 0);
  page.unmount();
});

test('a lost connection shows one banner and keeps the rest', () => {
  const page = render(load('cruise'), { lost: true });
  assert.equal(page.all('.wp-banner').length, 1);
  assert.match(page.find('.wp-app__banner').textContent!, /./);
  assert.equal(page.all('.wp-now-band .wp-vital').length > 0, true);
  page.update(null, false);
  assert.equal(page.all('.wp-banner').length, 0);
  page.unmount();
});

test('the rail has four places, and every one is a link in every state', () => {
  const links = (page: Page) => page.all('.wp-nav-rail__item').filter((a) => a.hasAttribute('href')).map((a) => a.textContent);
  const page = render(null);
  assert.deepEqual(links(page), ['Fly', 'Flows', 'Logbook', 'Settings']);
  page.update(load('start-empty'));
  assert.deepEqual(links(page), ['Fly', 'Flows', 'Logbook', 'Settings']);
  assert.equal(page.all('.wp-nav-rail__item[aria-disabled="true"]').length, 0);
  page.unmount();
});

test('while the flight is interrupted nothing is written beside the aircraft, where the gap is named', () => {
  const page = render(load('interrupted-restart'));
  assert.equal(page.all('.wp-profile__next').length, 0);
  assert.match(page.text('.wp-profile__mark'), /^Not recorded /);
  page.unmount();
});

test('a gap named to the right of its start stays above the words beside the aircraft', () => {
  const early = load('climb');
  const { points, gaps } = early.flight!.profile;
  const off = points.findIndex((p) => (p.heightFt ?? 0) > 100);
  gaps.push({ from: points[off].at, to: points[off + 1].at });
  const page = render(early);
  const y = (selector: string) => parseFloat(page.find(selector).getAttribute('y')!);
  assert.equal(page.find('.wp-profile__mark').getAttribute('text-anchor'), 'start');
  assert.ok(y('.wp-profile__mark') <= y('.wp-profile__next') - 10);
  page.unmount();
});

const strip = (change: (s: ReturnType<typeof load>) => void, lost = false) => {
  const s = load('cruise');
  change(s);
  const page = render(s, { lost });
  const words = page.text('.wp-profile__chart svg');
  const gear = page.all('.wp-profile__gear').length;
  page.unmount();
  return { words, gear };
};

test('the strip says on the ground only for an aircraft that is', () => {
  const unknown = strip((s) => Object.assign(s.flight!.profile.points.at(-1)!,
    { heightFt: null, altitudeFt: null, pressureAltitudeFt: null, onGround: null }));
  assert.match(unknown.words, /height not recorded, \d+ min in the air/);
  assert.doesNotMatch(unknown.words, /on the ground/);
  assert.equal(unknown.gear, 0);

  // Below the departure field the drawn height is 0.
  const low = strip((s) => Object.assign(s.flight!.profile.points.at(-1)!,
    { heightFt: 0, altitudeFt: 400, pressureAltitudeFt: 400, onGround: false }));
  assert.match(low.words, /400 ft, \d+ min in the air/);
  assert.equal(low.gear, 0);

  const under = strip((s) => Object.assign(s.flight!.profile.points.at(-1)!,
    { heightFt: 0, altitudeFt: -1240, pressureAltitudeFt: -1240, onGround: false }));
  assert.match(under.words, /1,200 ft below sea level, \d+ min in the air/);

  const landing = strip((s) => Object.assign(s.flight!.profile.points.at(-1)!, { onGround: true }));
  assert.match(landing.words, /on the ground/);
  assert.doesNotMatch(landing.words, /min in the air/);
});

test('the strip shows the last reading as the last one when the aircraft is not being read', () => {
  assert.doesNotMatch(strip(() => {}).words, /Last seen/);
  assert.match(strip((s) => { s.sim.state = 'paused'; }).words, /Last seen \d\d:\d\dZ/);
  assert.match(strip(() => {}, true).words, /Last seen \d\d:\d\dZ/);
});
