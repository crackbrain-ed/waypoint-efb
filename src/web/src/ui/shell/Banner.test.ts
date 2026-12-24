import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Banner = await part('shell/Banner');

test('a sign, the words as a status, and its presses', () => {
  const told: string[] = [], action = (press: string) => ({ press, text: press, onPress: () => told.push(press) });
  const { find, place } = draw(h(Banner, { icon: 'refresh', text: 'The new version is ready.', actions: [action('now'), action('later')] }));
  assert.equal(find('.wl-banner').dataset.tone, 'plain');
  assert.equal(find('[role="status"]').textContent, 'The new version is ready.');
  assert.ok(find('use[href="#wl-i-refresh"]'));
  for (const button of place.querySelectorAll('button')) click(button);
  assert.deepEqual(told, ['now', 'later']);
});

test('a caution has its tone and its sign; without a press there is no empty place for one', () => {
  const { find, place } = draw(h(Banner, { tone: 'caution', icon: 'needs-you', text: 'The last backup failed.' }));
  assert.equal(find('.wl-banner').dataset.tone, 'caution');
  assert.ok(find('use[href="#wl-i-needs-you"]'));
  assert.equal(place.querySelector('button, .wl-banner__actions'), null);
});
