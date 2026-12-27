import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const AnswerList = await part('data/AnswerList');

test('a question with an answer is one press with its name, its answer and its tag', () => {
  const told: string[] = [], rows = [{ id: 'a', question: 'How?', answer: 'So.', tag: 'changed', opens: true }];
  const { place } = draw(h(AnswerList, { rows, press: 'open', onOpen: (id: string) => told.push(id) }));
  assert.deepEqual([...place.querySelectorAll('li')].map((e) => e.textContent), ['How? So. changed']);
  click(place.querySelector('button')!);
  assert.deepEqual(told, ['a']);
});
