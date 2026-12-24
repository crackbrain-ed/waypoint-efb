import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const save = { text: 'Save', name: 'Save: Pilot name' };
const TextField = await part('form/TextField');
const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
const type = (one: HTMLInputElement, text: string) => act(() => { set.call(one, text); one.dispatchEvent(new window.Event('input', { bubbles: true })); });
const enter = (on: Element) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); });
/** Every attribute and every text of what is drawn. */
const page = (place: Element) => place.innerHTML + [...place.querySelectorAll('*')].flatMap((n) => [...n.attributes].map((a) => a.value)).join(' ');

test('its label is tied to it; Enter and the button save what is typed', () => {
  const told: string[] = [], { find } = draw(h(TextField, { label: 'Pilot name', value: 'EXAMPLE', hint: 'Your pilot name', press: 'set.name', save, onSave: (v: string) => told.push(v) }));
  const field = find<HTMLInputElement>('input');
  assert.equal(find('label').getAttribute('for'), field.id);
  assert.deepEqual([field.value, field.placeholder, field.dataset.press, find('button').dataset.press], ['EXAMPLE', 'Your pilot name', 'set.name', 'set.name']);
  // Seen as "Save", heard with the name of its field.
  const seen = [...find('button').children].map((c) => [c.textContent, c.getAttribute('aria-hidden') ?? c.className]);
  assert.deepEqual(seen, [['Save', 'true'], ['Save: Pilot name', 'wl-said']]);
  type(field, 'EXAMPLE2');
  enter(field);
  click(find('button'));
  assert.deepEqual(told, ['EXAMPLE2', 'EXAMPLE2']);
});

test('a code is in capitals as it is typed, and the mark stays where it is', () => {
  const told: string[] = [], { find } = draw(h(TextField, { label: 'Alternate', kind: 'code', most: 4, press: 'a', onType: (v: string) => told.push(v) }));
  const field = find<HTMLInputElement>('input');
  act(() => { set.call(field, 'xEXC'); field.setSelectionRange(1, 1); field.dispatchEvent(new window.Event('input', { bubbles: true })); });
  assert.deepEqual([field.value, field.selectionStart, field.maxLength, told], ['XEXC', 1, 4, ['XEXC']]);
});

test('what is typed stays while it is saved and when it is refused, with the reason; after it is saved the value stands there', () => {
  let sent = 0;
  const at = (props: object) => h(TextField, { label: 'Alternate', value: 'XEXC', press: 'a', save, onSave: () => { sent++; }, ...props });
  const { find, place, again } = draw(at({}));
  const field = find<HTMLInputElement>('input');
  type(field, 'XEX');
  again(at({ busy: true, note: 'Saving' }));
  enter(field);
  click(find('button'));
  assert.equal(sent, 0);
  assert.deepEqual([field.readOnly, !!place.querySelector('.wl-working-ring'), find('.wl-text-field__note').textContent], [true, true, 'Saving']);
  again(at({ error: 'Four letters, like XEXC.' }));
  assert.deepEqual([field.value, field.getAttribute('aria-invalid'), find('.wl-text-field').dataset.state], ['XEX', 'true', 'refused']);
  assert.equal(find(`[id="${field.getAttribute('aria-describedby')}"]`).textContent, 'Four letters, like XEXC.');
  type(field, 'XEXD');
  // Another value from the core takes nothing from the pilot's hands.
  again(at({ value: 'XEXE' }));
  assert.equal(field.value, 'XEXD');
  again(at({ busy: true }));
  again(at({ value: 'XEXD', note: 'Saved' }));
  assert.equal(field.value, 'XEXD');
  again(at({ value: 'XEXF' }));
  assert.equal(field.value, 'XEXF');
});

test('risk 1: a secret shows as dots, stands nowhere in the page, never comes back and is gone when it is saved', () => {
  const told: string[] = [], at = (props: object) => h(TextField, { label: 'Key', kind: 'secret', value: 'stored-example', hint: 'Saved', press: 'set.key', save, onSave: (v: string) => told.push(v), ...props });
  const { find, place, again } = draw(at({}));
  const field = find<HTMLInputElement>('input'), button = find<HTMLButtonElement>('button');
  assert.deepEqual([field.type, field.autocomplete, field.value, button.disabled], ['password', 'off', '', true]);
  assert.ok(!page(place).includes('stored-example'));
  enter(field);
  assert.deepEqual(told, [], 'an empty one is not sent');
  type(field, 'typed-example');
  click(button);
  assert.deepEqual(told, ['typed-example']);
  for (const props of [{}, { busy: true }, { error: 'Refused.' }]) {
    again(at(props));
    assert.ok(!page(place).includes('typed-example'), JSON.stringify(props));
  }
  assert.equal(field.value, 'typed-example', 'refused, it can be corrected');
  again(at({ busy: true }));
  again(at({}));
  assert.deepEqual([field.value, button.disabled], ['', true]);
});

test('markup in a value and in a reason is only text', () => {
  const text = '<img src=x onerror=alert(1)>', { find, place } = draw(h(TextField, { label: text, value: text, error: text, press: 'a' }));
  assert.equal(place.querySelector('img'), null);
  assert.deepEqual([find<HTMLInputElement>('input').value, find('label').textContent, find('.wl-text-field__error').textContent], [text, text, text]);
});
