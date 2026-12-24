import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { APPROACH_TABLE, APPROACH_WORDS as words, approach, noApproach, poorApproach } from '../gallery/recorded.ts';

const ApproachChart = await part('data/ApproachChart');
const drawn = (one: object) => draw(h(ApproachChart, { approach: one, words, ...APPROACH_TABLE }));

test('the four lanes, the gates, the gear and the notes are there', () => {
  const { place, find } = drawn(approach), text = find('svg').textContent!;
  for (const word of ['Path', 'Speed', 'Sink rate', 'Configuration', '1,000 ft', '500 ft', 'Gear down', 'Flaps position 3', '139 kt, still slowing', '138 kt, steady', '742', '712', '150 at touchdown']) assert.ok(text.includes(word), word);
  assert.equal(place.querySelectorAll('.wl-approach-chart__lanes .wl-approach-chart__gate').length, 2);
  assert.deepEqual([...place.querySelectorAll('.wl-approach-chart__legend li')].map((l) => l.textContent), ['Flown', 'At a gate', 'Gate']);
  assert.equal(place.querySelector('.wl-approach-chart__note[data-quiet]'), null);
  assert.equal(find('[role="img"]').getAttribute('aria-label'), words.label);
});

test('risk 2: every point is in a table, for who has no pointer and can not see the lines', () => {
  const rows = [...drawn(approach).place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent));
  assert.deepEqual([rows.length, rows[0]], [41, ['10.0 nm', '3,000 ft', '194 kt', '300 ft/min', 'Flaps position 0', 'up']]);
  assert.equal(rows[40][5], 'down');
});

test('risk 3: where nothing was recorded the line has a gap, the table says so, and the reason is told', () => {
  const { place, find } = drawn(poorApproach);
  assert.equal(find('.wl-approach-chart__height').getAttribute('d')!.match(/M/g)!.length, 2);
  assert.equal(place.querySelector('.wl-approach-chart__speed'), null);
  assert.deepEqual([...place.querySelectorAll('tbody tr')[15].children].slice(1).map((c) => c.textContent), Array(5).fill('Not recorded'));
  assert.match(place.textContent!, /Not drawn, the flaps: The value never changed/);
  const quiet = [...place.querySelectorAll('.wl-approach-chart__note[data-quiet]')].map((n) => n.textContent!);
  assert.deepEqual([quiet.length, quiet.every((t) => /Not drawn|not judged/.test(t))], [3, true]);
  assert.match(place.textContent!, /not judged\. No glide path signal/);
});

test('without an approach each lane says why, and there is no table', () => {
  const { place } = drawn(noApproach);
  assert.deepEqual([place.querySelector('table'), place.textContent!.match(/No touchdown was recorded/g)!.length], [null, 4]);
});
