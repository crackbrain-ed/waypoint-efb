import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Scrim = await part('overlay/Scrim');

test('it takes the press, tells where it was, and can\'t be reached by a key or read out', () => {
  const told: number[][] = [], { find, again } = draw(h(Scrim, { onPress: (x: number, y: number) => { told.push([x, y]); } })), scrim = find('.wl-scrim');
  click(scrim);
  assert.deepEqual(told, [[0, 0]]);
  assert.deepEqual([scrim.tabIndex, scrim.getAttribute('aria-hidden'), scrim.dataset.dim], [-1, 'true', undefined]);
  again(h(Scrim, { dim: true }));
  assert.equal(find('.wl-scrim').dataset.dim, 'true');
  click(find('.wl-scrim'));
});
