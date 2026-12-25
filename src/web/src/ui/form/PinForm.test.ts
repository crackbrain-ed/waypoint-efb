import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { type } from '../../testing/over.ts';

const PinForm = await part('form/PinForm');
const props = {
  press: 'set.pin.set', text: 'Save', keys: { label: 'Keys', clear: 'Clear', back: 'Delete' }, fields: [{ id: 'new', label: 'New PIN', help: '4 to 8 digits.' }, { id: 'repeat', label: 'Repeat the PIN' }],
  check: ([pin, repeat]: string[]) => (pin === repeat ? null : { field: 1, text: 'Different.' }),
};
const enter = (on: Element) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); });
const fill = (one: HTMLInputElement, pin: string) => { one.focus(); type(pin); };

test('two that differ send nothing; the same two go out once, and stand in no text and no attribute', () => {
  const given: string[][] = [], { place, find } = draw(h(PinForm, { ...props, onDone: (typed: string[]) => given.push(typed) }));
  const [first, second] = [...place.querySelectorAll('input')], errors = () => [...place.querySelectorAll('.wl-pin-field__error')].map((e) => e.textContent);
  fill(first, '2580');
  enter(first);
  assert.equal(window.document.activeElement, second, 'Enter leads to the next field');
  fill(second, '2581');
  enter(second);
  assert.deepEqual([given, errors()], [[], ['', 'Different.']]);
  fill(second, '2580');
  assert.deepEqual(errors(), ['', ''], 'the fault goes with the next digit');
  click(find('.wl-button'));
  assert.deepEqual(given, [['2580', '2580']]);
  assert.ok(!(place.innerHTML + [...place.querySelectorAll('*')].flatMap((n) => [...n.attributes].map((a) => a.value)).join()).includes('258'));
});

test('a refusal stands at its field until something is typed; while it waits nothing goes out', () => {
  const given: unknown[] = [], onDone = (typed: unknown) => { given.push(typed); }, wrong = { field: 0, text: 'Wrong PIN.' };
  const { place, find, again } = draw(h(PinForm, { ...props, onDone, wrong })), first = find<HTMLInputElement>('input'), error = () => find('.wl-pin-field__error').textContent;
  assert.equal(error(), 'Wrong PIN.');
  fill(first, '1');
  assert.equal(error(), '');
  again(h(PinForm, { ...props, onDone, wrong: { ...wrong } }));
  assert.equal(error(), 'Wrong PIN.', 'the same refusal comes a second time');
  again(h(PinForm, { ...props, onDone, waits: 'Wait 30 s.' }));
  click(find('.wl-button'));
  assert.deepEqual([given, first.disabled, find<HTMLButtonElement>('.wl-button').disabled], [[], true, true]);
  assert.match(place.textContent!, /Wait 30 s\./);
});
