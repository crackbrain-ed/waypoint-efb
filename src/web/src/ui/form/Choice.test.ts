import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const Choice = await part('form/Choice');
const themes = [{ id: 'dark', text: 'Dark' }, { id: 'light', text: 'Light' }, { id: 'windows', text: 'As Windows' }];
const words = { options: themes, value: 'dark', label: 'Theme', press: 'set.theme', onPick: () => {} };
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
const radios = (place: Element) => [...place.querySelectorAll<HTMLButtonElement>('[role="radio"]')];

test('every option is there to see, the chosen one is marked, and only it is reached by Tab', () => {
  const { find, place } = draw(h(Choice, words));
  assert.equal(find('[role="radiogroup"]').getAttribute('aria-label'), 'Theme');
  assert.deepEqual(radios(place).map((r) => [r.textContent, r.getAttribute('aria-checked'), r.tabIndex, r.dataset.press, r.value]), [
    ['Dark', 'true', 0, 'set.theme', 'dark'], ['Light', 'false', -1, 'set.theme', 'light'], ['As Windows', 'false', -1, 'set.theme', 'windows']]);
});

test('a press takes the option it is on, and the chosen one tells nothing', () => {
  const told: string[] = [], { place } = draw(h(Choice, { ...words, onPick: (id: string) => told.push(id) }));
  click(radios(place)[2]);
  click(radios(place)[0]);
  assert.deepEqual(told, ['windows']);
});

test('the arrows move and take, past the end to the start; an option that is off is passed over', () => {
  let value = 'dark', off = false;
  const at = () => h(Choice, { ...words, value, options: themes.map((t) => ({ ...t, disabled: off && t.id === 'light' })), onPick: (id: string) => { value = id; again(at()); } });
  const { place, again } = draw(at());
  const press = (name: string) => { key(place.ownerDocument.activeElement!, name); return [value, (place.ownerDocument.activeElement as HTMLButtonElement).value]; };
  radios(place)[0].focus();
  assert.deepEqual(['ArrowRight', 'ArrowDown', 'ArrowRight', 'ArrowLeft', 'ArrowUp', 'Home', 'End'].map(press),
    ['light', 'windows', 'dark', 'windows', 'light', 'dark', 'windows'].map((v) => [v, v]));
  press('Home');
  off = true;
  again(at());
  assert.deepEqual(press('ArrowRight'), ['windows', 'windows']);
  assert.deepEqual(press('a'), ['windows', 'windows']);
});

test('with signs the chosen one has a check, without them none', () => {
  const { place, again } = draw(h(Choice, { ...words, value: 'on', options: [{ id: 'on', text: 'Online', icon: 'globe' }, { id: 'off', text: 'Offline', icon: 'power' }] }));
  const signs = () => radios(place).map((r) => [...r.querySelectorAll('use')].map((u) => u.getAttribute('href')));
  assert.deepEqual(signs(), [['#wl-i-globe', '#wl-i-check'], ['#wl-i-power']]);
  again(h(Choice, words));
  assert.deepEqual(signs(), [[], [], []]);
});

test('busy and disabled tell nothing, by a press or an arrow', () => {
  let told = 0;
  for (const props of [{ busy: true }, { disabled: true }]) {
    const { place } = draw(h(Choice, { ...words, ...props, onPick: () => { told++; } }));
    radios(place)[0].focus();
    key(radios(place)[0], 'ArrowRight');
    click(radios(place)[1]);
    assert.equal(place.querySelectorAll('.wl-working-ring').length, 'busy' in props ? 1 : 0);
  }
  assert.equal(told, 0);
});

test('a value it does not know marks none, and the first can be reached', () => {
  const { place } = draw(h(Choice, { ...words, value: null }));
  assert.deepEqual(radios(place).map((r) => [r.getAttribute('aria-checked'), r.tabIndex]), [['false', 0], ['false', -1], ['false', -1]]);
});

test('risk 4: a fourth option, a single one and a long one are refused', () => {
  const quiet = console.error, stop = (e: { preventDefault(): void }) => e.preventDefault();
  console.error = () => {};
  window.addEventListener('error', stop as never);
  try {
    for (const [options, why] of [
      [[...themes, { id: 'sky', text: 'Sky' }], /choice-of-4/], [themes.slice(0, 1), /choice-of-1/], [[themes[0], { id: 'sun', text: 'By the sun now' }], /choice-too-long-sun/],
    ] as const) assert.throws(() => draw(h(Choice, { ...words, options })), why);
    draw(h(Choice, { ...words, options: [themes[0], { id: 'sun', text: 'Twelve signs' }] }));
  } finally {
    console.error = quiet;
    window.removeEventListener('error', stop as never);
  }
});

test('on a phone the options stand side by side while each has room, else under each other', () => {
  const stacked = (options: object[], more = {}) => draw(h(Choice, { ...words, options, ...more })).find('.wl-choice').className.includes('wl-choice--stack');
  const signs = themes.map((t) => ({ ...t, icon: 'globe' })), long = [...themes.slice(0, 2), { id: 'long', text: 'Eleven long' }];
  assert.deepEqual([stacked(themes), stacked(long), stacked(signs), stacked(long.slice(1)), stacked(long, { small: true }), stacked(signs.slice(0, 2)), stacked([signs[0], { ...signs[1], text: 'Twelve signs' }])], [false, true, true, false, false, false, true]);
  assert.match(readFileSync(new URL('../../../../../design-system/line/components/choice.css', import.meta.url), 'utf8'), /\.wl-choice--wide \.wl-choice__option \{[^}]*min-width: 0;[^}]*overflow-wrap: anywhere; white-space: normal/);
});

test('beside the boxes its label is in its frame, once for the eye and once for a screen reader, and all of an option is its press', () => {
  const told: string[] = [], { find, place } = draw(h(Choice, { ...words, options: [{ id: 'net', text: 'Online', icon: 'globe' }, { id: 'off', text: 'Offline', icon: 'power' }], value: 'net', label: 'Network', boxed: true, onPick: (id: string) => told.push(id) }));
  assert.equal(find('[role="radiogroup"]').getAttribute('aria-label'), 'Network');
  assert.deepEqual([find('.wl-choice__label').textContent, find('.wl-choice__label').getAttribute('aria-hidden'), find('.wl-choice__label').dataset.align], ['Network', 'true', 'label']);
  assert.deepEqual(radios(place).map((r) => [r.textContent, r.children.length, r.children[0].className]), [['Online', 1, 'wl-choice__plate'], ['Offline', 1, 'wl-choice__plate']]);
  click(radios(place)[1].firstElementChild!);
  assert.deepEqual(told, ['off']);
});
