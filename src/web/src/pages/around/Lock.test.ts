// The lock: nothing of the flight under it, the PIN goes to the core alone, and what it says to a try.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { act, close, document, window } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';
import { newPin } from '../../testing/pins.ts';
import { load } from '../../testing/snapshots.ts';
import { locked } from '../../testing/standing.ts';

after(close);
const PIN = newPin();
const lockOf = (more: object = {}) => ({ locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'pc' as const, ...more });
const FORGOT = "Forgot it? Choose Remove PIN at wayPoint's icon in the Windows tray.";
const field = () => document.querySelector<HTMLInputElement>('.wl-lock-card input')!;
const type = (pin: string) => act(() => { Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field(), pin); field().dispatchEvent(new window.Event('input', { bubbles: true })); });
const said = () => document.querySelector('.wl-pin-field__error')!.textContent;
const enter = async () => { act(() => { field().dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); }); await tick(); };

test('no picture is behind the locked page, whatever was chosen', async () => {
  const s = { ...load('vatsim-cruise'), wallpaper: { id: 'golden-coast', own: false, strength: 45, tint: 'theme', showAircraft: false } } as Snapshot, pictures = () => document.querySelectorAll('.wl-sky-ground__picture').length;
  const open = await openLine(s, { lock: { pinSet: true } });
  assert.equal(pictures(), 1);
  open.end();
  const shut = await openLine(s, { lock: lockOf() });
  assert.equal(document.querySelectorAll('.wl-lock-card').length, 1);
  assert.equal(pictures(), 0);
  shut.end();
});

test('risk 5: a flight that was open leaves nothing in the document once the page is locked', async () => {
  for (const name of ['vatsim-cruise', 'interrupted-sim-closed', 'closing-countdown'] as const) {
    const s = load(name), { page, sent, end } = await openLine(s, { lock: { pinSet: true } });
    // What the page held: the callsign, the route and every value it drew.
    const held = new Set([...document.querySelectorAll('.wl-header__id, .wl-header__route b, [data-v^="air."] [class*="figure"], [data-v^="int."] [class*="figure"], [data-v="sim.state"]')].map((e) => e.textContent!.trim()).filter((t) => t.length > 2));
    if (name !== 'closing-countdown') assert.ok(held.size > 3, `${name}: ${[...held]}`);
    page.update(s, false, lockOf({ asksWaiting: 1 }));
    await tick();
    const all = document.body.innerHTML;
    assert.equal(document.querySelectorAll('.wl-lock-card').length, 1);
    for (const value of held) assert.ok(!all.includes(value), `${name}: ${value}`);
    for (const other of ['XEXA', 'XEXB', 'XAMPLE', 'XMP123', 'XTWN', 'MSFS']) assert.ok(!all.includes(other), `${name}: ${other}`);
    assert.equal(document.querySelectorAll('[data-v]:not([data-v="lock.card"], [data-v="head.clock"]), .wl-banner, .wl-toast, .wl-popover, .wl-dialog').length, 0);
    // What the lock itself told is all that is said of what waits.
    assert.deepEqual([...document.querySelectorAll('.wl-lock-card__note')].map((e) => e.textContent), [FORGOT, '1 ask is waiting']);
    assert.deepEqual(sent, []);
    end();
  }
});

test('risk 5: it asks the core for nothing', async () => {
  const urls: string[] = [], { end } = await openLine(null as unknown as Snapshot, { lock: lockOf() }), real = globalThis.fetch;
  globalThis.fetch = ((url: string) => { urls.push(url); return new Promise(() => {}); }) as typeof fetch;
  await tick();
  globalThis.fetch = real;
  end();
  assert.deepEqual(urls, []);
});

test('the PIN goes to the core once, and a wrong one is said until something is typed', async () => {
  const { sent, end } = await locked();
  assert.equal(document.activeElement, field());
  assert.equal(document.querySelector('h1')!.textContent, 'Unlock wayPoint');
  assert.equal(document.querySelector('nav [role="img"]')!.getAttribute('aria-label'), 'wayPoint');
  assert.deepEqual([...document.querySelectorAll<HTMLButtonElement>('nav button')].map((b) => [b.textContent, b.disabled]), [['Fly', true], ['Flows', true], ['Logbook', true], ['Settings', true]]);
  assert.match(document.querySelector('.wl-header__clock')!.textContent!, /^\d\d:\d\dZ$/);
  type(PIN);
  await enter();
  await enter();
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/lock/unlock', { pin: PIN }]]);
  assert.ok(!document.body.innerHTML.includes(PIN));
  await sent[0].answer({ error: { code: 'wrong-pin', message: 'Wrong PIN.' } }, 403);
  assert.equal(said(), 'Wrong PIN.');
  assert.equal(document.activeElement, field(), 'the next try can be typed at once');
  type('1');
  assert.equal(said(), '');
  end();
});

test('no answer to the PIN: it says what to check, and the next try can be typed', async () => {
  const { end } = await locked(), real = globalThis.fetch;
  try {
    type(PIN);
    globalThis.fetch = (() => Promise.reject(new TypeError('no answer'))) as typeof fetch;
    await enter();
    assert.equal(said(), "wayPoint isn't answering. Check that it is running on the PC, then enter the PIN again.");
    type(PIN);
    assert.equal(said(), '');
  } finally { globalThis.fetch = real; end(); }
});

test('too many tries: how long to wait is said, and nothing can be pressed until then', async () => {
  const { end } = await locked({ waitSeconds: 30 });
  assert.equal(said(), 'Wait 30 s, then try again.');
  assert.ok(field().disabled && document.querySelector<HTMLButtonElement>('[data-press="lock.unlock"]')!.disabled);
  end();
});

test('how many asks and messages wait is on the lock, and nothing where none does', async () => {
  const notes = () => [...document.querySelectorAll('.wl-lock-card__note')].map((e) => e.textContent);
  for (const [asksWaiting, messagesWaiting, said] of [[0, 1, ['1 message is waiting']], [0, 3, ['3 messages are waiting']], [2, 1, ['2 asks are waiting', '1 message is waiting']], [0, 0, []], [0, undefined, []]] as const) {
    const { end } = await locked({ asksWaiting, messagesWaiting });
    assert.deepEqual(notes(), [FORGOT, ...said]);
    end();
  }
});

test('V1b: the PC says how to go on without the PIN; a phone, and a page that does not know yet where it is, names the PC and no more', async () => {
  const says = () => document.querySelector('.wl-lock-card__note')!.textContent;
  const pc = await locked();
  assert.equal(says(), FORGOT);
  pc.end();
  for (const here of ['device', undefined] as const) {
    const { end } = await locked({ here });
    assert.equal(says(), 'Forgot it? Look on the PC.');
    assert.doesNotMatch(document.querySelector('.wl-lock-card')!.textContent!, /tray|Remove/i);
    end();
  }
});
