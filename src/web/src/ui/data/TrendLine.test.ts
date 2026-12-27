import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { everyG, everyRate, LANDINGS, LAST20, landings, last20, scores } from '../gallery/recorded.ts';

const TrendLine = await part('data/TrendLine');
const key = (on: Element, name: string) => { const e = new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }); act(() => { on.dispatchEvent(e); }); return e.defaultPrevented; };
/** Drawn by a page that keeps what was chosen. */
function drawn(points = landings, value = 'f19', more = {}) {
  const at = (v: string) => h(TrendLine, { ...LANDINGS, points, value: v, onPick: (id: string) => { value = id; again(at(id)); }, ...more });
  const { place, find, again } = draw(at(value));
  return { place, find, chosen: () => value };
}

test('risk 2: the arrow keys move the chosen point, Home and End go all the way, and each is announced', () => {
  const opened: string[] = [], { find, chosen } = drawn(landings, 'f19', { onOpen: (id: string) => opened.push(id) }), chart = find('[role="slider"]'), said = () => [chart.getAttribute('aria-valuetext'), find('[role="status"]').textContent];
  assert.equal(chart.tabIndex, 0);
  assert.equal(key(chart, 'ArrowLeft'), true);
  assert.deepEqual([chosen(), ...said()], ['f18', '2 Jan', landings[18].said]);
  key(chart, 'ArrowRight');
  key(chart, 'ArrowRight');
  assert.deepEqual([chosen(), chart.getAttribute('aria-valuenow')], ['f19', '20']);
  key(chart, 'Home');
  assert.equal(chosen(), 'f0');
  key(chart, 'ArrowLeft');
  assert.equal(chosen(), 'f0');
  key(chart, 'End');
  key(chart, 'Enter');
  assert.deepEqual([chosen(), opened, key(chart, 'a')], ['f19', ['f19'], false]);
});

test('risk 3: a landing that was not recorded is no point: the line has a gap, and it is still told', () => {
  const { place, find, chosen } = drawn(landings, 'f12');
  assert.equal(place.querySelectorAll('.wl-chart__line').length, 2);
  assert.equal(place.querySelectorAll('svg.wl-chart circle:not([data-chosen])').length, 20);
  key(find('[role="slider"]'), 'ArrowLeft');
  assert.deepEqual([chosen(), find('[role="status"]').textContent, place.querySelector('[data-chosen]')], ['f11', '6 Dec: the landing was not recorded.', null]);
  assert.equal(place.querySelectorAll('tbody tr')[11].textContent, '6 DecNot recorded');
});

/** What every element says its width is, for one test. */
function wide(width: number, what: () => void) {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
  try { what(); } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
}
const cells = (place: Element) => [...place.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent));
const num = (e: Element, name: string) => Number(e.getAttribute(name));
const dotsOf = (place: Element) => [...place.querySelectorAll('svg.wl-chart circle:not([data-chosen])')].map((c) => ({ x: num(c, 'cx'), y: num(c, 'cy'), sign: c.getAttribute('data-sign') }));
const keyOf = (place: Element) => [...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent);

test('risk 1: the last 20 with gates and scores: a name, a table with the same values, the figure of the chosen one, ten on a phone', () => {
  const points = last20();
  for (const [width, many] of [[700, 20], [390, 10]] as const) wide(width, () => {
    const { place, find } = drawn(points, 'f19', LAST20), rows = cells(place), shown = points.slice(-many);
    assert.equal(find('[role="slider"]').getAttribute('aria-label'), `G at touchdown, stable at 1,000 and 500 ft, and score of your last ${many} flights`);
    assert.deepEqual(rows[0], ['Day', 'G at touchdown', 'Landing rate', ...(many === 20 ? ['1,000 ft', '500 ft'] : ['1,000', '500']), 'score']);
    assert.deepEqual(rows.slice(1), shown.map((p) => [p.name, p.figure, p.also ?? 'Not recorded', ...p.gates!.map((g) => LAST20.gateWords[g]), p.score ?? 'No score']));
    const words = [...place.querySelectorAll('svg.wl-chart text')].map((t) => t.textContent);
    assert.deepEqual(shown.filter((p) => p.score && !words.includes(p.score)), []);
    assert.deepEqual([...place.querySelectorAll('.wl-chart__word--strong')].map((t) => t.textContent), ['92', '1.24 G']);
    assert.equal(find('[role="status"]').textContent, '10 Jan: 1.24 G, good, 150 ft/min, stable by 1,000 ft, score 92');
    // One point for the landing and one for each gate, all in the column of their flight.
    const dots = dotsOf(place);
    assert.equal(dots.length, many * 3);
    assert.equal(new Set(dots.map((d) => d.x)).size, many);
  });
});

