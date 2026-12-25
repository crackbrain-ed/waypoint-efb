import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { type as typeInto } from '../../testing/over.ts';
import type { Setting, SettingRowsProps } from './SettingRows.tsx';

const SettingRows = await part('form/SettingRows');
const words = { saving: 'Saving', saved: 'Saved' }, args = { id: 1 };
const field = (more: object = {}): Setting => ({ key: 'f', label: 'Name', control: { kind: 'field', press: 'x.save', args, type: 'text', value: 'old', text: 'Save', name: 'Save: Name', check: (typed) => (typed ? { value: typed } : { says: 'Nothing.' }), ...more } } as Setting);
const press = (at: Element) => act(() => { at.dispatchEvent(new window.MouseEvent('click', { bubbles: true })); });
const type = (into: HTMLInputElement, value: string) => { into.focus(); typeInto(value); };

test('each kind of control tells its row, its press and what was asked for', () => {
  const told: unknown[] = [], onPress: SettingRowsProps['onPress'] = (...all) => { told.push(all); };
  const rows: Setting[] = [{ key: 's', label: 'One', control: { kind: 'switch', press: 'x.on', args, name: 'Use One', on: false } }, { key: 'b', label: 'Two', control: { kind: 'button', press: 'x.go', args, text: 'Go', name: 'Go: Two', opens: false } }, field()];
  const { find } = draw(h(SettingRows, { rows, words, onPress }));
  press(find('[role="switch"]'));
  press(find('[data-press="x.go"]'));
  type(find('input') as unknown as HTMLInputElement, 'new');
  press(find('button[data-press="x.save"]'));
  assert.deepEqual(told, [['s', 'x.on', args, true], ['b', 'x.go', args], ['f', 'x.save', args, 'new']]);
  assert.deepEqual([find('[role="switch"]').getAttribute('aria-label'), find('[data-press="x.go"]').getAttribute('aria-label'), find('[data-press="x.go"]').getAttribute('aria-expanded')], ['Use One', 'Go: Two', 'false']);
});

test('a field that fails its check sends nothing and keeps what was typed; a refusal stands at it, "Saved" after it', () => {
  const told: unknown[] = [], props = { rows: [field()], words, onPress: (...all: unknown[]) => { told.push(all); } }, { find, again } = draw(h(SettingRows, props));
  const input = find('input') as unknown as HTMLInputElement;
  type(input, '');
  press(find('button[data-press="x.save"]'));
  assert.deepEqual([told, find('.wl-text-field__error').textContent], [[], 'Nothing.']);
  type(input, 'new');
  assert.equal(find('.wl-text-field__error').textContent, '');
  again(h(SettingRows, { ...props, busy: new Set(['f']) }));
  assert.equal(find('.wl-text-field__note').textContent, 'Saving');
  again(h(SettingRows, { ...props, said: { key: 'f', text: 'No.' } }));
  assert.deepEqual([find('.wl-text-field__error').textContent, input.value], ['No.', 'new']);
  again(h(SettingRows, { ...props, done: 'f' }));
  assert.equal(find('.wl-text-field__note').textContent, 'Saved');
});

test('rows open under their row, the steps under their press, and a switch says why it was not changed', () => {
  const rows: Setting[] = [{ key: 'a', label: 'One', control: { kind: 'switch', press: 'x.on', args, name: 'Use One', on: true }, under: [{ key: 'b', label: 'Inner', state: 'On' },
    { key: 'c', label: '', steps: { press: { press: 'x.where', args, text: 'Where?', opens: true }, list: ['First.', 'Second.'], cant: 'Not there?', link: { url: 'https://example.test/', words: 'example.test' } } }] }];
  const { find } = draw(h(SettingRows, { rows, words, onPress: () => {}, said: { key: 'a', text: 'Not changed.' }, link: (l: { words: string }) => h('a', { href: '#' }, l.words) }));
  assert.equal(find('.wl-row__under .wl-row__name').textContent, 'Inner');
  assert.equal(find('.wl-setting-rows__steps').textContent, 'Where?First.Second.example.testNot there?');
  assert.equal(find('#a').closest('.wl-row')!.querySelector('[data-tone="caution"]')!.textContent, 'Not changed.');
  assert.equal(find('#b').getAttribute('tabindex'), '-1');
});

test('a choice, a slider and pictures tell their row, their press and the value; a slider tells each step as well', () => {
  const told: unknown[] = [], moved: unknown[] = [];
  const rows: Setting[] = [
    { key: 'c', label: 'One', wire: 'v.one', control: { kind: 'choice', press: 'x.choice', args, value: 'a', options: [{ id: 'a', text: 'A' }, { id: 'b', text: 'B' }] } },
    { key: 's', label: 'Two', control: { kind: 'slider', press: 'x.slide', args, value: 20, min: 10, max: 60, unit: '%', limit: 'v.limit' } },
    { key: 'e', label: 'Three', control: { kind: 'slider', press: 'x.end', args, value: 5, min: 0, max: 5, unit: '%', closed: true } },
    { key: 'p', label: 'Four', wire: 'v.four', pictures: { press: 'x.pick', label: 'Four', value: 'k', options: [{ id: 'k', name: 'K', icon: 'weather-sun' }, { id: 'm', name: 'M', src: '/m', removable: true }], add: { text: 'Add', press: 'x.add' }, remove: { text: 'Remove', press: 'x.remove' }, note: 'A note.' } },
  ];
  const props = { rows, words, onPress: (...all: unknown[]) => { told.push(all); }, onMove: (...all: unknown[]) => { moved.push(all); } }, { find, place, again } = draw(h(SettingRows, props));
  press(find('[value="b"]'));
  const range = find('[data-press="x.slide"]') as unknown as HTMLInputElement, put = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => { put.call(range, '30'); range.dispatchEvent(new window.Event('input', { bubbles: true })); });
  assert.deepEqual([moved, told.length], [[['s', 30]], 1]);
  act(() => { range.dispatchEvent(new window.Event('change', { bubbles: true })); });
  for (const at of ['[value="m"]', '[data-press="x.remove"]', '[data-press="x.add"]']) press(find(at));
  assert.deepEqual(told, [['c', 'x.choice', args, 'b'], ['s', 'x.slide', args, 30], ['p', 'x.pick', {}, 'm'], ['p', 'x.remove', { id: 'm' }], ['p', 'x.add', {}]]);
  assert.equal((find('[data-press="x.end"]') as unknown as HTMLInputElement).disabled, true);
  assert.deepEqual([...place.querySelectorAll('[data-v]')].map((e) => e.getAttribute('data-v')), ['v.one', 'v.limit', 'v.four']);
  again(h(SettingRows, { ...props, said: { key: 'p', text: 'No.' } }));
  assert.equal(find('.wl-setting-rows__says').textContent, 'No.');
});
