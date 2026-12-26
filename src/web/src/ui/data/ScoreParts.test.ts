import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const ScoreParts = await part('data/ScoreParts');
const words = { title: 'Landing score', head: ['Part', 'Points', 'Why'], parts: [{ id: 'a', name: 'Touchdown', points: '38', of: 'of 40' }, { id: 'b', name: 'Centreline', points: null, of: 'of 10', why: 'Left out: no runway data.' }] };

test('a part has its points; one that was left out has the reason and no points; how it is scored is one press away', () => {
  let asked = 0;
  const { place, find, again } = draw(h(ScoreParts, { ...words, number: { figure: '92', of: 'of 100' }, method: { text: 'How scored', press: 'score.how', onPress: () => asked++ } }));
  assert.deepEqual([...place.querySelectorAll('.wl-score-parts__part')].map((p) => p.textContent), ['Touchdown38 of 40', 'CentrelineLeft out: no runway data.']);
  assert.equal(find('.wl-score-parts__number').textContent, '92');
  click(find('[data-press="score.how"]'));
  assert.equal(asked, 1);
  again(h(ScoreParts, { ...words, method: { text: 'How scored', press: 'score.how', onPress: () => {} } }));
  assert.equal(place.querySelector('.wl-score-parts__number'), null);
});
