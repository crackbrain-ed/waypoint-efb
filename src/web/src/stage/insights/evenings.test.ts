// The evenings in words (H9): no figure below its count, no score, no piece named by a guess, and today's sentences where there is nothing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { evening, eveningsOfMinutes, eveningsViews, full } from '../../testing/eveningsViews.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import type { Insights } from '../../state.ts';

after(close);
const { eveningsOf, pieceWord, ticksOf } = await source('/src/stage/insights/evenings.ts') as typeof import('./evenings.ts');
const { PIECE_WORDS } = await source('/src/insights.ts') as typeof import('../../insights.ts');
const of = (view: Insights) => eveningsOf(view)!;

test('H9.2: the median leads, and the first ten stand beside it only from twenty flights on', () => {
  assert.deepEqual(of(full()).top, { title: '30 min from Dispatch to off blocks', say: 'Your first ten evenings took about 34.', note: 'Your median over your last 20 evenings. 1 flight without a value.' });
  const view = full();
  view.flights = 19;
  assert.equal(of(view).top.say, null);
  view.flights = 20;
  view.home.form.pushback.first10 = null;
  assert.equal(of(view).top.say, null);
  // The unit is said where the two do not share it.
  view.home.form.pushback.first10 = 72;
  assert.equal(of(view).top.say, 'Your first ten evenings took about 1 h 12 min.');
  Object.assign(view.evenings.median, { value: 59.7 });
  view.home.form.pushback.first10 = 41;
  assert.deepEqual([of(view).top.title, of(view).top.say], ['1 h 00 min from Dispatch to off blocks', 'Your first ten evenings took about 41 min.']);
  view.evenings.median = { value: 30, counted: 20, of: 20 };
  assert.equal(of(view).top.note, 'Your median over your last 20 evenings.');
});

test('no median and no chart before the fifth flight and two evenings', () => {
  for (const [name, left] of [['four', ''], ['one', ''], ['no evening', ' 7 without a value.']] as const) {
    const { top, bars } = of(eveningsViews[name]());
    assert.deepEqual(top, { title: 'From Dispatch to off blocks', say: null, note: null }, name);
    assert.deepEqual([bars.chart, bars.sub], [null, `A trend starts with your fifth flight and two evenings that can be told.${left}`], name);
  }
  // One evening of forty flights is no median.
  const view = full();
  view.evenings.bars = view.evenings.bars.slice(-1);
  view.evenings.median = { value: 52, counted: 1, of: 40 };
  assert.equal(of(view).bars.sub, 'A trend starts with your fifth flight and two evenings that can be told. 39 without a value.');
  assert.doesNotMatch(JSON.stringify(of(view).top), /\d/);
});

test('risk 2: a piece has the name of its step only where the recording holds it', () => {
  assert.deepEqual((['book', 'plan', 'file', null] as const).map((step) => pieceWord({ kind: 'waypoint', step })), ['Book', 'Plan', 'File', 'A wayPoint step']);
  // A step on another kind, or one that is not known, names nothing.
  for (const kind of ['tool', 'pilot', 'unknown'] as const) assert.equal(pieceWord({ kind, step: 'plan' }), PIECE_WORDS[kind]);
  assert.equal(pieceWord({ kind: 'waypoint', step: 'board' as 'plan' }), 'A wayPoint step');
  const unnamed = of(eveningsViews['without names']()).last.line!.pieces;
  assert.deepEqual([...new Set(unnamed.map((p) => p.word))].sort(), Object.values(PIECE_WORDS).sort());
});

test('H9.3: the last evening with its day, its times, its shares and every new plan', () => {
  const { last } = of(eveningsViews['new plans']());
  assert.deepEqual(last.says, ['Last night, from Dispatch at 18:08Z to off blocks at 19:33Z.', "1 h 25 min: 40 min waiting for a tool, 32 min of your own time, 9 min of wayPoint's own steps, 4 min not told apart."]);
  assert.deepEqual(last.line!.pieces.map((p) => p.figure), ['under 1 min', '6 min', '21 min', '3 min', '32 min', '19 min', '4 min']);
  assert.deepEqual(last.line!.marks, [{ at: 27, word: 'A newer plan read', figure: 'after 27 min' }, { at: 58, word: 'A newer plan read', figure: 'after 58 min' }]);
  const older = full();
  older.today = '2026-03-01';
  assert.match(of(older).last.says[0], /^9 Jan, from Dispatch/);
  assert.equal(of(older).bars.chart!.marked!.text, '9 Jan');
  const short = eveningsOfMinutes([1, 2, 1, 2, 1], evening([['unknown', 0.3]]));
  assert.equal(of(short).last.says[1], 'under 1 min.');
});

