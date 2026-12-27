// The tab Aircraft and one type (H7): which type is the steadiest, the figures with what is left out, the limits, the airframes and the fuel.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { cardsOf, logbookOf, three } from '../../testing/aircraftViews.ts';
import { close, source } from '../../testing/dom.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import type { Insights, TypeCard } from '../../state.ts';

after(close);
const { aircraftOf, meaning, ratesOf, steadiest, trendOf, typeOf, typeRows } = await source('/src/stage/insights/aircraft.ts') as typeof import('./aircraft.ts');
const card = (name: string | null, gs: number[], rates: number[] = []) => ({ name, landings: gs.map((g) => ({ g, word: 'good' })), rates: rates.map((rate) => ({ rate, inBand: true })) }) as unknown as TypeCard;
const wide = [1.1, 1.2, 1.3, 1.4, 1.5], tight = [1.28, 1.29, 1.3, 1.31, 1.32], plain = (text: string) => text.replaceAll('\u00a0', ' ');
const flown = (type: string | null, many: number, g = 1.3) => ({ type, many, g, wide: 0.2, frames: ['XX-AAA'], every: 7 });

test('risk 1: the steadiest type is told of two types with five landings each, and of no fewer', () => {
  assert.equal(steadiest([card('XTWN', wide), card('XTRI', tight)]), 'XTRI');
  assert.equal(steadiest([card('XTWN', wide), card('XTRI', tight.slice(1))]), null, 'four landings are too few');
  assert.equal(steadiest([card('XTWN', wide), card('XTRI', [1.3, 1.3, 1.3])]), null, 'three landings alike say nothing');
  assert.equal(steadiest([card('XTRI', tight)]), null, 'one type alone');
  assert.equal(steadiest([card('XTWN', wide), card('XPRP', [1.2, 1.3, 1.4, 1.5, 1.6]), card('XTRI', [1.3])]), null, 'two as steady as each other');
  assert.equal(steadiest([card('XTWN', wide), card(null, tight)]), null, 'a type without a name is not named, and the next one is not put in its place');
});

test('risk 1: one landing far off does not decide, and without a G it goes by the rate', () => {
  assert.equal(steadiest([card('XTWN', wide), card('XTRI', [1.29, 1.3, 1.3, 1.3, 1.31, 1.31, 1.3, 2.1])]), 'XTRI');
  assert.equal(steadiest([card('XTWN', [], [100, 200, 300, 400, 500]), card('XTRI', [], [200, 205, 210, 215, 220])]), 'XTRI');
  assert.equal(steadiest([card('XTWN', wide), card('XTRI', [], [200, 205, 210, 215, 220])]), null, 'G and rate are not compared');
});

test('H7.2: the top has the hours on the type flown most; a part without a source is left out', () => {
  const view = three(), { top } = aircraftOf(view)!;
  assert.deepEqual(top, { title: `${Math.round(view.types[0].blockMinutes.value! / 60)} hours on the XTWN`, say: 'Your steadiest landings are on the XPRP.', note: '1 flight without a block time is not in it.' });
  const bare = logbookOf([flown('XTWN', 2)], (rows) => rows.forEach((r) => { r.blockMinutes = null; }));
  assert.deepEqual(aircraftOf(bare)!.top, { title: 'Your aircraft', say: null, note: null });
  assert.equal(aircraftOf(logbookOf([flown(null, 3)]))!.top.title, 'Your aircraft');
  assert.equal(aircraftOf(logbookOf([flown('XTWN', 1)], (rows) => { rows[0].blockMinutes = 25; }))!.top.title, '25 min on the XTWN');
});

test('H7.3: each row of a type has all of the card of today, and says what is missing', () => {
  const [twin, prop, jet] = typeRows(three());
  const said = (row: typeof twin) => row.cells.map((c) => plain([c.text, c.under].filter(Boolean).join(', ')));
  assert.deepEqual(said(twin), ['34', '62 h 29 min, 1 without a value', '1.31 G, 2 without G', '217 ft/min, 1 without a value', '16 of 19, 1 not judged', '10 Jan']);
  assert.deepEqual([twin.under, prop.name, jet.under], ['Hard from 2.2 G', 'XPRP', 'Hard from 1.75 G, a general limit']);
  const held = three(), empty = { value: null, counted: 0, of: 5 }, waits = { ...held, withoutValues: 5, types: held.types.map((t) => ({ ...t, g: empty, rate: empty, landings: [], rates: [], stable: { stable: 0, judged: 0, cantTell: 5 } })) };
  assert.equal(typeRows(waits)[0].cells[2].text, 'Not worked out yet');
  assert.doesNotMatch(JSON.stringify([ratesOf(waits).left, typeRows(waits), typeOf(waits, 'XTWN')!.figures]), /ot recorded|without G|not judged/i);
  const none = typeRows(logbookOf([flown(null, 1)], (rows) => Object.assign(rows[0], { g: null, word: null, rate: null, blockMinutes: null, stable1000: null })))[0];
  assert.equal(none.name, 'Type not told');
  assert.deepEqual(said(none), ['1', 'Not recorded', 'Not recorded', 'Not recorded', 'Not judged', '10 Jan']);
});

