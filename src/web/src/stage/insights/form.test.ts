// The rows of the form and what comes next (H3): the words, the figures and what is missing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { few, formViews } from '../../testing/formViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { formOf } = await source('/src/stage/insights/form.ts') as typeof import('./form.ts');
const { formLines } = await source('/src/insightsHome.ts') as typeof import('../../insightsHome.ts');
const said = (view: Insights) => formOf(view).rows.map((r) => `${r.name} | ${r.word ?? '-'}${r.quiet ? ' (quiet)' : ''} | ${[r.before, r.value].filter(Boolean).join(' ')}${r.after}${r.tag ? ` [${r.tag}]` : ''}`);

test('H3.2: five rows named as today, none of them the touchdown, and the fuel of the plan', () => {
  assert.deepEqual(said(formViews.full()), [
    'Approach | Steadier | Stable by 1,000 ft 8 of 9, was 6', 'Descent | Closer | Descent 2 min off plan, was 6',
    'Air time | As usual (quiet) | Air time 2 min off plan, was 3', 'Evening | Quicker | Off blocks after 24 min, was 31', 'Fuel | - | Trip fuel, last flight 3,100 kg [plan]',
  ]);
});

test("every row has today's word, figure and tape", () => {
  for (const make of Object.values(formViews)) {
    const view = make(), rows = formOf(view).rows;
    for (const line of formLines(view)) {
      const now = rows.find((r) => r.id === line.id)!;
      assert.deepEqual([now.name, now.word, now.last, now.first ?? null, now.value], [line.name, line.word?.text, line.tape?.now ?? null, line.tape?.then ?? null, line.value]);
    }
  }
});

test('risk 3: with 19 flights, 4 or one there is no "was", no word of change, no first point and no key for it', () => {
  for (const flights of [19, 4, 1] as const) {
    const { signs, rows } = formOf(few(flights));
    assert.deepEqual(signs.map((s) => s.kind), ['newest', 'band'], `${flights}`);
    assert.equal(signs[0].text, flights === 1 ? 'your flight' : `last ${Math.min(flights, 10)}`);
    for (const r of rows) {
      assert.equal(r.first, undefined);
      assert.doesNotMatch(`${r.before} ${r.after} ${r.said}`, /was|first 10/);
      assert.ok([undefined, 'In your aim', 'Outside your aim'].includes(r.word), r.word);
    }
  }
});

test('risk 4: a word that is no praise is quiet', () => {
  const words = formOf(formViews['less good']()).rows.filter((r) => r.word);
  assert.deepEqual(words.map((r) => [r.word, r.quiet]), [['Less steady lately', true], ['Further off lately', true], ['As usual', true], ['Slower lately', true]]);
});

test('what was not recorded says so, has no tape and no word, and is never a zero', () => {
  const view = formViews['not recorded']();
  const { signs, rows } = formOf(view);
  assert.deepEqual(rows.map((r) => [r.last, r.word, r.before, r.value, r.after]), Array.from({ length: 5 }, () => [null, undefined, 'Not recorded', '', '']));
  assert.equal(signs.length, 2);
});
