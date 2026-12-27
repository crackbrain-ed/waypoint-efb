import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Doors = await part('base/Door', 'Doors');
const way = (before: string, text: string) => ({ before, text, name: `${text}, open` });

test('the numbers in a sentence open what is behind them, and its words stay as they are', () => {
  const opened: string[] = [], sentence = (text: string, ...ways: ReturnType<typeof way>[]) => h(Doors, { text, ways, press: 'example.open', onOpen: ({ before, text: n }: { before: string; text: string }) => opened.push(`${before}${n}`) });
  const { place: host, again } = draw(sentence('Late on 5 of 12 flights. Before: on 5 of 9.', way('Late on ', '5'), way('Late on 5 of ', '12'), way('Before: on ', '5')));
  const all = (selector: string) => [...host.querySelectorAll(selector)];
  assert.equal(host.textContent, 'Late on 5 of 12 flights. Before: on 5 of 9.');
  all('.wl-door').forEach(click);
  assert.deepEqual(opened, ['Late on 5', 'Late on 5 of 12', 'Before: on 5']);
  assert.deepEqual(all('.wl-door').map((b) => [b.tagName, b.getAttribute('aria-label')]), [['BUTTON', '5, open'], ['BUTTON', '12, open'], ['BUTTON', '5, open']]);
  // A number that is not there, or is a part of another one, opens nothing. A space that does not break is a space.
  for (const [text, number] of [['12 flights', '1'], ['1,204 flights', '1'], ['2.5 flights', '2'], ['No flights', '3']]) { again(sentence(text, way('', number))); assert.deepEqual([host.textContent, all('.wl-door').length], [text, 0], text); }
  // The same number with its commas and without.
  again(sentence('Missed on 576 of 1067 flights, 1,204 before.', way('Missed on 576 of ', '1,067'), way('of 1,067 flights, ', '1,204')));
  assert.deepEqual([host.textContent, all('.wl-door').map((b) => b.textContent)], ['Missed on 576 of 1067 flights, 1,204 before.', ['1067', '1,204']]);
  again(sentence('On 12\u00a0flights, late on\u00a03.', way('late on ', '3')));
  assert.deepEqual([host.textContent, all('.wl-door').map((b) => b.textContent)], ['On 12\u00a0flights, late on\u00a03.', ['3']]);
});
