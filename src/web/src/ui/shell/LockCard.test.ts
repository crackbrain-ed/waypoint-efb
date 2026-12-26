import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

Object.assign(globalThis, { MutationObserver: window.MutationObserver });
const LockCard = await part('shell/LockCard');
const nav = { places: [{ id: 'fly', name: 'Fly', icon: 'flight' }, { id: 'flows', name: 'Flows', icon: 'flows' }], label: 'Places', mark: 'wayPoint' };
const words = { nav, clock: '09:50Z', title: 'Locked', label: 'PIN', unlock: 'Unlock', press: 'lock.unlock', pinPress: 'lock.pin', keys: { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' }, onUnlock: () => {} };
const { document } = window;
const type = (field: HTMLInputElement, pin: string) => act(() => { field.value = pin; field.dispatchEvent(new window.Event('input', { bubbles: true })); });
const enter = (on: Element) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); });

/** Every control that is not in the card and can still be reached. */
const open = (card: Element) => [...document.querySelectorAll<HTMLElement>('button, input, a[href]')]
  .filter((c) => !card.contains(c) && !(c.closest('[inert]') && window.getComputedStyle(c).visibility === 'hidden')).map((c) => c.textContent);

test('risk 1: nothing beside the card can be reached, wherever it stands, and all of it comes back', async () => {
  const beside = draw(h('div', null, h('button', null, 'beside'), h('input'))), dialog = draw(h('button', null, 'dialog'));
  dialog.place.setAttribute('inert', '');
  dialog.place.style.visibility = 'visible';
  const page = (locked: boolean) => h('div', null, h('main', null, h('button', null, 'page')), h('section', null, h('button', null, 'near'), locked && h(LockCard, words)));
  const { place, find, again } = draw(page(false));
  act(() => find('main button').focus());
  again(page(true));
  const card = find('.wl-lock-card');
  assert.deepEqual(open(card), []);
  assert.equal(document.activeElement, find('.wl-pin-field__input'));
  assert.equal(window.getComputedStyle(find('.wl-pin-field__input')).visibility, 'visible');
  // A message that comes while the page is locked.
  const late = document.body.appendChild(document.createElement('div'));
  late.innerHTML = '<button>late</button>';
  const near = find('section').appendChild(document.createElement('button'));
  near.textContent = 'late too';
  await new Promise((ok) => setTimeout(ok));
  assert.deepEqual(open(card), []);
  near.remove();
  again(page(false));
  // 'dialog' was closed off before the lock and still is.
  assert.deepEqual([...document.querySelectorAll('button, input')].filter((c) => !c.closest('[inert]')).map((c) => c.textContent).sort(), ['', 'beside', 'late', 'near', 'page']);
  assert.equal(place.querySelector('[inert]'), null);
  assert.equal(document.activeElement, find('main button'), 'the focus is given back');
  assert.deepEqual([dialog.place.hasAttribute('inert'), dialog.place.style.visibility], [true, 'visible'], 'what was so before stays so');
  assert.equal(beside.place.style.visibility, '');
  late.remove();
});

test('risk 1: the card fills the window, on a full ground, over every other layer', () => {
  const read = (file: string) => readFileSync(new URL(`../../../../../design-system/line/${file}`, import.meta.url), 'utf8');
  assert.match(read('components/lock-card.css'), /\.wl-lock-card \{ position: fixed; inset: 0; z-index: var\(--wl-layer-lock\);[^}]*background: var\(--wl-color-ground\)/);
  const layers = [...read('tokens.css').matchAll(/--wl-layer-(\w+): (\d+)/g)].map(([, name, n]) => [name, +n] as const).sort((a, b) => b[1] - a[1]);
  assert.equal(layers[0][0], 'lock');
  assert.ok(layers[1][1] < layers[0][1]);
});

