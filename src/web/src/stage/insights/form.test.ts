// The rows of the form and what comes next (H3): the words, the figures and what is missing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { few, formViews } from '../../testing/formViews.ts';
import type { Insights } from '../../state.ts';

after(close);
const { formOf, nextOf } = await source('/src/stage/insights/form.ts') as typeof import('./form.ts');
const { formLines } = await source('/src/insightsHome.ts') as typeof import('../../insightsHome.ts');
const said = (view: Insights) => formOf(view).rows.map((r) => `${r.name} | ${r.word ?? '-'}${r.quiet ? ' (quiet)' : ''} | ${[r.before, r.value].filter(Boolean).join(' ')}${r.after}${r.tag ? ` [${r.tag}]` : ''}`);

test('H3.2: six rows named as today, the landing in G with its rate, and the fuel of the plan', () => {
  assert.deepEqual(said(formViews.full()), [
    'Approach | Steadier | Stable by 1,000 ft 8 of 9, was 6', 'Touchdown | In your aim | Landing 1.27 G, was 1.36. 185 ft/min, was 240', 'Descent | Closer | Descent 2 min off plan, was 6',
    'Air time | As usual (quiet) | Air time 2 min off plan, was 3', 'Evening | Quicker | Off blocks after 24 min, was 31', 'Fuel | - | Trip fuel, last flight 3,100 kg [plan]',
  ]);
});

test("every row but the landing has today's word, figure and tape", () => {
  for (const make of Object.values(formViews)) {
    const view = make(), rows = formOf(view).rows;
    for (const line of formLines(view).filter((l) => l.id !== 'touchdown')) {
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
  assert.deepEqual(words.map((r) => [r.word, r.quiet]), [['Less steady lately', true], ['Outside your aim', true], ['Further off lately', true], ['As usual', true], ['Slower lately', true]]);
});

test('softer is not better: a softer or a harder median inside the aim has the same word, and the aim is judged as it is shown', () => {
  for (const [g, word] of [[1.05, 'In your aim'], [1.5, 'In your aim'], [1.504, 'In your aim'], [1.506, 'Outside your aim']] as const) {
    const view = formViews.full();
    view.home.form.touchdown.last10.value = g;
    assert.equal(formOf(view).rows[1].word, word, `${g}`);
  }
});

test('what was not recorded says so, has no tape and no word, and is never a zero', () => {
  const view = formViews['not recorded']();
  view.you.rate = { ...view.you.rate, last10: { value: null, counted: 0, of: 10 }, first10: null };
  const { signs, rows } = formOf(view);
  assert.deepEqual(rows.map((r) => [r.last, r.word, r.before, r.value, r.after]), Array.from({ length: 6 }, () => [null, undefined, 'Not recorded', '', '']));
  assert.equal(signs.length, 2);
});

test('the landing without a G is its rate and says so; one without a rate is its G and says so', () => {
  assert.equal(said(formViews['not recorded']())[1], 'Touchdown | In your band | Landing 185 ft/min, was 240. G not recorded');
  assert.equal(said(formViews['no goal']())[1], 'Touchdown | In your aim | Landing 1.50 G, was 1.46. Landing rate not recorded');
  assert.match(formOf(formViews['no goal']()).rows[1].said, /1\.46 over your first 10 flights, 1\.50 G over your last 7\. 3 without a value\./);
});

test("H3.5: today's two rows, and none where the core names none", () => {
  assert.deepEqual(nextOf(formViews.full()), [{ id: 'run', name: '20 soft or good in a row', left: '4 to go', share: 0.8 }, { id: 'hours', name: '100 hours', left: '8 h to go', share: 0.92 }]);
  const view = formViews.full();
  view.you.next!.streak = { landings: 10, toGo: 10 };
  assert.deepEqual(nextOf(view)[0], { id: 'run', name: 'Ten soft or good in a row', left: '10 to go', share: 0 });
  // While flights are still being worked out nobody knows the run.
  view.you.next!.streak = null;
  assert.deepEqual(nextOf(view).map((n) => n.id), ['hours']);
  view.you.next = null;
  assert.deepEqual(nextOf(view), []);
});
