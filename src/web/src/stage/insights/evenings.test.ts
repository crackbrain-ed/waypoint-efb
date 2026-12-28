// The evenings in words (H9): no figure below its count, no score, no piece named by a guess, and today's sentences where there is nothing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../../testing/dom.ts';
import { evening, eveningCases, eveningsOfMinutes, eveningsViews, full, served } from '../../testing/eveningsViews.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import type { Insights } from '../../state.ts';

after(close);
const { eveningsOf, habitOf, pieceWord, stepsOf, ticksOf } = await source('/src/stage/insights/evenings.ts') as typeof import('./evenings.ts');
const { PIECE_WORDS } = await source('/src/insights.ts') as typeof import('../../insights.ts');
const of = (view: Insights) => eveningsOf(view)!;

test('H9.2: the last evening leads, and the first ten stand beside the middle only from sixty evenings on', () => {
  assert.deepEqual(of(full()).top, { quiet: 'Last evening, 9 Jan', title: '24 min from Dispatch to off blocks', say: 'Waiting for a tool: 11 min, 9 in the middle of 20 evenings.' });
  const view = full(), middle = () => of(view).bars.says[0];
  assert.equal(middle(), 'The middle of your last 20 evenings is 30 min. 1 flight without a value. Your first ten evenings took about 34 min.');
  view.home.form.pushback.told = 59;
  assert.doesNotMatch(middle(), /first ten/);
  view.home.form.pushback.told = 60;
  view.home.form.pushback.first10 = null;
  assert.doesNotMatch(middle(), /first ten/);
  view.home.form.pushback.first10 = 72;
  Object.assign(view.evenings.median, { value: 59.7 });
  assert.match(middle(), /is 1 h 00 min\..* Your first ten evenings took about 1 h 12 min\.$/);
  view.evenings.median = { value: 30, counted: 20, of: 20 };
  view.home.form.pushback.first10 = null;
  assert.equal(middle(), 'The middle of your last 20 evenings is 30 min.');
});

test('E8.1c: a step has its middle beside it, the services say each of them, and what was not read says so', () => {
  const say = ({ rows, note }: ReturnType<typeof stepsOf>) => [...rows.map((r) => [r.name, r.under, r.figure + (r.beside ?? '')].filter(Boolean).join(' | ')), note];
  const { account, middles } = served();
  assert.deepEqual(say(stepsOf(account, middles)), [
    "wayPoint's own steps | 6 min, the middle 6", 'Waiting for a tool | 5 min, the middle 7', 'Services at the stand | Boarding 18 min, fuel 9, catering 12. They overlap. | 31 min, the middle 19', 'Your own time | 8 min, the middle 8', 'Not told apart | 14 min, the middle 11',
    'The middle of your last 20 evenings before this one, over all aircraft. Services at the stand and not told apart: of the 11 evenings where the services were read.',
  ]);
  const [waypoint, tool, services] = stepsOf(account, middles).rows;
  assert.deepEqual([waypoint.mark, tool.bar, tool.mark, services.bar, services.mark], [6 / 31, 5 / 31, 7 / 31, 1, 19 / 31]);
  // The core says whether two ran at once, and why there is no step.
  const apart = served({ services: [[18], [null, 2, 1], [null]], overlap: false }), kept = full().evenings.last!, unread = evening([['tool', 9]], []);
  assert.equal(stepsOf(apart.account, []).rows[2].under, "Boarding 18 min, fuel can't tell (1 of 2 runs read to the end), catering can't tell.");
  assert.deepEqual([stepsOf(apart.account, []).note, stepsOf(apart.account, []).rows.some((r) => 'mark' in r)], [null, false]);
  assert.deepEqual([kept, unread].map((e) => { const { figure, under, bar } = stepsOf(e.account, e.middles).rows[2]; return [figure, under, bar]; }), [["can't tell", 'Not kept before 1.0.16.', undefined], ["can't tell", 'No service was read on this evening.', undefined]]);
  const why = (reason: 'noEnd' | 'noTimes') => { const { account: a, middles: m } = evening([['tool', 9]], [], { reason }); return stepsOf(a, m).rows[2].under; };
  assert.deepEqual([why('noEnd'), why('noTimes')], ["A service was read, but wayPoint doesn't know its end.", 'A service was read, not from its start to its end.']);
  assert.equal(stepsOf({ ...apart.account, services: [] }, apart.middles).rows.find((r) => r.id === 'services')!.under, undefined, 'no service known: no sentence');
  assert.equal(stepsOf(kept.account, kept.middles).note, 'The middle of your last 20 evenings before this one, over all aircraft.');
});

test('the last ten evenings stand beside what is usual, the aim only where it was set, and what changed only as the core says it', () => {
  const told = (view: Insights) => { const { figures, changed } = habitOf(view); return [...figures.map((f) => `${f.label}: ${f.figure} ${f.unit}, ${f.under}`), ...changed]; }, view = eveningCases.evening().insights;
  const usual = 'Your usual: 42 to 66 min, 17 of the 19 before the last flight', changed = '17 of your last 20 times from Dispatch to off blocks were longer than 30 of the 40 before them, since 2 Dec 2025.';
  assert.deepEqual(told(view), ['First ten and last ten: 34 and 58 min, Dispatch to off blocks, the middle of each', usual, 'Your aim: up to 45 min, outside your aim: 58 min, last 10', changed]);
  view.home.form.pushback.told = 59;
  view.home.form.pushback.last10.value = 45.4;
  assert.deepEqual(told(view), ['Your last 10: 45 min, Dispatch to off blocks, the middle', usual, 'Your aim: up to 45 min, in your aim: 45 min, last 10', changed]);
  // wayPoint names a goal by itself too: that is no aim of the pilot.
  view.coaching.goals[0].chosen = false;
  view.answers.answers.find((a) => a.id === 'evening')!.changes = [];
  view.home.form.pushback.last10 = { value: null, counted: 0, of: 10 };
  assert.deepEqual(told(view), [usual]);
  assert.deepEqual(told(eveningCases['evening one']().insights), []);
});