test('risk 1: a field behind the lock has the focus no longer, also where the card takes none and nobody knows inert', () => {
  const page = (locked: boolean) => h('div', null, h('input', { id: 'behind' }), locked && h(LockCard, { ...words, waiting: true }));
  const { find, again } = draw(page(false));
  act(() => find('#behind').focus());
  assert.equal(document.activeElement, find('#behind'));
  again(page(true));
  assert.equal(document.activeElement, document.body);
});

test('the time, the mark and the places are there as on the page, and no place can be pressed', () => {
  const { place, find, again } = draw(h(LockCard, words));
  assert.equal(find('.wl-header__clock').textContent, '09:50Z');
  assert.equal(find('nav').getAttribute('aria-label'), 'Places');
  assert.deepEqual([...place.querySelectorAll<HTMLButtonElement>('nav button')].map((b) => [b.textContent, b.disabled, b.getAttribute('aria-current')]), [['Fly', true, null], ['Flows', true, null]]);
  assert.equal(find('.wl-nav-rail__mark').getAttribute('aria-label'), 'wayPoint');
  assert.equal(find('.wl-lock-card__mark').getAttribute('aria-hidden'), 'true');
  // Of the head only the clock: nothing of the flight.
  assert.equal(find('header').textContent, '09:50Z');
  again(h(LockCard, { ...words, old: true }));
  assert.equal(find('.wl-header__clock').dataset.state, 'stale');
});

test('the PIN is given once by Enter or the button, is gone from the field, and stands in no attribute', () => {
  const given: string[] = [], { find, place } = draw(h(LockCard, { ...words, onUnlock: (pin: string) => given.push(pin) }));
  const field = find<HTMLInputElement>('input'), button = find('.wl-lock-card__middle > .wl-button');
  assert.deepEqual([field.type, field.inputMode, field.autocomplete, field.maxLength], ['password', 'numeric', 'off', 8]);
  click(button);
  assert.deepEqual(given, []);
  type(field, '2580');
  assert.ok(!place.innerHTML.includes('2580'));
  enter(field);
  assert.equal(field.value, '');
  type(field, '1470');
  click(button);
  assert.deepEqual(given, ['2580', '1470']);
});

test('a wrong PIN and a wait are said at the field; while it waits or is busy nothing can be sent, then the field has the focus again', () => {
  let given = 0;
  const at = (props: object) => h(LockCard, { ...words, onUnlock: () => { given++; }, ...props });
  const { find, again } = draw(at({ message: 'Wrong PIN.', notes: ['1 thing waits for you.'] }));
  const field = find<HTMLInputElement>('input');
  assert.equal(field.getAttribute('aria-invalid'), 'true');
  assert.equal(document.getElementById(field.getAttribute('aria-describedby')!)!.textContent, 'Wrong PIN.');
  assert.equal(find('.wl-lock-card__note').textContent, '1 thing waits for you.');
  assert.equal(document.getElementById(find('[role="dialog"]').getAttribute('aria-labelledby')!)!.textContent, 'Locked');
  for (const props of [{ waiting: true, message: 'Wait 30 s, then try again.' }, { busy: true }]) {
    again(at(props));
    field.value = '2580';
    enter(field);
    click(find('.wl-lock-card__middle > .wl-button'));
    assert.equal(field.disabled, true);
  }
  assert.equal(given, 0);
  act(() => field.blur());
  again(at({}));
  assert.equal(document.activeElement, field);
});

test('the tablet types with the page\'s own keys: they are named, stand in the card alone, and take no focus from the sim', () => {
  const given: string[] = [], { find, place } = draw(h(LockCard, { ...words, tablet: true, onUnlock: (pin: string) => given.push(pin) }));
  assert.notEqual(document.activeElement, find('input'));
  assert.equal(find('[role="group"]').getAttribute('aria-label'), 'Keys for the PIN');
  const key = (text: string) => click([...place.querySelectorAll('.wl-pin-field__keys button')].find((b) => b.textContent === text)!);
  for (const text of ['1', '2', 'Clear', '2', '5', '9', 'Delete', '8', '0']) key(text);
  click(find('.wl-lock-card__middle > .wl-button'));
  assert.deepEqual(given, ['2580']);
});