test('risk 1: every landing and the scores can be chosen by keys, and their table has every line that is drawn', () => {
  wide(390, () => {
    const every = drawn(everyG.points, 'e47', everyG);
    assert.equal(dotsOf(every.place).length, 48);
    key(every.find('[role="slider"]'), 'Home');
    assert.deepEqual([every.chosen(), every.find('[role="status"]').textContent], ['e0', everyG.points[0].said]);
    assert.deepEqual(cells(every.place).slice(1), everyG.points.map((p) => [p.name, p.best ? `${p.figure}, best landing score` : p.figure, p.usual?.figure ?? 'Not yet']));
    assert.equal(every.place.querySelectorAll('svg.wl-chart .wl-chart__best').length, 1);
    const all = drawn(scores.points, 'f19', scores);
    assert.deepEqual(cells(all.place)[0], ['Day', 'Landing score', 'Flight score', 'Usual, last 5']);
    assert.deepEqual(cells(all.place)[12], ['6 Dec', 'No score', 'No score', '80']);
  });
});

test('risk 2: firm and hard are hollow, soft and good are filled alike, and the key says so', () => {
  const points = last20().map((p, i) => (i === 5 ? { ...p, value: 2.4, inBand: false } : p)), { place } = drawn(points, 'f19', LAST20), signs = dotsOf(place).slice(0, 20).map((d) => d.sign);
  assert.deepEqual(points.map((p) => (p.value === null ? 'none' : p.value > 1.5 ? 'out' : 'in')), signs);
  assert.deepEqual(keyOf(place), ['soft or good, stable', 'firm or hard, not yet stable', 'not recorded', 'the last flight']);
});

test('risk 3: a landing without G stands in its own row under the scale, wherever its rate is, and the table has its ft/min', () => {
  const without = [4, 5, 17], points = last20(without);
  for (const data of [{ ...LAST20 }, { ...LAST20, gates: undefined, score: undefined }]) wide(700, () => {
    const { place, find } = drawn(points, 'f17', data), band = find('.wl-chart .wl-chart__band'), dots = dotsOf(place).slice(0, 20), row = new Set(without.map((i) => dots[i].y));
    assert.equal(row.size, 1);
    const [y] = row, label = [...place.querySelectorAll('svg.wl-chart text')].find((t) => t.textContent === 'ft/min')!;
    assert.equal(num(label, 'y'), y + 5);
    assert.ok(y > num(band, 'y') + num(band, 'height'));
    for (const [i, d] of dots.entries()) if (points[i].value !== null) assert.ok(d.y < y - 10, `${i} is on the scale`);
    assert.deepEqual(without.map((i) => dots[i].sign), ['in', 'in', 'out']);
    // The scale is the one it has without them.
    const alone = drawn(points.map((p) => (p.other ? { ...p, other: false } : p)), 'f17', { ...data, other: undefined }), high = (all: { y: number }[]) => all.filter((_, i) => points[i].value !== null).map((d) => d.y);
    if (data.gates) assert.deepEqual(high(dots), high(dotsOf(alone.place).slice(0, 20)));
    assert.deepEqual(cells(place)[18].slice(0, 3), ['27 Dec', 'Not recorded', '260 ft/min']);
    assert.match(find('[role="status"]').textContent!, /^27 Dec: 260 ft\/min, outside your band, G not recorded/);
    assert.equal(place.querySelectorAll('.wl-chart .wl-chart__line').length, 4);
  });
  // The row is there only where a landing needs it, and landings without G count as landings.
  assert.ok(![...drawn(last20(), 'f19', LAST20).place.querySelectorAll('text')].some((t) => t.textContent === 'ft/min'));
  assert.equal(drawn(last20([18]).slice(18), 'f19', LAST20).place.querySelectorAll('svg.wl-chart').length, 1);
});

