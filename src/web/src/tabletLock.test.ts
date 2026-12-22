// The tablet's version: the PIN is pressed on the page's own keys, its token stays in the page's memory, and what belongs to the
// PC is named with "On the PC." and not offered. The page here is the tablet's one (testing/dom.ts).
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError, type LockState } from './answer.ts';
import { newPin } from './testing/pins.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import type { Page } from './testing/dom.ts';

process.env.WAYPOINT_PAGE = 'tablet';
const { act, close, document, render } = await import('./testing/dom.ts');
after(close);

const PIN = newPin();
const tick = () => act(async () => {});
const lock = (over: Partial<LockState> = {}): LockState => ({ locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'pc', ...over });
const keys = (page: Page, ...names: string[]) => names.forEach((name) => page.click(page.all('.tablet-keys button').find((b) => b.textContent === name)!));
const typed = (page: Page) => page.find<HTMLInputElement>('#unlock-pin').value;
/** The titles of the lines that say "On the PC." */
const pcLines = (page: Page) => page.all('.wp-list-row').filter((r) => r.querySelector('.wp-list-row__meta')?.textContent === 'On the PC.')
  .map((r) => { assert.equal(r.querySelectorAll('button, input, a').length, 0); return r.querySelector('.wp-list-row__title')!.textContent; });
async function at(page: Page, place: string, tab?: string) {
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === place)!);
  await tick();
  if (tab) page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === tab)!);
  await tick();
}

test('the PIN is pressed on the page\'s own keys, and nothing takes the sim\'s keyboard', async () => {
  const tried: string[] = [];
  const page = render(null, { lock: lock(), unlock: async (pin) => { tried.push(pin); throw new CoreError('Wrong PIN.', 403, 'wrong-pin'); } });
  assert.deepEqual(page.all('.tablet-keys button').map((b) => b.textContent), ['1', '2', '3', '4', '5', '6', '7', '8', '9', 'Clear', '0', 'Delete']);
  assert.notEqual(document.activeElement, page.find('#unlock-pin'));
  keys(page, ...'123', 'Delete');
  assert.equal(typed(page), '12');
  keys(page, 'Clear');
  assert.equal(typed(page), '');
  keys(page, ...PIN, '1');
  assert.equal(typed(page), PIN, 'eight at most');
  page.click(page.button('Unlock'));
  await tick();
  assert.deepEqual(tried, [PIN]);
  assert.equal(page.text('.wp-field__error'), 'Wrong PIN.');
  assert.equal(typed(page), '');
  keys(page, '1');
  assert.equal(page.text('.wp-field__error'), '', 'a new try takes the word away');
  page.unmount();
});

test('while it waits after wrong PINs the keys wait too', () => {
  const page = render(null, { lock: lock({ waitSeconds: 30 }) });
  assert.ok(page.all('.tablet-keys button').every((b) => (b as HTMLButtonElement).disabled));
  page.unmount();
});

test('Settings names what belongs to the PC and offers none of it', async () => {
  const view = loadSetup('apps');
  const page = render(load('start-recent'), { lock: lock({ locked: false }), setup: view, postSetup: async () => view });
  const lines: Record<string, (string | null)[]> = {};
  for (const tab of ['Appearance', 'Window', 'Phone and tablet', 'Logbook', 'Reset', 'About']) {
    await at(page, 'Settings', tab);
    lines[tab] = pcLines(page);
  }
  assert.deepEqual(lines, {
    Appearance: ['Add your own pictures'],
    Window: ['Keep wayPoint on top', 'Keep the PC awake during a flight'],
    'Phone and tablet': ['Open wayPoint on my phone or tablet', 'PIN, and when wayPoint locks', "In the sim's tablet"],
    Logbook: ['Backups of your logbook'],
    Reset: ['Reset wayPoint'],
    About: ['Updates of wayPoint'],
  });
  page.unmount();
});

test('Flows shows what starts, and leaves changing it to the PC; the accounts and the key to nothing else', async () => {
  const view = loadSetup('apps');
  const page = render(load('start-recent'), { lock: lock({ locked: false }), setup: view, postSetup: async () => view });
  await at(page, 'Flows');
  assert.deepEqual(pcLines(page), ['Which apps wayPoint starts and closes, and in which order']);
  assert.equal(page.all('.wp-flow-step__move, .wp-flow-mains, .wp-flow-step__panel').length, 0);
  assert.ok(page.all('.wp-flow-step__state').some((s) => /^(On|Off)$/.test(s.textContent!)));
  page.click(page.button('Flightradar24 account'));
  await tick();
  assert.ok(pcLines(page).includes('Flightradar24 API token'));
  assert.equal(page.all('#fr24-in, input[type="password"]').length, 0);
  assert.equal(page.all('#fr24-ceiling-in').length, 1, 'the limit is no secret');
  page.unmount();
});

test('a program that has changed is told, and answered on the PC', () => {
  const page = render(load('app-changed-start'), { lock: lock({ locked: false }) });
  const banner = page.all('.wp-banner').find((b) => /has changed since you added it/.test(b.textContent!))!;
  assert.match(banner.textContent!, /Answer on the PC\./);
  assert.equal(banner.querySelectorAll('button').length, 0);
  page.unmount();
});
