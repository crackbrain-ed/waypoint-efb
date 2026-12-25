import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { type } from '../../testing/over.ts';

const ResetAsk = await part('overlay/ResetAsk');
const told: unknown[] = [], tell = (what: string) => (more?: unknown) => { told.push(more === undefined ? what : [what, more]); };
const props = {
  title: 'Erase everything?', says: 'All goes.', lists: [{ title: 'Goes', lines: ['Your settings'] }, { title: 'Stays', lines: [] }], copy: { on: false, label: 'Save a copy first', note: 'A zip.', press: 'copy', onPress: tell('copy') },
  word: { label: 'Type erase to confirm', press: 'go', onType: tell('word') }, keep: { text: 'Keep everything', press: 'keep', onPress: tell('keep') }, go: { text: 'Erase everything', press: 'go', disabled: true, onPress: tell('go') },
};
const box = () => window.document.querySelector('.wl-dialog')!, button = (text: string) => [...box().querySelectorAll('button')].find((b) => b.textContent === text)!;

test('risk 5: the answer that takes away is never filled and is closed until the page lets it go', () => {
  const { again } = draw(h(ResetAsk, props));
  assert.deepEqual([...box().querySelectorAll('h3')].map((e) => e.textContent), ['Goes'], 'an empty list is not drawn');
  assert.ok(button('Erase everything').disabled && button('Erase everything').className.includes('--quiet'));
  box().querySelector('input')!.focus();
  type('erase');
  click(box().querySelector('[role="switch"]')!);
  assert.deepEqual(told.splice(0), [['word', 'erase'], ['copy', true]]);
  again(h(ResetAsk, { ...props, go: { ...props.go, disabled: false }, fault: 'Not now.' }));
  assert.match(box().textContent!, /Not now\./);
  click(button('Erase everything'));
  click(button('Keep everything'));
  assert.deepEqual(told.splice(0), ['go', 'keep']);
  again(h(ResetAsk, { ...props, over: true, go: { ...props.go, disabled: false }, note: 'It starts again.' }));
  assert.ok([...box().querySelectorAll('button')].every((b) => b.disabled));
});
