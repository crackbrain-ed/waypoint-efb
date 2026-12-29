import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { EVENING, evening } from '../gallery/recorded.ts';

const EveningLine = await part('data/EveningLine');
const line = (more = {}) => draw(h(EveningLine, { ...EVENING, pieces: evening, ...more }));
const rows = (place: Element) => [...place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent));
const words = (place: Element) => [...place.querySelectorAll('.wl-evening-line__word')].map((w) => w.textContent);

test('risk 1: every piece is a row with its word and its time, and a new plan is one too', () => {
  const { place, find } = line({ marks: [{ at: 9, word: 'New plan', figure: 'after 9 min' }] });
  assert.equal(find('[role="img"]').getAttribute('aria-label'), EVENING.label);
  assert.deepEqual(rows(place), [...evening.map((p) => [p.word, p.figure]), ['New plan', 'after 9 min']]);
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-chart__mark').length, 1);
});

test('the pieces lie end to end, as long as their minutes, and the key names only what is drawn', () => {
  const { place } = line(), at = [...place.querySelectorAll('svg.wl-chart .wl-evening-line__piece')].map((p) => p.getAttribute('d')!.match(/[\d.]+/g)!.map(Number)).map(([from, , to]) => [from, to]);
  at.slice(1).forEach(([from], i) => assert.equal(from, at[i][1]));
  const minute = (at.at(-1)![1] - at[0][0]) / 24;
  at.forEach(([from, to], i) => assert.ok(Math.abs(to - from - evening[i].minutes * minute) < 0.01));
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), ["wayPoint's step", 'waiting for an app', 'your own time']);
});

test('risk 3: a piece too short for its word has it under the line and in the table, and the longest keeps its own', () => {
  const many = Array.from({ length: 40 }, (_, i) => ({ ...evening[0], word: `Part ${i}`, minutes: 1, figure: '1 min' })), { place } = line({ pieces: [...many, { ...evening[5], minutes: 30 }] });
  assert.ok(words(place).includes('Board') && words(place).length < 20);
  assert.equal(rows(place).length, 41);
  // Each piece is seen once: in the line or under it.
  const under = [...place.querySelectorAll('.wl-evening-line__rest li')].map((l) => l.textContent!);
  assert.deepEqual([...words(place).map((w) => `${w}`), ...under.map((u) => u.replace(/ \d+ min$/, ''))].sort(), rows(place).map(([w]) => `${w}`).sort());
  assert.ok(under.every((u) => u.endsWith(' 1 min')));
  assert.equal(line().place.querySelector('.wl-evening-line__rest'), null);
});

test('no evening says so, pieces of no minutes draw without a fault, and the same evening draws nothing again', () => {
  assert.equal(line({ pieces: [] }).place.textContent, EVENING.empty);
  assert.doesNotMatch(line({ pieces: evening.map((p) => ({ ...p, minutes: 0 })) }).place.innerHTML, /NaN|Infinity/);
  const { place, again } = line(), first = drawingOf(place);
  again(h(EveningLine, { ...EVENING, pieces: evening.map((p) => ({ ...p })) }));
  assert.equal(drawingOf(place), first);
});

test('a plan read after off blocks stands at its minute, and the line ends where off blocks was', () => {
  for (const at of [9, 24, 30, 48]) {
    const { place } = line({ marks: [{ at, word: 'New plan', figure: `after ${at} min` }] }), [mark] = /M(-?[\d.]+)/.exec(place.querySelector('svg.wl-chart .wl-chart__mark')!.getAttribute('d')!)!.slice(1).map(Number);
    const pieces = [...place.querySelectorAll('svg.wl-chart .wl-evening-line__piece')].map((p) => p.getAttribute('d')!.match(/[\d.]+/g)!.map(Number)), minute = 680 / Math.max(24, at), end = Number(place.querySelector('svg.wl-chart circle.wl-chart__dot')!.getAttribute('cx'));
    assert.ok(Math.abs(mark - (10 + at * minute)) < 0.01 && Math.abs(end - (10 + 24 * minute)) < 0.01 && Math.abs(pieces.at(-1)![2] - end) < 0.01, `${at} min: the mark at ${mark}, off blocks at ${end}`);
  }
});
