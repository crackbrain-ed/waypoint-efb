import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const ScoreBar = await part('data/ScoreBar');
const parts = [{ id: 'a', name: 'Touchdown', got: 38, max: 40, points: '38', of: 'of 40' }, { id: 'b', name: 'Bank', got: 0, max: 15, points: '0', of: 'of 15' }, { id: 'c', name: 'Centreline', got: null, max: 10, points: null, of: 'of 10', why: 'no runway data' }];
const frame = { none: 'No score yet', label: 'The parts of your score', head: ['Part', 'Points', 'Why'], parts };

test('one straight bar: each part as wide as its weight and filled to its points', () => {
  const { place, find } = draw(h(ScoreBar, { ...frame, number: { figure: '92', of: 'landing score' } })), pieces = [...place.querySelectorAll<HTMLElement>('.wl-score-bar__part')];
  assert.deepEqual(pieces.map((p) => [p.style.flexGrow, p.dataset.none, (p.firstElementChild as HTMLElement | null)?.style.width]), [['40', 'false', '95%'], ['15', 'false', '0%'], ['10', 'true', undefined]]);
  assert.equal(find('.wl-score-bar__bar').getAttribute('aria-hidden'), 'true');
  assert.equal(place.querySelector('svg'), null);
});

test('risks 1 and 3: the list has every part with its points, and one that was not measured says why, not 0', () => {
  const { place, find } = draw(h(ScoreBar, { ...frame, number: { figure: '92', of: 'landing score' } }));
  assert.equal(find('[role="table"]').getAttribute('aria-label'), frame.label);
  assert.deepEqual([...place.querySelectorAll('.wl-score-parts__part')].map((r) => r.textContent), ['Touchdown38 of 40', 'Bank0 of 15', 'Centrelineno runway data']);
});

test('a long reason stands under its part, a short one where the points would be', () => {
  const long = [{ ...parts[2], id: 'd', why: 'The wind of the airport was not known at the landing.' }], { place } = draw(h(ScoreBar, { ...frame, parts: [parts[2], ...long] }));
  assert.deepEqual([...place.querySelectorAll('.wl-score-parts__why')].map((w) => w.hasAttribute('data-alone')), [true, false]);
});

test('no score: its words, no bar, and the parts stay', () => {
  const { place, find } = draw(h(ScoreBar, frame));
  assert.deepEqual([find('.wl-score-bar__none').textContent, place.querySelector('.wl-score-bar__bar'), place.querySelectorAll('.wl-score-parts__part').length], ['No score yet', null, 3]);
});
