import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const EveningSteps = await part('data/EveningSteps');

test('a step of 0 min has no bar, and the middle beside it still stands at its value', () => {
  const rows = [{ id: 'a', name: 'A', figure: '0 min', bar: 0, mark: 0.4 }, { id: 'b', name: 'B', figure: '10 min', bar: 1, mark: 0 }], { place } = draw(h(EveningSteps, { label: 'Steps', sign: 'the middle', rows }));
  const found = [...place.querySelectorAll('li.wl-evening-steps__row')].map((r) => [r.querySelectorAll('.wl-evening-steps__bar').length, (r.querySelector('.wl-evening-steps__mark') as HTMLElement).style.left]);
  assert.deepEqual(found, [[0, '40%'], [1, '0%']]);
});