test('H9.4: twenty evenings with the rolling median, and only the latest one is marked', () => {
  const { bars } = of(full()), { columns, marked, ticks, label } = bars.chart!;
  assert.equal(bars.title, 'Your last 20 evenings');
  assert.deepEqual(columns.slice(3, 5).map((c) => c.line), [null, { value: 36, figure: '36 min' }]);
  assert.deepEqual([columns.length, columns.at(-1)!.figure, marked], [20, '24 min', { id: 'e19', text: 'Last night' }]);
  assert.deepEqual(columns.map((c) => c.foot).filter(Boolean), ['6 Oct 2025', '9 Jan']);
  assert.deepEqual(ticks.map((t) => t.text), ['0', '15 min', '30 min', '45 min']);
  assert.equal(label, 'Minutes from Dispatch to off blocks for 20 evenings, as bars, with the rolling median. The rolling median is now 24 min.');
  // The newest flight has no evening: none of the bars is it.
  const view = full();
  view.evenings.bars.forEach((b) => { b.latest = false; });
  assert.equal('marked' in of(view).bars.chart!, false);
});

test('the numbers at the side stay few, whatever an evening took', () => {
  for (const most of [0.5, 5, 24, 60, 61, 130, 700, 5000]) {
    const ticks = ticksOf(most);
    assert.ok(ticks.length >= 2 && ticks.length <= 5, `${most}: ${ticks.length}`);
    assert.ok(ticks.at(-1)!.at >= most, `${most}`);
    assert.ok(ticks.every((t) => /^(0|\d+ (min|h))$/.test(t.text)), `${most}`);
  }
});

test('H9.5: each catch with its day, its words and its badge, and the days counted', () => {
  const { caught } = of(eveningsViews.full());
  assert.equal(caught.sub, 'Last 30 days: 4 catches on 3 evenings.');
  assert.deepEqual(caught.items.map((i) => [i.when, i.title, i.detail, i.badge].join(' | ')), [
    '7 Jan | The callsign differed | Filed as XAMPLE1, connected as XAMPLE2 | Fixed', '2 Jan | A newer plan was read |  | Read again',
    '2 Jan | The aircraft was not at the departure airport |  | Still so at off blocks', '20 Dec 2025 | The aircraft differed from the plan | XTWN in the plan, XPRP in the sim | Still so at off blocks',
  ]);
  const view = full();
  view.evenings.caught = { catches: 1, days: 1, items: [{ date: '2026-01-09', what: 'somethingNew', note: null, stillSo: true }] };
  assert.deepEqual([of(view).caught.sub, of(view).caught.items[0].title], ['Last 30 days: 1 catch on 1 evening.', 'A check found a difference']);
});

test("H9.6: today's sentences where there is nothing, and nothing at all from an import", () => {
  const { last, caught } = of(eveningsViews['no evening']());
  assert.deepEqual([last.says, last.line, caught.sub], [['No flight from Dispatch to off blocks yet.'], null, 'Last 30 days: nothing to report.']);
  assert.equal(eveningsOf(loadInsights('none')), null);
  assert.equal(eveningsOf(loadInsights('imported')), null);
  assert.deepEqual(eveningsOf(loadInsights('full-imported')), eveningsOf(loadInsights('full')), 'an import changes nothing here');
});

test('how each part is measured is said with the words of today', () => {
  const view = full();
  view.unreadable = 1;
  const { last, bars, caught } = of(view);
  assert.deepEqual([last, bars, caught].map((p) => p.how.title), ['Evening timeline', 'Dispatch to off blocks', 'Caught']);
  assert.match(last.how.measure.method, /^From pressing Dispatch to off blocks, split by what was stored: .* What can't be told apart is called that\. 1 flight can't be read and is left out\. Method /);
  assert.match(bars.how.measure.method, /^Minutes from pressing Dispatch to off blocks, with the rolling median of the last 5\./);
  assert.match(caught.how.measure.method, /^A check that found a difference before off blocks, and each newer plan that was read\./);
});

test('the shares of an evening add up to its minutes', () => {
  const view = full(), last = view.evenings.last!, kinds = ['tool', 'pilot', 'waypoint', 'unknown'] as const;
  let at = 0;
  last.pieces = [10.4, 6.4, 5.4, 1.4].map((long, i) => ({ ...last.pieces[0], kind: kinds[i], step: null, from: at, to: (at += long) }));
  last.minutes = at;
  const shares = [...of(view).last.says[1].split(': ')[1].matchAll(/(\d+) min/g)].map((m) => +m[1]);
  assert.equal(shares.reduce((a, b) => a + b, 0), 24);
});
