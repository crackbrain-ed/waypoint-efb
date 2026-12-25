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
