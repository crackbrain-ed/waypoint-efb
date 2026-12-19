import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { flightNotes, flyLines, hints, noteFoot, noteSettings, places, tips } from './tips.ts';
import { ringStart } from './countdown.ts';
import { windowOpen } from './windowMessages.ts';
import { forYou, type AskQueueView } from './asks.ts';

after(close);
const tick = () => act(async () => {});
const guide = readFileSync(new URL('../../../design-system/content-guide.md', import.meta.url), 'utf8');
/** The string column of a row of the guide's tables, by its key. */
const said = (key: string) => guide.split('\n').find((l) => l.startsWith(`| ${key} |`))?.split(' | ')[3];

test('the place lines, hints and tips are the strings of content-guide §28', () => {
  for (const [id, place] of Object.entries(places)) assert.equal(place.line, said(`place.${id}`), id);
  for (const [id, words] of Object.entries(hints)) assert.equal(words, said(`hint.fly.${id}`), id);
  const keys: Record<keyof typeof tips, string> = {
    vatsim: 'tip.flows.vatsim', vpilot: 'tip.flows.vpilot', pegasus: 'tip.flows.pegasus', actions: 'tip.flows.actions', apps: 'tip.flows.apps',
    countdown: 'tip.countdown', import: 'tip.log.import', tablet: 'tip.set.tablet', pin: 'tip.set.pin',
  };
  for (const [id, key] of Object.entries(keys)) assert.equal(tips[id as keyof typeof tips], said(key), key);
});

test('the Notifications rows are the strings of content-guide §29, the example aircraft left out', () => {
  const settingsRows = guide.split('\n').filter((l) => l.startsWith('| set.note.'));
  assert.equal(settingsRows.length, 5);
  for (const { title, help } of noteSettings) {
    const row = settingsRows.find((l) => l.split(' | ')[2] === title)!;
    assert.ok(row, title);
    assert.equal(row.split(' | ')[3].replace('in the Fenix', 'in your aircraft'), help);
  }
  assert.match(settingsRows.at(-1)!, new RegExp(noteFoot.replace('.', '\\.')));
});

test('the In flight rows are the strings of content-guide §29', () => {
  const rows = guide.split('\n').filter((l) => l.startsWith('| set.flight.')).map((l) => l.split(' | ').slice(2, 4));
  assert.deepEqual(flightNotes.map(({ title, help }) => [title, help]), rows);
});

async function nav(page: Page, place: string) {
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === place)!);
  await tick();
}

test('each of the four places says where you are in the header, with the date under the clock', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections') });
  for (const [label, id] of [['Fly', 'fly'], ['Flows', 'flows'], ['Logbook', 'logbook'], ['Settings', 'settings']] as const) {
    await nav(page, label);
    assert.equal(page.text('.wp-place__name'), places[id].name);
    assert.equal(page.text('.wp-place__line'), id === 'fly' ? flyLines.free : places[id].line);
    assert.match(page.text('.wp-clock__date'), /^[A-Z][a-z]{2} \d{1,2} [A-Z][a-z]{2}$/);
  }
  page.unmount();
});

test('a tip opens on a click and with Enter, closes on a second click, and says what it is about', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections') });
  await nav(page, 'Flows');
  const trigger = page.find<HTMLButtonElement>('[aria-controls="tip-flow-actions"]');
  assert.equal(trigger.getAttribute('aria-label'), 'About Account and Swap');
  assert.equal(page.find('#tip-flow-actions').hidden, true);
  page.click(trigger);
  assert.equal(page.find('#tip-flow-actions').hidden, false);
  assert.equal(page.text('#tip-flow-actions'), tips.actions);
  page.click(trigger);
  assert.equal(page.find('#tip-flow-actions').hidden, true);
  // A button: Enter and Space press it.
  assert.equal(trigger.tagName, 'BUTTON');
  page.unmount();
});

test('a tip opens after the mouse rests 500 ms, and closes when it leaves; a click keeps it', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections') });
  await nav(page, 'Flows');
  const anchor = page.find('[aria-controls="tip-flow-actions"]').closest('.wp-tip')!;
  const move = (type: string) => act(() => { anchor.dispatchEvent(new window.PointerEvent(type, { pointerType: 'mouse', bubbles: true })); });
  const wait = (ms: number) => act(() => new Promise((r) => setTimeout(r, ms)));
  move('pointerover');
  await wait(200);
  assert.equal(page.find('#tip-flow-actions').hidden, true, 'not before 500 ms');
  await wait(400);
  assert.equal(page.find('#tip-flow-actions').hidden, false);
  move('pointerout');
  assert.equal(page.find('#tip-flow-actions').hidden, true);
  move('pointerover');
  await wait(600);
  page.click(page.find('[aria-controls="tip-flow-actions"]'));
  move('pointerout');
  assert.equal(page.find('#tip-flow-actions').hidden, false, 'a click keeps it');
  page.unmount();
});

