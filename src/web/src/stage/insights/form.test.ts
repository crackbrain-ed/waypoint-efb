// A habit on the page of its question (H3, E5): the words, the figures and what is missing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { few, formViews } from '../../testing/formViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { habitOf } = await source('/src/stage/insights/form.ts') as typeof import('./form.ts');
const { formLines } = await source('/src/insightsHome.ts') as typeof import('../../insightsHome.ts');
const BOTH = ['approach', 'descent'] as const;
const habits = (view: Insights) => BOTH.flatMap((id) => habitOf(view, id, view.home.form[id]) ?? []);

test('H3.2: the approach and the descent are the habits, named as today', () => {
  const view = formViews.full();
  assert.deepEqual(formLines(view).map((l) => l.id), BOTH);
  assert.deepEqual(habits(view).map(({ row: r }) => `${r.name} | ${r.before} ${r.value}${r.after}`), ['Approach | Stable by 1,000 ft 8 of 9', 'Descent | Descent 2 min off plan']);
});

test("every habit has today's figure and tape", () => {
  for (const make of Object.values(formViews)) {
    const view = make(), all = habits(view), lines = formLines(view).filter((l) => l.tape);
    assert.deepEqual(all.map(({ row: r }) => [r.id, r.last, r.value]), lines.map((l) => [l.id, l.tape!.now, l.value]));
  }
});

test('risk 3: with 19 flights, 4 or one there is no "was", no word of change, no first point and no key for it', () => {
  for (const flights of [19, 4, 1] as const) for (const { signs, row: r } of habits(few(flights))) {
    const { counted } = few(flights).home.form[r.id as (typeof BOTH)[number]].last10;
    assert.deepEqual(signs.map((s) => s.kind), ['newest', 'band'], `${flights}`);
    assert.deepEqual(signs.map((s) => s.text), [flights === 1 ? 'your flight' : `last ${counted}`, 'your aim']);
    assert.equal(r.first, undefined);
    assert.doesNotMatch(`${r.before} ${r.after} ${r.said}`, /was|first 10/);
    assert.ok([undefined, 'In your aim'].includes(r.word), r.word);
  }
  assert.equal(habits(few(19)).length, 2);
});

test('risk 4: outside the aim there is no word', () => {
  assert.deepEqual(habits(formViews['less good']()).map(({ row: r }) => [r.word, r.quiet]), [[undefined, undefined], [undefined, undefined]]);
});

test('E5: on their pages the approach and the descent are of the type, without a word of change; the first ten stand from 60 flights with it', () => {
  // What the core counts on the type, and not what Insights has of all types.
  const view = formViews.full(), form = (value: number | null, counted: number, told: number, first10: number | null = 6) => ({ last10: { value, counted, of: 10 }, first10, told });
  const said = (id: 'approach' | 'descent', of: ReturnType<typeof form>) => { const habit = habitOf(view, id, of); return habit && [habit.title, habit.signs.length, habit.row.first ?? null, habit.row.word, [habit.row.before, habit.row.value].filter(Boolean).join(' ') + habit.row.after]; };
  assert.deepEqual(said('approach', form(9, 9, 60)), ['First 10 and last 10 flights', 3, 60, 'In your aim', 'Stable by 1,000 ft 9 of 9, was 6']);
  assert.match(habitOf(view, 'approach', form(9, 9, 60))!.row.said, /first 10/);
  assert.deepEqual(habitOf(view, 'approach', form(9, 9, 60))!.signs.map((s) => s.text), ['first 10 flights', 'last 9', 'your aim']);
  assert.deepEqual(said('approach', form(9, 9, 59)), ['Last 9 flights', 2, null, 'In your aim', 'Stable by 1,000 ft 9 of 9']);
  assert.doesNotMatch(habitOf(view, 'approach', form(9, 9, 59))!.row.said, /first 10|was/);
  assert.deepEqual(said('descent', form(7, 10, 60, 2)), ['First 10 and last 10 flights', 3, 75, undefined, 'Descent 7 min off plan, was 2']);
  assert.equal(said('descent', form(null, 4, 4, null)), null);
});

test('what was not recorded has no habit, and is never a zero', () => {
  assert.deepEqual(habits(formViews['not recorded']()), []);
});
