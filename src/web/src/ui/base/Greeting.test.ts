import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Greeting = await part('base/Greeting');

test('it says what it is given, and markup in a name is only text', () => {
  const text = 'Hi <b>x</b>, where do you want to go today?', { find, place, again } = draw(h(Greeting, { children: text, wire: 'hello' }));
  assert.deepEqual([find('[data-v="hello"]').textContent, place.querySelectorAll('b').length], [text, 0]);
  again(h(Greeting, { children: 'Hi.', second: 'More.' }));
  assert.equal(find('p').textContent, 'Hi. More.');
});
