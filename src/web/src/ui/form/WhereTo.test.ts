import assert from 'node:assert/strict';
import { test } from 'node:test';
import { useState } from 'react';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const WhereTo = await part('form/WhereTo');
/** The page that holds the text. */
const Held = ({ onCode, onChange, ...more }: { onCode: (code: string, offered: boolean) => void; onChange: () => void }) => {
  const [value, setValue] = useState('');
  return h(WhereTo, { ...more, value, onCode: (code: string, offered: boolean) => { setValue(code); onCode(code, offered); }, onChange: (typed: string) => { setValue(typed); onChange(); } });
};
const type = (field: HTMLInputElement, text: string) => act(() => {
  Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text);
  field.dispatchEvent(new window.Event('input', { bubbles: true }));
});

function open(more = {}) {
  const codes: string[] = [];
  let changed = 0;
  const drawn = draw(h(Held, { before: 'XEXA to', hint: 'where?', label: 'Where to', press: 'go', onCode: (code: string) => codes.push(code), onChange: () => { changed++; }, ...more }));
  return { ...drawn, codes, changed: () => changed, field: () => drawn.find<HTMLInputElement>('input') };
}

test('risk 3: only four letters are ever given, whatever is typed', () => {
  const { field, codes, changed } = open();
  for (const text of ['x', 'xe', 'x1', '<b>', 'xéx', '../', 'xex']) type(field(), text);
  assert.deepEqual(codes, []);
  type(field(), 'xexb');
  assert.deepEqual([codes, field().value], [['XEXB'], 'XEXB']);
  // What is the same after it is cleaned is not given twice.
  type(field(), 'XEXB9');
  assert.deepEqual(codes, ['XEXB']);
  const before = changed();
  type(field(), 'XEX');
  assert.equal(changed(), before + 1);
});

test('small it has no route, its airports have a press of their own, and none is pressed while an answer is on its way', () => {
  const ideas = { label: 'Around', codes: ['XEXC'], press: 'yes', name: (code: string) => `Going to ${code}` }, { place, find } = open({ before: undefined, small: true, disabled: true, ideas });
  assert.deepEqual([place.textContent, find('button').getAttribute('data-press'), find('input').getAttribute('data-press')], ['XEXC', 'yes', 'go']);
  assert.ok([...place.querySelectorAll<HTMLButtonElement>('button, input')].every((e) => e.disabled));
});

test('an airport is taken with one press, by its name for who can not see it', () => {
  const { place, codes, find } = open({ ideas: { label: 'Flown before', codes: ['XEXB', 'XEXC'], wire: 'ideas', name: (code: string) => `Fly to ${code}` } });
  assert.deepEqual([...place.querySelectorAll('button')].map((b) => [b.textContent, b.getAttribute('aria-label')]), [['XEXB', 'Fly to XEXB'], ['XEXC', 'Fly to XEXC']]);
  click([...place.querySelectorAll('button')][1]);
  assert.deepEqual([codes, find('[role="group"]').getAttribute('aria-label')], [['XEXC'], 'Flown before']);
});
