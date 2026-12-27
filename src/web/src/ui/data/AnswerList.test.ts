import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const AnswerList = await part('data/AnswerList');

test('a question with an answer is one press with its name, its answer and its tag; one without is no press and has no sign', () => {
  const told: string[] = [], rows = [{ id: 'a', question: 'How?', answer: 'So.', tag: 'changed', opens: true }, { id: 'b', question: 'Why?', answer: 'After 8 landings. 2 so far.', opens: false }];
  const { place } = draw(h(AnswerList, { rows, press: 'open', onOpen: (id: string) => told.push(id) })), presses = place.querySelectorAll('button');
  assert.deepEqual([...place.querySelectorAll('li')].map((e) => e.textContent), ['How? So. changed', 'Why? After 8 landings. 2 so far.']);
  assert.equal(presses.length, 1);
  assert.equal(place.querySelectorAll('svg').length, 1);
  click(presses[0]);
  assert.deepEqual(told, ['a']);
});
