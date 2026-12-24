// What it shares with Value is in Value.test.ts, which draws both.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const LeadValue = await part('base/LeadValue');

test('a figure is the largest thing of the page, a word a size smaller and without a label', () => {
  assert.equal(draw(h(LeadValue, { wire: 'air.togo', label: 'To go', figure: '104', unit: 'nm' })).find('[data-v]').className, 'wl-lead-value');
  const { place, find } = draw(h(LeadValue, { wire: 'dis.step', word: true, figure: 'Planning' }));
  assert.equal(find('[data-v]').className, 'wl-lead-value wl-lead-value--word');
  assert.equal(place.querySelector('.wl-lead-value__label'), null);
  assert.equal(place.textContent, 'Planning');
});
