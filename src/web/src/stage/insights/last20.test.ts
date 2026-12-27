// The last 20 flights in words (H2): the risks of the plan, and what is said where something is missing.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { landed, last20Views } from '../../testing/last20Views.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { chart, gatesSay, last20, newestLanded, words } from './last20.ts';

const newestFirst = (view: Parameters<typeof last20>[0]) => last20(view)!.points.toReversed();
const hardOf = (side: { at: number; text: string }[]) => side.find((s) => s.text === 'hard')?.at;

test('the flights from the oldest to the newest, each with its figures', () => {
  const { points } = last20(last20Views.full())!, said = points.map((p) => p.said);
  assert.equal(points.length, 20);
  assert.deepEqual([said[19], said[18]], ['10 Jan, XEXB to XEXA: 1.24 G, good, 150 ft/min, stable by 1,000 ft, score 92.', '2 Jan, XEXA to XEXC: 1.29 G, good, 185 ft/min, stable by 1,000 ft, score 91.']);
  assert.equal(said[11], '6 Dec 2025, XEXB to XEXA: landing not recorded, stable by 1,000 ft, no score.');
  assert.equal(said[1], '20 Oct 2025, XEXB to XEXA: 220 ft/min, in your band, G not recorded, stable by 1,000 ft, score 74.');
  // Of one flight the list says it all.
  assert.deepEqual([last20(loadInsights('none')), last20(last20Views.one())], [null, null]);
  const away = last20Views.full();
  Object.assign(away.logbook[0], { to: null, toReason: 'endedElsewhere', landedAt: 'XEXC' });
  assert.match(newestFirst(away)[0].said, /^10 Jan, XEXB to XEXC: /);
  // The newest that was recorded is chosen first.
  assert.deepEqual([newestLanded(last20(last20Views['not recorded']())!.points).id, newestLanded(points.map((p) => ({ ...p, value: null, other: undefined }))).id], ['f1', 'f0']);
});

test("risk 1: the sentence of every flight has the point's own figures, and its fill goes with its word", () => {
  for (const name of landed) for (const p of last20(last20Views[name]())!.points) {
    const says = (text: string) => assert.ok(p.said.includes(text), `${name}: "${p.said}" has no "${text}"`), word = /, (soft|good|firm|hard|in your band|outside your band),/.exec(p.said)?.[1];
    assert.ok(p.said.startsWith(`${p.name}, `) || p.said.startsWith(`${p.name}: `));
    says(p.value === null && !p.other ? 'landing not recorded' : p.figure);
    if (p.value !== null) assert.equal(p.figure, `${p.value.toFixed(2)} G`);
    if (p.value !== null) says(p.also ?? 'landing rate not recorded');
    says(p.score ? `score ${p.score}.` : 'no score.');
    assert.equal(p.inBand, word === 'soft' || word === 'good' || word === 'in your band', p.said);
    const [high, low] = p.gates.map((g) => (g === 'none' ? null : g === 'yes'));
    says(gatesSay(high, low));
  }
});

test('risk 2: each gate has three states with a word each, and one that was not recorded is never "not yet"', () => {
  const said = [true, false, null].flatMap((high) => [true, false, null].map((low) => gatesSay(high, low)));
  assert.deepEqual(said, [
    'stable by 1,000 ft', 'stable by 1,000 ft, no longer at 500 ft', 'stable by 1,000 ft, 500 ft not recorded',
    'stable by 500 ft, not yet at 1,000 ft', 'not yet stable at 500 ft', 'not yet stable at 1,000 ft, 500 ft not recorded',
    'stable by 500 ft, 1,000 ft not recorded', 'not yet stable at 500 ft, 1,000 ft not recorded', 'gates not recorded',
  ]);
  assert.equal(new Set(Object.values(chart.gateWords)).size, 3);
  assert.deepEqual(newestFirst(last20Views['not recorded']()).slice(0, 9).map((p) => p.gates.join(' ')), ['none none', 'yes yes', 'yes not', 'yes none', 'not yes', 'not not', 'not none', 'none yes', 'none not']);
});

test('nothing that was not recorded is a zero: a landing, a rate and a score say so', () => {
  const [none, noRate] = newestFirst(last20Views['not recorded']());
  assert.deepEqual([none.value, none.other, none.figure, none.also, none.score, none.said], [null, undefined, 'Not recorded', null, null, '10 Jan, XEXB to XEXA: landing not recorded, gates not recorded, no score.']);
  assert.deepEqual([noRate.figure, noRate.also, noRate.said], ['1.29 G', null, '2 Jan, XEXA to XEXC: 1.29 G, good, landing rate not recorded, stable by 1,000 ft, score 91.']);
});

test('H2.7: a landing without a G is off the scale and has its rate and its band word; the key then says so', () => {
  const view = last20Views['without a G'](), { all, few } = last20(view)!, [first, , , far] = newestFirst(view);
  assert.deepEqual([first.value, first.other, first.inBand, first.figure, first.also], [null, true, true, '220 ft/min', '220 ft/min']);
  assert.equal(first.said, '10 Jan, XEXB to XEXA: 220 ft/min, in your band, G not recorded, stable by 1,000 ft, score 92.');
  assert.deepEqual([far.inBand, /outside your band/.test(far.said)], [false, true]);
  assert.match(all.signs.in + few.signs.in, /in your band.*in your band/);
  // Only the older ten have one: the phone's key does not speak of it.
  const { all: long, few: ten } = last20(last20Views.full())!;
  assert.deepEqual([/band/.test(long.signs.in), ten.signs.in], [true, 'soft or good, stable']);
});

test("H2.8: the word and the fill are the core's by the type of the flight, and one height is named hard only where it is that for all", () => {
  const view = last20Views['two types'](), { all, few } = last20(view)!, [, hard, , , firm] = newestFirst(view);
  assert.deepEqual([hard.value, hard.said.includes(', hard,'), firm.value, firm.said.includes(', firm,')], [1.8, true, 1.8, true]);
  assert.deepEqual([hard.inBand, firm.inBand, hardOf(all.side), hardOf(few.side)], [false, false, undefined, undefined]);
  assert.equal(hardOf(last20(last20Views['a hard one']())!.all.side), 1.75);
  // The other type is among the older ten alone: a phone may name the height.
  Object.assign(view.logbook[1], { aircraft: 'XTWN', word: 'firm' });
  view.logbook[15].aircraft = 'XJET';
  const older = last20(view)!;
  assert.deepEqual([hardOf(older.all.side), hardOf(older.few.side)], [undefined, 2.6]);
  // A type the core has no limit for, or a landing with another word than the height says.
  view.logbook[0].aircraft = 'XNEW';
  assert.equal(hardOf(last20(view)!.few.side), undefined);
  const heavy = last20Views['a hard one']();
  Object.assign(heavy.logbook[2], { g: 1.6 });
  assert.equal(hardOf(last20(heavy)!.all.side), undefined);
});

test('soft is not set over good, and no word is one of a fault', () => {
  assert.equal(words.band, 'G at touchdown. Soft is under 1.2 G, good up to 1.5. Softer is not better.');
  assert.doesNotMatch(JSON.stringify([words, chart, last20(last20Views['a hard one']())]), /best|damage|inspection|unsafe|caution/i);
});
