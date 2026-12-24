import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const PinField = await part('form/PinField');
const words = { label: 'PIN', digits: 8, press: 'lock.unlock', onDone: () => {}, keys: { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' } };
const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
const type = (one: HTMLInputElement, pin: string) => act(() => { set.call(one, pin); one.dispatchEvent(new window.Event('input', { bubbles: true })); });
const enter = (on: Element) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); });
const page = (place: Element) => place.innerHTML + [...place.querySelectorAll('*')].flatMap((n) => [...n.attributes].map((a) => a.value)).join(' ');

test('risk 1: the PIN is dots, stands in no text and no attribute, and is given once', () => {
  const given: string[] = [], { find, place, again } = draw(h(PinField, { ...words, onDone: (pin: string) => given.push(pin) }));
  const field = find<HTMLInputElement>('input');
  assert.deepEqual([field.type, field.inputMode, field.autocomplete, field.maxLength, field.dataset.press], ['password', 'numeric', 'off', 8, 'lock.unlock']);
  assert.equal(find('label').getAttribute('for'), field.id);
  enter(field);
  type(field, '2580');
  again(h(PinField, { ...words, error: 'Wrong PIN.', onDone: (pin: string) => given.push(pin) }));
  assert.ok(!page(place).includes('2580'));
  enter(field);
  assert.ok(!page(place).includes('2580'), 'after Enter');
  enter(field);
  assert.deepEqual([given, field.value], [['2580'], '']);
});

test('a page with a button of its own presses done(); one that compares two reads and clears them', () => {
  const given: string[] = [], ref: { current: any } = { current: null };
  const { find, place, again } = draw(h(PinField, { ...words, ref, onDone: (pin: string) => given.push(pin) }));
  const field = find<HTMLInputElement>('input');
  type(field, '1470');
  act(() => ref.current.done());
  assert.deepEqual([given, field.value], [['1470'], '']);
  assert.ok(!page(place).includes('1470'), 'after done()');
  again(h(PinField, { ...words, ref, keep: true, onDone: (pin: string) => given.push(pin) }));
  type(field, '3690');
  enter(field);
  assert.deepEqual([given[1], ref.current.read()], ['3690', '3690']);
  assert.ok(!page(place).includes('3690'), 'kept, it is in the field only');
  act(() => ref.current.clear());
  assert.equal(field.value, '');
});

test('waiting and busy it is closed, with the reason; when it opens it has the focus again', () => {
  let given = 0;
  const at = (props: object) => h(PinField, { ...words, focus: true, onDone: () => { given++; }, ...props });
  const { find, again } = draw(at({}));
  const field = find<HTMLInputElement>('input'), { ownerDocument: page } = field;
  assert.equal(page.activeElement, field);
  for (const props of [{ waiting: true, error: 'Wait 30 s, then try again.' }, { busy: true }]) {
    again(at(props));
    field.value = '2580';
    enter(field);
    assert.equal(field.disabled, true);
    act(() => field.blur());
    again(at({ error: 'Wrong PIN.' }));
    assert.equal(page.activeElement, field);
  }
  assert.equal(given, 0);
  assert.equal(find(`[id="${field.getAttribute('aria-describedby')}"]`).textContent, 'Wrong PIN.');
});

test('the tablet has keys of its own, never the focus, and shows no digit of the PIN either', () => {
  const given: string[] = [], at = (props: object) => h(PinField, { ...words, focus: true, tablet: true, digits: 4, onDone: (pin: string) => given.push(pin), ...props });
  const { find, place, again } = draw(at({}));
  const field = find<HTMLInputElement>('input'), keys = [...place.querySelectorAll<HTMLButtonElement>('button')], press = (...names: string[]) => names.forEach((name) => click(keys.find((k) => k.textContent === name)!));
  assert.notEqual(field.ownerDocument.activeElement, field);
  assert.equal(find('[role="group"]').getAttribute('aria-label'), 'Keys for the PIN');
  assert.deepEqual(keys.map((k) => k.textContent), ['1', '2', '3', '4', '5', '6', '7', '8', '9', 'Clear', '0', 'Delete']);
  assert.ok(keys.every((k) => k.dataset.press === 'lock.unlock'));
  const before = page(place);
  press('2', '5', '8', '0', '1');
  assert.equal(field.value, '2580', 'no more than there are digits');
  assert.equal(page(place), before);
  press('Delete');
  assert.equal(field.value, '258');
  press('Clear');
  assert.equal(field.value, '');
  press('1');
  enter(field);
  assert.deepEqual(given, ['1']);
  again(at({ waiting: true }));
  press('7');
  assert.deepEqual([field.value, keys.every((k) => k.disabled)], ['', true]);
  assert.equal(draw(h(PinField, words)).place.querySelector('button'), null, 'elsewhere there are none');
});

test('the help stands under it and is said with the reason; typing and the tablet\'s keys tell the page, but not what', () => {
  const told: unknown[][] = [], { find, place } = draw(h(PinField, { ...words, tablet: true, help: '4 to 8 digits.', error: 'Wrong PIN.', onType: (...what: unknown[]) => told.push(what) }));
  const field = find<HTMLInputElement>('input');
  assert.deepEqual(field.getAttribute('aria-describedby')!.split(' ').map((id) => find(`[id="${id}"]`).textContent), ['4 to 8 digits.', 'Wrong PIN.']);
  type(field, '2580');
  for (const name of ['7', 'Delete', 'Clear']) click([...place.querySelectorAll('button')].find((k) => k.textContent === name)!);
  assert.deepEqual(told, [[], [], [], []]);
  enter(field);
  assert.equal(told.length, 4);
});