test('risk 4: what was not recorded is a small point under the scale, a gap in every line, and words in the table', () => {
  for (const [points, more, at] of [[landings, {}, 11], [last20(), LAST20, 11], [everyRate.points, everyRate, 39], [scores.points, scores, 11]] as const) wide(700, () => {
    const { place, find } = drawn(points as typeof landings, points.at(-1)!.id, more), svg = find('svg.wl-chart'), dot = dotsOf(place).find((d) => d.sign === 'none')!;
    const lowest = Math.max(...dotsOf(place).slice(0, points.length).filter((d) => d.sign !== 'none').map((d) => d.y));
    assert.ok(dot.y > lowest + 8 && dot.y < num(svg, 'height') + 220, `${dot.y} under ${lowest}`);
    assert.match(cells(place)[at + 1][1]!, /^(Not recorded|No score)$/);
    const way = [...svg.querySelectorAll('.wl-chart__line:not([data-quiet], [data-dash])')].map((l) => l.getAttribute('d')!);
    if (!('form' in more) || more.form !== 'dots') assert.equal(way.length, 2);
    assert.ok(way.every((d) => !d.includes('NaN')));
  });
});

test('text of a flight and of a row is drawn as typed', () => {
  const bad = '<img src=x onerror=y()>', { place } = drawn(last20().map((p) => ({ ...p, figure: bad, score: bad, said: bad })), 'f19', { ...LAST20, other: { name: bad }, score: { name: bad }, signs: { in: bad } });
  assert.equal(place.querySelector('img'), null);
  assert.ok([...place.querySelectorAll('svg.wl-chart text')].some((t) => t.textContent === bad));
});

test('a value beyond the scale makes it larger, the word for hard comes with it, and no words at the side cover each other', () => {
  const side = (g: number) => [...drawn(last20().map((p, i) => (i === 3 ? { ...p, value: g, inBand: false } : p)), 'f19', LAST20).place.querySelectorAll('svg.wl-chart text')].filter((t) => ['soft', 'good', 'firm', 'hard'].includes(t.textContent!)).map((t) => ({ text: t.textContent!, y: num(t, 'y') })).sort((a, b) => a.y - b.y);
  assert.deepEqual(side(1.56).map((w) => w.text), ['firm', 'good', 'soft']);
  assert.deepEqual(side(2.3).map((w) => w.text), ['hard', 'firm', 'good', 'soft']);
  const most = side(6);
  assert.ok(most.some((w) => w.text === 'good') && most.every((w, i) => !i || w.y - most[i - 1].y >= 14));
});

test('the key names a line only where one is drawn, and the best is marked in the row of its own measure too', () => {
  const signs = { line: 'the line', best: 'the best' }, none = drawn(last20([...Array(20).keys()]), 'f19', { ...LAST20, signs });
  assert.deepEqual([none.place.querySelectorAll('svg.wl-chart .wl-chart__line').length, keyOf(none.place)], [0, []]);
  // Points with a gap at each side: no two are joined.
  const apart = drawn(last20(Array.from({ length: 10 }, (_, i) => i * 2)).map((p, i) => ({ ...p, best: i === 4 })), 'f19', { ...LAST20, signs }), mark = apart.find('svg.wl-chart .wl-chart__best').getAttribute('d')!, dot = dotsOf(apart.place)[4];
  assert.deepEqual([keyOf(apart.place), mark.startsWith(`M${dot.x - 5} ${dot.y - 16}`)], [['the best'], true]);
  assert.deepEqual(keyOf(drawn(last20().map((p, i) => ({ ...p, best: i === 11 })), 'f19', { ...LAST20, signs }).place), ['the line']);
});

test('a goal is two dashed lines, and the key names only what is drawn', () => {
  const { place } = drawn(everyRate.points, 'e47', everyRate);
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-chart__line[data-dash]').length, 2);
  assert.deepEqual(keyOf(place), Object.values({ a: 'in your band', b: 'not in it', c: 'not recorded', d: 'the newest', e: 'your usual, last 10', f: 'your band', g: 'your goal, 120 to 200 ft/min', h: 'your best landing score' }));
  const plain = drawn([], 'e47', { ...everyRate, points: everyRate.points.slice(-3), goal: undefined });
  assert.ok(!keyOf(plain.place).some((k) => /goal|best|not recorded/.test(k!)));
});

test('the finger and the mouse choose the nearest point, also at the edges', () => {
  const { find, chosen } = drawn(), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 100, width: 1000 }) as DOMRect;
  const at = (x: number, type = 'click') => { act(() => { chart.dispatchEvent(new window.MouseEvent(type, { bubbles: true, clientX: x })); }); return chosen(); };
  assert.deepEqual([at(100), at(1100), at(100 + 60 + 900 / 19 * 3, 'pointermove')], ['f0', 'f19', 'f3']);
});

