import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { above, approachAt, approaches, LANES } from '../gallery/recorded.ts';
import { atGate, FT_PER_NM, speedOf, usualOf } from '../lib/approach.ts';

const ApproachLanes = await part('data/ApproachLanes');
const [last, ...before] = approaches, at = (more = {}) => h(ApproachLanes, { ...LANES, height: { ...LANES.height, say: above(last) }, approaches, ...more });
const lines = (place: Element) => ['.wl-chart__line:not([data-newest])', '.wl-chart__line[data-newest]'].map((what) => place.querySelectorAll(`svg.wl-chart ${what}`).length);
const names = (place: Element) => [...place.querySelectorAll('.wl-approach-lanes__name')].map((n) => n.textContent);
const copy = <T>(one: T): T => JSON.parse(JSON.stringify(one));

test('two lanes on one axis, nine lines and the newest over them, with the gates and the words at them', () => {
  const { place, find } = draw(at()), text = find('svg.wl-chart').textContent!;
  assert.deepEqual([names(place), lines(place)], [['Height against a 3 degree path', 'Speed above your own touchdown speed'], [18, 2]]);
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-approach-lanes__gate').length, 4);
  for (const word of ['1,000 ft', '500 ft', 'about 50 ft above', 'still slowing', '10 NM', 'runway', 'gear down', 'your usual landing flaps', 'Flaps 1', 'Flaps full']) assert.ok(text.includes(word), word);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), ['last night', 'your 9 before', 'settled', 'gate', 'gear down', 'usual landing flaps']);
  assert.deepEqual(above(last)!.nm, atGate(last, 1000)!.nm);
});

test('from ten before the newest on they are a band at its true values: two fall away at each end of 20 values, one of fewer, and with under ten a point is a gap', () => {
  const at0 = (count: number, value: (i: number) => number | null) => usualOf(Array.from({ length: count }, (_, i) => [{ nm: 2, value: value(i) }, { nm: 1, value: 0 }, { nm: 0, value: 0 }]));
  assert.equal(at0(9, (i) => i), null);
  assert.deepEqual([at0(10, (i) => i * i), at0(19, (i) => i), at0(20, (i) => i)].map((u) => u![0].usual), [{ from: 1, to: 64 }, { from: 1, to: 17 }, { from: 2, to: 17 }]);
  assert.deepEqual(at0(10, (i) => i || null), [{ nm: 2, usual: null }, { nm: 1, usual: { from: 0, to: 0 } }, { nm: 0, usual: { from: 0, to: 0 } }]);
  // Two points beside each other make a band: one alone is none.
  assert.equal(usualOf(Array.from({ length: 10 }, () => [{ nm: 1, value: null }, { nm: 0, value: 0 }])), null);
  const many = Array.from({ length: 20 }, (_, n) => approachAt(n)), signs = { ...LANES.signs, band: { key: 'your usual, 19 approaches', far: 'the edge of your usual' } }, { place } = draw(at({ approaches: many, signs })), bands = [...place.querySelectorAll('svg.wl-chart:not(.wl-chart__swatch) .wl-approach-lanes__usual')];
  assert.deepEqual([lines(place), bands.length], [[0, 2], 2]);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent).slice(0, 3), ['last night', 'your usual, 19 approaches', 'settled']);
  // Its lowest and highest at 10 NM, against the core's rule worked out by hand: one value falls away at each end.
  const own = bands[0].closest('svg')!, high = Number(own.getAttribute('height')), feet = many.slice(1).map((a) => a.points[0].heightFt! - 10 * FT_PER_NM).sort((a, b) => a - b), y = (v: number) => high - ((v + 200) / 400) * high, [first, ...rest] = bands[0].getAttribute('d')!.match(/-?[\d.]+ -?[\d.]+/g)!.map((p) => p.split(' ').map(Number));
  assert.ok(Math.abs(first[1] - y(feet[17])) < 0.1 && Math.abs(rest.at(-1)![1] - y(feet[1])) < 0.1);
  // A band that runs out of its lane says how far it goes.
  const wide = many.map((a, n) => ({ ...a, points: a.points.map((p, i) => ({ ...p, heightFt: n && i < 3 ? p.heightFt! + 600 : p.heightFt })) }));
  assert.match(draw(at({ approaches: wide, signs })).place.querySelector('div[data-beyond]')!.textContent!, /the edge of your usual \+\d+ ft at/);
});

test('the usual landing flaps are marked also when the newest has none recorded', () => {
  const bare = { ...last, points: last.points.map((p) => ({ ...p, flaps: null })) }, { place, find } = draw(at({ approaches: [bare, ...before] }));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-approach-lanes__config').length, 0);
  assert.ok(find('svg.wl-chart').textContent!.includes('your usual landing flaps'));
  assert.ok([...place.querySelectorAll('.wl-chart__key li')].some((k) => k.textContent === 'usual landing flaps'));
});

