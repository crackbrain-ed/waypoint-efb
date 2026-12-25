import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const WindowsNote = await part('data/WindowsNote');

test('it is one picture with one sentence, and its buttons are no buttons', () => {
  const { place, find } = draw(h(WindowsNote, { app: 'wayPoint', title: 'Flight done', body: 'Landing 182 ft/min.', when: '22:19', buttons: ['Stop', 'Open'], label: 'Windows notification: Flight done.' }));
  assert.deepEqual([find('[role="img"]').getAttribute('aria-label'), place.querySelectorAll('button, a, [data-press]').length], ['Windows notification: Flight done.', 0]);
  assert.equal(place.textContent, 'wayPoint22:19Flight doneLanding 182 ft/min.StopOpen');
});
