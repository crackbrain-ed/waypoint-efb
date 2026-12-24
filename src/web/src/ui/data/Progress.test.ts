import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Progress = await part('data/Progress');

test('the line is filled to its share and never beyond, and the words say what is left', () => {
  for (const [share, width] of [[0, '0%'], [16 / 20, '80%'], [1.4, '100%'], [NaN, '0%']] as const) {
    const { place, find } = draw(h(Progress, { name: 'Twenty in a row', left: '4 to go', share }));
    assert.deepEqual([find('.wl-progress__share').style.width, place.textContent, find('.wl-progress__bar').getAttribute('aria-hidden')], [width, 'Twenty in a row 4 to go', 'true']);
  }
});