test('risk 3: a general limit is said to be one, on the axis, in the row, on the page of the type and in How measured', () => {
  const view = three(), { chart, how } = ratesOf(view), general = typeOf(view, 'XTRI')!, own = typeOf(view, 'XTWN')!;
  assert.deepEqual(chart!.types.map((t) => [t.limit!.at, t.note]), [[2.2, '2 without G'], [2.2, undefined], [1.75, 'general limit']]);
  assert.equal(general.limit, 'Hard from 1.75 G, a general limit: wayPoint has no figure for this type.');
  assert.equal(own.limit, 'Hard from 2.2 G, the limit of this type.');
  assert.doesNotMatch(own.how.measure.method, /general/i);
  for (const said of [general.how.measure.method, how.measure.method]) { assert.match(said, /general limit/); assert.match(said, /Aeronautical Journal/); }
  assert.match(how.measure.method, /Example Safety Digest/);
});

test('TG5, TG6: a hard landing is a word about the touchdown, and no landing is the best', () => {
  const all = JSON.stringify([meaning, ['full', 'one'].map((n) => { const v = n === 'full' ? three() : loadInsights('one'); return [aircraftOf(v), v.types.map((t) => typeOf(v, t.key))]; })]);
  assert.doesNotMatch(all, /inspect|maker|\bbest\b|damage/i);
  assert.match(all, /Softer is not better\./);
});

test('risk 2: no burned fuel is shown; the plan stands only for the last flight, on its own type, and says plan', () => {
  const view = three(), of = (v: Insights, key: string) => typeOf(v, key)!.fuel;
  assert.deepEqual(of(view, 'XTWN').plan, { label: 'Trip fuel', figure: '2,480', unit: 'kg', tag: { text: 'plan' } });
  assert.equal(of(view, 'XTWN').why, "wayPoint can't read fuel yet.");
  assert.equal(of(view, 'XTRI').plan, null, 'another type has not flown last');
  assert.equal(of({ ...view, home: { ...view.home, latest: null } }, 'XTWN').plan, null);
  assert.equal(of({ ...view, home: { ...view.home, latest: { ...view.home.latest!, id: 'f-other' } } }, 'XTWN').plan, null, 'the plan of another flight');
  assert.equal(of({ ...view, home: { ...view.home, latest: { ...view.home.latest!, plan: null } } }, 'XTWN').plan, null);
});

test('H7.4: the airframes add up to the type, a G is the median of all their flights, and none is given when flights are missing here', () => {
  const view = three(), { airframes } = typeOf(view, 'XTWN')!, [a] = view.types[0].airframes, gs = view.logbook.filter((r) => r.aircraft === 'XTWN' && r.registration === a.registration && r.g !== null).map((r) => r.g!).sort((x, y) => x - y);
  const median = (gs[(gs.length - 1) >> 1] + gs[gs.length >> 1]) / 2;
  assert.equal(airframes.rows[0].cells[2].text, `${median.toFixed(2)} G`);
  assert.deepEqual(airframes.rows.map((r) => [r.name, r.cells[0].text]), [['XX-AAA', '21'], ['XX-AAB', '13']]);
  const short = { ...view, logbook: view.logbook.slice(1) }, first = typeOf(short, 'XTWN')!.airframes.rows[0];
  assert.deepEqual([first.cells[2].text, first.cells[3].text], ['Not recorded', `${Math.round(a.rate.value!)} ft/min`]);
  assert.deepEqual(typeOf(view, 'XTRI')!.airframes.rows.map((r) => r.name).sort(), ['No registration recorded', 'XX-CCA']);
  const waits = typeOf({ ...view, withoutValues: 1 }, 'XTWN')!;
  assert.deepEqual([waits.airframes.rows[0].cells[2].text, waits.airframes.sub], ['Not yet', 'Counted once your flights are worked out.'], 'nothing from half a book');
  assert.deepEqual(waits.trend.chart!.points.filter((p) => p.usual), []);
  assert.equal(aircraftOf({ ...view, withoutValues: 1 })!.top.say, null);
});