test('risk 1: its name is a sentence, and the newest is a table with each of its points', () => {
  const { place, find } = draw(at()), rows = [...place.querySelectorAll('tbody tr')].map((r) => [...r.children].map((c) => c.textContent));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), LANES.label);
  assert.deepEqual([...place.querySelectorAll('thead th')].map((c) => c.textContent), ['Distance', LANES.height.name, LANES.speed.name, 'flaps', 'gear']);
  // The words in the drawing are heard too, each under its own column.
  assert.deepEqual(rows.slice(41).map(([nm, ...r]) => [/^[\d.]+ NM$/.test(nm!), ...r]), [[true, 'about 50 ft above', '', '', ''], [true, '', 'still slowing', '', ''], [true, '', '', 'your usual landing flaps', '']]);
  assert.deepEqual([rows.length, rows[0], rows[40]], [44, ['10.00 NM', '+62 ft', '+50 kt', 'Flaps 1', 'up'], ['0.00 NM', '0 ft', '0 kt', 'Flaps full', 'down']]);
});

test('risk 2: without a touchdown speed the speed lane is not drawn and its reason is said; with one its last point is 0', () => {
  assert.deepEqual(speedOf(last).at(-1), { nm: 0, value: 0 });
  // Also where the last reading is another one, or there is none.
  assert.deepEqual(speedOf({ ...last, points: last.points.map((p) => (p.distanceNm ? p : { ...p, speedKt: 141 })) }).at(-1), { nm: 0, value: 0 });
  assert.deepEqual(speedOf({ ...last, touchdownSpeedKt: null }), []);
  const alone = draw(at({ approaches: [{ ...last, touchdownSpeedKt: null }] }));
  assert.deepEqual([names(alone.place), lines(alone.place)], [[LANES.height.name], [0, 1]]);
  assert.equal(alone.find('.wl-approach-lanes__why').textContent, `${LANES.speed.name}. ${LANES.speed.why}`);
  assert.equal(alone.place.querySelector('tbody td:nth-child(3)')!.textContent, 'Not recorded');
  // The ones before still have theirs: only the newest has no line.
  const others = draw(at({ approaches: [{ ...last, touchdownSpeedKt: null }, ...before] }));
  assert.deepEqual([names(others.place).length, lines(others.place), others.find('.wl-approach-lanes__why').textContent!.includes(LANES.speed.why)], [2, [18, 1], true]);
});

test('nothing recorded of the height: that lane is not drawn, and a line has a gap where some is missing', () => {
  const none = draw(at({ approaches: [{ ...last, points: last.points.map((p) => ({ ...p, heightFt: null })) }] }));
  assert.deepEqual([names(none.place), none.find('.wl-approach-lanes__why').textContent], [[LANES.speed.name], `${LANES.height.name}. ${LANES.height.why}`]);
  // The speed's word stays in the column of the speed.
  assert.ok([...none.place.querySelectorAll('tbody tr')].some((r) => r.children[1].textContent === '' && r.children[2].textContent === 'still slowing'));
  const gap = draw(at({ approaches: [{ ...last, points: last.points.map((p, i) => (i > 9 && i < 14 ? { ...p, heightFt: null } : p)) }] }));
  assert.deepEqual(lines(gap.place), [0, 3]);
  const nothing = draw(at({ approaches: [{ id: 'a', touchdownSpeedKt: null, points: [] }], config: { ...LANES.config, usual: null } }));
  assert.deepEqual([nothing.place.querySelectorAll('svg').length, nothing.place.querySelectorAll('.wl-approach-lanes__why li').length], [0, 2]);
});

test('flaps or gear that can not be told are left out, with the reason; before the first approach its words stand there', () => {
  const { place, find } = draw(at({ approaches: [{ ...last, points: last.points.map((p) => ({ ...p, flaps: null })) }], config: { ...LANES.config, usual: null, why: ['Flaps: the value never changed.'] } }));
  assert.deepEqual([place.querySelectorAll('.wl-approach-lanes__config').length, place.querySelectorAll('svg.wl-chart .wl-chart__mark').length, find('svg.wl-chart').textContent!.includes('gear down')], [0, 0, true]);
  assert.match(find('.wl-approach-lanes__why').textContent!, /^Flaps: the value never changed\.$/);
  assert.equal(draw(at({ approaches: [] })).place.textContent, LANES.empty);
});