test('outside of the band a point is hollow, also the chosen one', () => {
  const { place } = drawn(landings, 'f14');
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart [data-sign="out"]')].length, 3);
});

test('fewer than two recorded points are no line', () => {
  assert.equal(drawn(landings.slice(11, 13), 'f12').place.innerHTML, '');
  assert.equal(drawn([], '').place.innerHTML, '');
  assert.equal(drawn(landings.slice(12, 14), 'f12').place.querySelectorAll('.wl-chart__line').length, 1);
});

test('the last day ends at the end of the drawing, the words of the band and of a row begin at its other end', () => {
  const { place } = drawn(landings.map((p, i) => (i === 1 ? { ...p, value: null, other: true } : p)), 'f19', { other: { name: 'ft/min' } }), day = [...place.querySelectorAll('.wl-chart__word--strong')].at(-1)!;
  assert.deepEqual([day.textContent, day.getAttribute('text-anchor'), day.getAttribute('x')], ['10 Jan', 'end', '700']);
  assert.equal(place.querySelector('.wl-trend-line__band')!.getAttribute('x'), '0');
  assert.deepEqual([...place.querySelectorAll('[data-row]')].map((e) => [e.textContent, e.getAttribute('x'), e.getAttribute('text-anchor')]), [['ft/min', '0', null]]);
  assert.match(place.querySelector<HTMLElement>('.wl-chart__swatch')!.style.marginLeft, /^-6px$/);
});

test('with a way on only a press chooses, and a flight it does not show gives way to the newest', () => {
  const open = { text: 'Open this flight', press: 'example.open' }, { find, chosen } = drawn(landings, 'f19', { open, onOpen: () => {} }), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 100, width: 1000 }) as DOMRect;
  const at = (type: string) => { act(() => { chart.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: 100 }), { pointerType: 'mouse' })); }); return chosen(); };
  assert.deepEqual([at('pointermove'), at('pointerdown'), find('[data-press="example.open"]').textContent], ['f19', 'f0', open.text]);
  const gone = drawn(landings, 'gone', { open, onOpen: () => {} });
  assert.deepEqual([gone.find('[role="slider"]').getAttribute('aria-valuetext'), gone.place.querySelectorAll('.wl-chart__dot[data-chosen]').length], [landings.at(-1)!.name, 1]);
});

test('both ends of the band stand at their value, also where the scale did not reach so far', () => {
  for (const band of [{ from: 1.2, to: 1.5 }, { from: 1, to: 1.5 }, { from: 1.2, to: 2.4 }]) {
    const { place } = drawn(landings, 'f19', { band }), num = (on: Element, name: string) => Number(on.getAttribute(name)), rect = place.querySelector('svg.wl-chart .wl-chart__band')!;
    // Two landings tell the scale that is drawn.
    const [a, b] = [0, 2].map((i) => ({ g: landings[i].value!, y: num(place.querySelectorAll('svg.wl-chart .wl-chart__dot')[i], 'cy') })), at = (g: number) => a.y + ((g - a.g) / (b.g - a.g)) * (b.y - a.y);
    assert.ok(Math.abs(num(rect, 'y') - at(band.to)) < 0.01 && Math.abs(num(rect, 'y') + num(rect, 'height') - at(band.from)) < 0.01, JSON.stringify(band));
    assert.ok(num(rect, 'y') >= 0 && num(rect, 'y') + num(rect, 'height') <= 220, 'it stays in the drawing');
  }
});

test('points alone with a way on: the chosen flight is its whole column, a sign of its own is kept, and the figure is said once', () => {
  const points = landings.map((p, i) => (i === 4 ? { ...p, sign: 'before' } : p)), { place, find } = drawn(points, 'f4', { form: 'dots', open: { text: 'Open this flight', press: 'example.open' }, onOpen: () => {}, signs: { in: 'met', out: 'missed', before: 'not known' } });
  const at = num(place.querySelectorAll('svg.wl-chart .wl-chart__dot')[4], 'cx'), column = find('svg.wl-chart .wl-chart__picked');
  assert.ok(num(column, 'x') < at && num(column, 'x') + num(column, 'width') > at);
  assert.ok(num(column, 'height') > 150);
  assert.deepEqual([place.querySelectorAll('svg.wl-chart .wl-chart__line').length, place.querySelectorAll('svg.wl-chart .wl-chart__word--strong').length, dotsOf(place)[4].sign, keyOf(place)[2]], [0, 0, 'before', 'not known']);
});