test('E12: the tab has the airframes of every type, and each stands where its newest flight ended, also when that was not its plan', () => {
  const view = three(), rows = () => aircraftOf(view)!.airframes.rows, first = view.logbook.find((r) => r.registration === 'XX-AAB')!, standing = (name: string) => rows().find((r) => r.name === name)!.cells.at(-1)!.text;
  assert.deepEqual(rows().map((r) => [r.name, r.beside]).slice(0, 3), [['XX-AAA', 'XTWN'], ['XX-AAB', 'XTWN'], ['XX-BBA', 'XPRP']]);
  assert.equal(rows().length, view.types.reduce((n, t) => n + t.airframes.length, 0));
  Object.assign(first, { to: null, landedAt: 'XEXE' });
  assert.equal(standing('XX-AAB'), 'XEXE');
  Object.assign(first, { to: null, landedAt: null });
  assert.equal(standing('XX-AAB'), 'not\u00a0known');
  assert.equal(standing('No registration recorded'), 'not\u00a0known', 'nobody knows that they are one aircraft');
});

test('the last 20 on the type: a gap stays one, the usual starts with the fifth, and few flights have the words', () => {
  const view = three(), trend = trendOf(view, view.types[0]), { points } = trend.chart!;
  assert.equal(points.length, 20);
  assert.equal(points.at(-1)!.id, view.logbook.find((r) => r.aircraft === 'XTWN')!.id);
  assert.deepEqual(points.filter((p) => p.value === null).map((p) => [p.figure.replace(/^\d+ /, ''), !!p.other]), [['Not recorded', false], ['ft/min', true]]);
  assert.equal(trend.note, '1 landing on this type without a landing rate.');
  const five = trendOf(view, view.types[2]).chart!.points;
  assert.deepEqual(five.map((p) => p.usual !== null), [false, false, false, false, true]);
  const few = loadInsights('four');
  assert.equal(trendOf(few, few.types[0]).chart, null);
});

test('a logbook without a G is drawn by the rate in the own band, and says so', () => {
  const view = logbookOf([flown('XTWN', 8)], (rows) => rows.forEach((r) => Object.assign(r, { g: null, word: null }))), { chart, sub } = ratesOf(view), type = typeOf(view, 'XTWN')!;
  assert.match(sub, /G was not recorded\./);
  assert.deepEqual([chart!.band, chart!.types[0].limit], [view.band, null]);
  assert.equal(type.trend.chart!.band, view.band);
  assert.deepEqual([type.figures[0].label, type.figures[0].note, type.figures.some((f) => f.id === 'rate')], ['Median landing', 'G not recorded', false]);
});

test('no recorded flight has no tab, and a type that is not there no page', () => {
  assert.equal(aircraftOf(loadInsights('none')), null);
  assert.equal(aircraftOf(loadInsights('imported')), null);
  assert.equal(typeOf(three(), 'XNON'), null);
  assert.equal(typeOf(three(), undefined), null);
});

test("the cards of the views are the core's: worked out anew from the full logbook they come out the same", () => {
  const view = loadInsights('full'), made = cardsOf(view.logbook, view.band);
  for (const [i, t] of view.types.entries()) for (const key of ['key', 'name', 'flights', 'firstFlown', 'lastFlown', 'blockMinutes', 'rate', 'g', 'airframes'] as const) assert.deepEqual(made[i][key], t[key], `${t.key}, ${key}`);
});

test('with a G on any landing the rate never names the steadiest type, and too few with G are not called none', () => {
  assert.equal(steadiest([card('XTWN', Array(20).fill(1.3), [100, 200, 300, 400, 500]), card('XTRI', [1.2, 1.3, 1.4, 1.5], [200, 201, 202, 203, 204, 205])]), null);
  const view = logbookOf([flown('XTWN', 8)], (rows) => rows.slice(1).forEach((r) => Object.assign(r, { g: null, word: null })));
  assert.match(ratesOf(view).sub, /G was recorded on too few landings\.$/);
  assert.match(trendOf(view, view.types[0]).sub!, /G was recorded on too few landings\.$/);
  assert.match(ratesOf(view).how.measure.method, /vertical speed at main wheel contact/);
});