test('risk 5: ten approaches are drawn in under 16 ms, once for each change of the data', () => {
  const { place, again } = draw(at()), first = drawingOf(place);
  for (let i = 0; i < 5; i++) again(at({ approaches: copy(approaches) }));
  assert.ok(drawingOf(place) === first);
  const took: number[] = [];
  // Each time another one, so each time all is drawn; the best of them is what it costs without this PC's other work.
  for (let i = 1; i < 12; i++) {
    const next = copy(approaches), began = performance.now();
    next[0].points[3].heightFt = 2800 + i;
    again(at({ approaches: next }));
    took.push(performance.now() - began);
  }
  assert.ok(drawingOf(place) !== first);
  assert.ok(Math.min(...took) < 16, `${Math.min(...took).toFixed(1)} ms`);
});

const moved = (a: typeof last, more: (p: (typeof last)['points'][number], i: number) => object) => ({ ...a, points: a.points.map((p, i) => ({ ...p, ...more(p, i) })) });
const signs = (place: Element) => [...place.querySelectorAll('svg.wl-chart [data-beyond]')], said = (place: Element) => place.querySelector('div[data-beyond]')?.textContent ?? null;
/** The distance at which a sign stands, by its tip. */
const signNm = (place: Element, sign: Element) => { const lane = place.querySelector('svg.wl-chart svg')!, [from, wide] = ['x', 'width'].map((name) => Number(lane.getAttribute(name))); return 10 - ((Number(/-?[\d.]+/.exec(sign.getAttribute('d')!)![0]) - from) / wide) * 10; };
const among = (i: number, k: number, nm: number) => nm <= last.points[i].distanceNm + 0.01 && nm >= last.points[k].distanceNm - 0.01;

test('a line beyond a lane has its true value in words, the farthest of the newest and of those before', () => {
  assert.deepEqual([signs(draw(at()).place).length, said(draw(at()).place)], [0, null]);
  const newest = moved(last, (p, i) => (i === 4 ? { heightFt: p.heightFt! + 500, speedKt: last.touchdownSpeedKt! + 90 } : i === 30 ? { speedKt: last.touchdownSpeedKt! - 25 } : {})), older = moved(before[0], (p, i) => (i === 8 ? { heightFt: p.heightFt! - 900 } : {}));
  const { place } = draw(at({ approaches: [newest, older, ...before.slice(1)] })), nm = (i: number) => `${last.points[i].distanceNm.toFixed(2)} NM`, words = said(place)!;
  assert.match(words, /^Beyond the drawing, at the farthest: Height against a 3 degree path, last night \+\d+ ft at /);
  for (const part of [`last night +90 kt at ${nm(4)}`, `last night -25 kt at ${nm(30)}`, 'your 9 before -']) assert.ok(words.includes(part), `${part} in ${words}`);
  assert.ok(signs(place).some((s) => !s.hasAttribute('data-newest')) && signs(place).some((s) => s.hasAttribute('data-newest')));
});

test('each place where one line leaves its lane or comes back has a sign, and two closer than a sign share one', () => {
  const high = (...at: number[]) => (p: { heightFt: number | null }, i: number) => (at.includes(i) ? { heightFt: p.heightFt! + 900 } : {}), lines = (more: ReturnType<typeof high>) => { const { place } = draw(at({ approaches: [moved(last, more)] })); return signs(place).map((s) => signNm(place, s)).sort((a, b) => b - a); };
  const twice = lines(high(4, 5, 6, 7, 20, 21, 22, 23));
  assert.equal(twice.length, 4, 'out and back, two times');
  assert.ok([[3, 4], [7, 8], [19, 20], [23, 24]].every(([i, k], n) => among(i, k, twice[n])), `${twice}`);
  // From the start on it is outside, so it only comes back.
  const [back, ...none] = lines(high(0, 1, 2));
  assert.ok(among(2, 3, back) && none.length === 0);
  // With a gap on both sides there is no way back in: it stands where it is farthest.
  const { place } = draw(at({ approaches: [moved(last, (p, i) => (i === 9 || i === 12 ? { heightFt: null } : i === 10 ? { heightFt: p.heightFt! + 900 } : i === 11 ? { heightFt: p.heightFt! + 1500 } : {}))] })), [one, ...more] = signs(place);
  assert.ok(among(11, 11, signNm(place, one)) && more.length === 0, 'at the farthest');
  // The tip is outside of the lane.
  const [, top] = place.querySelector('svg.wl-chart .wl-approach-lanes__gate')!.getAttribute('d')!.match(/ ([\d.]+)V/)!;
  assert.ok(Number(one.getAttribute('d')!.match(/-?[\d.]+/g)![1]) < Number(top));
  // A short way out: both places lie closer than a sign is wide.
  const spike = lines((p, i) => (i === 10 ? { heightFt: p.heightFt! + 170 } : {}));
  assert.equal(spike.length, 1);
  assert.ok(among(9, 11, spike[0]));
});