test('no median and no chart before the fifth flight and two evenings', () => {
  for (const [name, left] of [['four', ''], ['one', ''], ['no evening', ' 7 without a value.']] as const) {
    const { top, bars } = of(eveningsViews[name]());
    assert.doesNotMatch(JSON.stringify(top), /middle/, name);
    assert.deepEqual([bars.chart, bars.says[0]], [null, `A trend starts with your fifth flight and two evenings wayPoint knows enough about.${left}`], name);
  }
  // One evening of forty flights is no median.
  const view = full();
  view.evenings.bars = view.evenings.bars.slice(-1);
  view.evenings.median = { value: 52, counted: 1, of: 40 };
  assert.equal(of(view).bars.says[0], 'A trend starts with your fifth flight and two evenings wayPoint knows enough about. 39 without a value.');
  assert.deepEqual(of(eveningsViews['no evening']()).top, { quiet: null, title: 'From Dispatch to off blocks', say: null });
});

test('risk 2: a piece has the name of its step only where the recording holds it', () => {
  assert.deepEqual((['book', 'plan', 'file', null] as const).map((step) => pieceWord({ kind: 'waypoint', step })), ['Book', 'Plan', 'File', 'A wayPoint step']);
  // A step on another kind, or one that is not known, names nothing.
  for (const kind of ['tool', 'services', 'pilot', 'unknown'] as const) assert.equal(pieceWord({ kind, step: 'plan' }), PIECE_WORDS[kind]);
  assert.equal(pieceWord({ kind: 'waypoint', step: 'board' as 'plan' }), 'A wayPoint step');
  const unnamed = of(eveningsViews['without names']()).last.line!.pieces;
  assert.deepEqual([...new Set(unnamed.map((p) => p.word))].sort(), Object.values(PIECE_WORDS).filter((w) => w !== PIECE_WORDS.services).sort());
  assert.ok(of(eveningsViews.services()).last.line!.pieces.some((p) => p.kind === 'services' && p.word === 'Services at the stand'));
});

test('H9.3: the last evening with its day, its times, its shares and every new plan', () => {
  const { last } = of(eveningsViews['new plans']());
  assert.deepEqual([...last.says, last.line!.said], ['Last night, from Dispatch at 18:08Z to off blocks at 19:33Z.', "1 h 25 min: 40 min waiting for a tool, 32 min of your own time, 9 min of wayPoint's own steps, 4 min not told apart."]);
  assert.deepEqual(last.line!.pieces.map((p) => p.figure), ['under 1 min', '6 min', '21 min', '3 min', '32 min', '19 min', '4 min']);
  assert.deepEqual(last.line!.marks, [{ at: 27, word: 'A newer plan read', figure: 'after 27 min' }, { at: 58, word: 'A newer plan read', figure: 'after 58 min' }]);
  const older = full();
  older.today = '2026-03-01';
  assert.match(of(older).last.says[0], /^9 Jan, from Dispatch/);
  assert.match(of(older).bars.chart!.points.at(-1)!.said, /^9 Jan, XQAB to XQAA: 24 min/);
  const short = eveningsOfMinutes([1, 2, 1, 2, 1], evening([['unknown', 0.3]]));
  assert.equal(of(short).last.line!.said, 'under 1 min.');
});

test('H9.4: twenty evenings, each with its flight and the middle of the five up to it', () => {
  const { bars } = of(full()), { points, side } = bars.chart!;
  assert.equal(bars.title, 'Dispatch to off blocks, last 20');
  assert.deepEqual(points.slice(3, 5).map((p) => p.usual), [null, { value: 36, figure: '36 min' }]);
  assert.deepEqual([points.length, points.at(-1)!.figure, points.at(-1)!.id], [20, '24 min', full().logbook[0].id]);
  assert.deepEqual(side.map((t) => t.text), ['0', '15 min', '30 min', '45 min']);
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
  assert.match(last.how.measure.method, /^From pressing Dispatch to off blocks, split by what was stored: .* Where wayPoint doesn't know what a minute was, it is called not told apart\. The pushback itself comes after this time\. It is inside taxi out\. 1 flight can't be read and is left out\. Method /);
  assert.match(bars.how.measure.method, /^Minutes from pressing Dispatch to off blocks, with the middle of the last 5\. Your first ten evenings are named from 60 evenings on\./);
  assert.match(caught.how.measure.method, /^A check that found a difference before off blocks, and each newer plan that was read\./);
});

test('the shares of an evening are its steps, so they add up to its minutes', () => {
  // Pieces of 10.4, 6.4, 5.4 and 1.4 min: rounded one by one they would lack two.
  const view = eveningsOfMinutes([23, 24], evening([['tool', 10.4], ['pilot', 6.4], ['waypoint', 5.4], ['unknown', 1.4]])), { steps } = view.evenings.last!.account;
  steps.forEach((s) => { s.shown = ({ tool: 11, pilot: 6, waypoint: 5, unknown: 2 } as Record<string, number>)[s.id] ?? null; });
  const shares = [...of(view).last.line!.said.split(': ')[1].matchAll(/(\d+) min/g)].map((m) => +m[1]);
  assert.equal(shares.reduce((a, b) => a + b, 0), 24);
});