test('Show tips off hides the hints and tips and keeps the place line', async () => {
  const page = render({ ...load('start-empty'), look: { panelOpacity: 100, showTips: false, reduceMotion: false } }, { setup: loadSetup('connections') });
  await nav(page, 'Flows');
  assert.equal(window.document.documentElement.getAttribute('data-tips'), 'off');
  const css = readFileSync(new URL('../../../design-system/components.css', import.meta.url), 'utf8');
  assert.match(css, /:root\[data-tips="off"\] :is\(\.wp-tip, \.wp-hint\) \{ display: none; \}/);
  assert.equal(page.all('.wp-place__line').length, 1);
  page.unmount();
  window.document.documentElement.removeAttribute('data-tips');
});

test('Settings › Notifications has nine switches in two groups, all on, each posted on its own, and says when they show', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('connections') });
  await nav(page, 'Settings');
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Notifications')!);
  await tick();
  const switches = page.all('section[aria-label="Notifications"] [role="switch"]');
  assert.deepEqual(switches.map((s) => [s.getAttribute('aria-label'), s.getAttribute('aria-checked')]),
    [['wayPoint needs you', 'true'], ['Countdown starting', 'true'], ['Flight done', 'true'], ['Updates', 'true'],
      ...flightNotes.map(({ title }) => [title, 'true'])]);
  assert.equal(page.text('section[aria-label="Notifications"] h3'), 'In flight');
  page.click(switches[6]);
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['notifications', { atcMessages: false }]);
  page.click(switches[1]);
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['notifications', { countdown: false }]);
  page.click(switches[3]);
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['notifications', { updates: false }]);
  assert.match(page.text('section[aria-label="Notifications"]'), /Shown only when the wayPoint window is not in front\./);
  // The first four drawn as Windows shows them, with the diamond and the name.
  assert.equal(page.all('.wp-win-toast').length, 4);
  assert.ok(page.all('.wp-win-toast__head').every((h) => h.querySelector('.wp-mark') && h.textContent!.includes('wayPoint')));
  page.unmount();
});

test('the countdown ring starts where the countdown stands and never before its full length', () => {
  assert.deepEqual(ringStart(10), { total: 10, delay: -0, remaining: 1 });
  assert.deepEqual(ringStart(4), { total: 10, delay: -6, remaining: 0.4 });
  assert.deepEqual(ringStart(12), { total: 12, delay: -0, remaining: 1 });
  assert.equal(ringStart(-1).remaining, 0);
});

test("vPilot's countdown in the bar draws the ring beside Stop", () => {
  const s = load('vatsim-connect');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'connect')!, {
    state: 'current', title: 'Connecting vPilot', line: 'Press Stop to connect yourself.', said: true, countdown: { round: 2, secondsLeft: 4 },
  });
  const page = render(s);
  const ring = page.find('.wp-ask__actions > .wp-countdown');
  assert.equal(ring.dataset.state, 'running');
  assert.equal(ring.style.getPropertyValue('--remaining'), '0.4');
  assert.equal(page.find<SVGElement>('.wp-countdown__fill').style.animationDelay, '-6s');
  assert.ok(page.button('Stop'));
  page.unmount();
});

test('the later count wears the needs-you fill only for something the pilot does', () => {
  const ask = (window?: 'working') => ({ id: 'x', title: '', tool: '', icon: '', tint: '', when: '', state: 'later', ask: { window } }) as unknown as AskQueueView['later'][number];
  const queue = (...later: AskQueueView['later']) => ({ current: null, later, closed: [], items: later });
  assert.equal(forYou(queue(ask('working'))), false);
  assert.equal(forYou(queue(ask('working'), ask())), true);
});

test("the window's message opens the flight or a debrief, and nothing else", () => {
  assert.deepEqual(windowOpen({ open: 'flight' }), { open: 'flight' });
  assert.deepEqual(windowOpen({ open: 'debrief', id: 'f1' }), { open: 'debrief', id: 'f1' });
  assert.equal(windowOpen({ open: 'debrief' }), null);
  assert.equal(windowOpen('flight'), null);
  assert.equal(windowOpen({ open: 'settings' }), null);
});
