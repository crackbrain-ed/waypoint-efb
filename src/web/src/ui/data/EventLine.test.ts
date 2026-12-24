import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const EventLine = await part('data/EventLine');

test('risk 4: a name with markup is shown as it was typed, and the whole line is one press', () => {
  const name = '<img src=x onerror=alert(1)>', told: unknown[][] = [];
  const { place, find } = draw(h(EventLine, { event: { name, when: '10 to 13Z' }, opens: 'opens Events', wire: 'event', press: 'events.open', onOpen: (...a: unknown[]) => told.push(a) }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(find('.wl-event-line__name').textContent, name);
  const line = find('button');
  assert.deepEqual([line.dataset.v, line.dataset.press, line.textContent], ['event', 'events.open', `${name}10 to 13Z, opens Events`]);
  click(line);
  assert.deepEqual(told, [[]]);
});
