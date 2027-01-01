import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, drawingOf, part, window } from '../../testing/ui.ts';
import { AHEAD, broken, EVENING_1, FAST, HOLE, HOP, LATE_DOWN, LONG, SHORT, slip, stopped, unknown, USUAL } from '../gallery/slip.ts';
import { BAND, CELL, cellsOf as cellsIn, wordsOf } from '../lib/slipBand.ts';

const EveningSlip = await part('data/EveningSlip');
const evening = slip(EVENING_1);
const show = (more = {}, picked: string[] = []) => draw(h(EveningSlip, { ...evening, value: null, press: 'example', onPick: (id: string) => picked.push(id), ...more }));
const all = (place: Element, what: string) => [...place.querySelectorAll(what)];
const pressed = (place: Element) => all(place, '[aria-pressed="true"]').map((b) => b.getAttribute('value'));
const marked = (place: Element) => all(place, '.wl-evening-slip__cell[data-on]').map((b) => b.getAttribute('data-part'));
const say = (place: Element) => place.querySelector('.wl-evening-slip__say')!.textContent;
const svg = 'svg.wl-chart ', numbers = (path: Element) => path.getAttribute('d')!.match(/-?[\d.]+/g)!.map(Number);
/** How many pieces a rail has. */
const rail = (place: Element, kind: string) => (place.querySelector(`${svg}.wl-evening-slip__${kind}[data-rail]`)!.getAttribute('d')!.match(/M/g) ?? []).length;
const times = (place: Element) => all(place, `${svg}[data-moment]`).map((t) => t.getAttribute('data-moment'));
const signs = (place: Element) => all(place, '.wl-chart__key li').map((k) => k.textContent);

test('the way and its plan, the two rails under it, and the slip of each moment', () => {
  const { place } = show();
  assert.equal(all(place, `${svg}.wl-evening-slip__flown`).length, 2);
  assert.equal(all(place, `${svg}.wl-evening-slip__plan`).length, 2);
  assert.equal(all(place, `${svg}[data-slip]`).length, 4);
  assert.deepEqual(all(place, `${svg}use`).map((u) => u.getAttribute('href')), ['#sky-sofia', '#sky-airfield']);

});

test('what stood out is marked beside the part the aircraft is in, and stays when it is in another one', () => {
  const { place } = show({ mark: LATE_DOWN, here: 'air' });
  assert.deepEqual([pressed(place), marked(place), say(place)], [['air'], ['air'], evening.parts.air.say]);
  const stretch = numbers(place.querySelector(`${svg}[data-kind="stretch"]`)!), ends = numbers(all(place, `${svg}.wl-evening-slip__mark`)[1]);
  assert.ok(stretch[0] < stretch.at(-2)! && Math.abs(ends[0] - stretch[0]) < 0.1 && Math.abs(ends[3] - stretch.at(-2)!) < 0.1);
  assert.ok(all(place, `${svg}text`).some((t) => t.textContent === '6 min late'));
  assert.deepEqual(signs(place), ['you', 'plan', 'what was different']);
  const after = show({ mark: LATE_DOWN, here: 'in', value: 'in' }).place;
  assert.deepEqual([pressed(after), marked(after), say(after), all(after, `${svg}[data-kind="stretch"]`).length], [['in'], ['in'], evening.parts.in.say, 1]);
  assert.equal(all(show({ mark: FAST }).place, `${svg}circle.wl-evening-slip__mark`).length, 1);
  // An early one runs the other way, and one on the plan's point is a circle.
  const early = numbers(show({ mark: { ...LATE_DOWN, plan: 165 } }).place.querySelector(`${svg}[data-kind="stretch"]`)!);
  assert.ok(early[0] > early[2]);
  assert.equal(all(show({ mark: { ...LATE_DOWN, plan: 159 } }).place, `${svg}circle.wl-evening-slip__mark`).length, 1);
});

test('the marked part is the one the aircraft is in, whatever stood out or is open, and it is no mark on the way', () => {
  const air = show({ mark: { kind: 'part', part: 'air' }, here: 'out' }).place, plain = show({ here: 'in' }).place, open = show({ here: 'air', value: 'in' }).place;
  assert.deepEqual([pressed(air), marked(air), say(air)], [['out'], ['out'], evening.parts.out.say]);
  assert.deepEqual([pressed(plain), marked(plain), say(plain)], [['in'], ['in'], evening.parts.in.say]);
  assert.deepEqual([pressed(open), marked(open), say(open)], [['air'], ['air'], evening.parts.in.say]);
  for (const place of [air, plain]) assert.deepEqual([all(place, '.wl-evening-slip__mark').length, signs(place)], [0, ['you', 'plan']]);
});

test('risk 2: the four parts and the sum are presses that Tab reaches, each with its value and its difference', () => {
  const picked: string[] = [], { place, find } = show({}, picked), buttons = all(place, 'button') as HTMLButtonElement[];
  assert.deepEqual(buttons.map((b) => b.textContent), ['Dispatch to off blocks 64 min +15', 'Taxi out 14 min +2', 'Air time 1:41 h \u22124', 'Taxi in 6 min +1', 'On stand 14 min late']);
  assert.ok(buttons.every((b) => b.tabIndex === 0 && !b.disabled && b.type === 'button' && b.dataset.press === 'example'));
  assert.equal(find('[role="group"]').getAttribute('aria-label'), 'Parts of the evening');
  buttons.forEach(click);
  assert.deepEqual(picked, ['before', 'out', 'air', 'in', 'stand']);
  assert.equal(find('.wl-evening-slip__say').getAttribute('role'), 'status');
});

test('a press changes one sentence and no other word', () => {
  const words = (place: Element) => { const sentence = say(place)!; return [sentence, place.textContent!.replace(sentence, '')]; };
  const [first, rest] = words(show({ value: 'out' }).place), [second, same] = words(show({ value: 'stand' }).place);
  assert.notEqual(first, second);
  assert.equal(rest, same);
  assert.deepEqual(marked(show({ here: 'stand' }).place), []);
});

test('risk 2: the drawing says every time in words, and what stood out', () => {
  const { place, find } = show({ mark: LATE_DOWN });
  assert.equal(find('[role="img"]').getAttribute('aria-label'), `${evening.label} 6 min late into the descent.`);
  assert.deepEqual(all(place, 'tbody tr').map((r) => [...r.children].map((c) => c.textContent)), evening.moments.map((m) => [m.name, m.planTime, m.time]));
});

test('risk 1: the take-off has no time where it would touch, the first and the last always', () => {
  assert.deepEqual(times(show().place).sort(), ['0', '2', '4'], 'drawn 700 px wide');
  assert.deepEqual(times(show(slip(LONG)).place), ['0', '4']);

  const short = times(show(slip(SHORT)).place);
  assert.ok(short.includes('0') && short.includes('4'));
});

test('a part that can\'t be told breaks the line and says so; without the sum there is no press for it', () => {
  const { place } = show({ ...broken(), here: 'out', value: 'out' });
  assert.deepEqual([rail(place, 'flown'), rail(place, 'plan'), all(place, `${svg}[data-slip]`).length], [1, 1, 3]);
  const start = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!)[0], dots = all(place, `${svg}.wl-chart__dot`).map((d) => Number(d.getAttribute('cx')));
  assert.ok(start === dots[1] && dots.length === 4, 'the line begins again at take-off');
  assert.deepEqual([pressed(place), marked(place), say(place)], [['out'], [], 'Off blocks was not recorded.']);
  assert.deepEqual(all(place, 'button').map((b) => b.getAttribute('value')), ['before', 'out', 'air', 'in']);
  // The gap in the way is open too.
  assert.equal(all(place, `${svg}.wl-evening-slip__flown`)[0].getAttribute('d')!.match(/M/g)!.length, 2);
  // One in the middle leaves a piece on both sides.
  const moments = evening.moments.map((m, i) => (i === 2 ? { ...m, flown: null } : m));
  assert.equal(rail(show({ moments }).place, 'flown'), 2);
});

test('planned off blocks before Dispatch stays in the drawing', () => {
  const { place } = show(slip({ plan: [-20, 12, 105, 5], flown: [15, 14, 101, 6] }));
  const [from, , to] = numbers(place.querySelector(`${svg}.wl-evening-slip__plan[data-rail]`)!), you = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!);
  assert.ok(from >= 0 && from < you[0] && to <= 700);
  // The plan begins at its off blocks: Dispatch has no point on it.
  assert.equal(all(place, `${svg}.wl-evening-slip__at`).length, 4);
  assert.equal(place.querySelector('.wl-chart__said')!.textContent, evening.early);
  assert.equal(show().place.querySelector('.wl-chart__said'), null, 'said only where the point is left out');

});

test('nothing known says so, all moments in one minute draw without a fault, and the same evening draws nothing again', () => {
  const none = show(unknown()).place;
  assert.equal(none.querySelector('.wl-chart__empty')!.textContent, evening.empty);
  assert.deepEqual([pressed(none), say(none), signs(none)], [[], '', []]);
  assert.doesNotMatch(show(slip({ plan: [0, 0, 0, 0], flown: [0, 0, 0, 0] })).place.innerHTML, /NaN|Infinity/);
  const { place, again } = show(), first = drawingOf(place);
  again(h(EveningSlip, { ...slip(EVENING_1), value: null, press: 'example', onPick: () => {} }));
  assert.ok(drawingOf(place) === first);
});

/** The aircraft along the evening, a place for each minute. */
const along = (now: number, moved: number[] = []) => ({ moves: { at: Array.from({ length: 186 }, (_, i) => i), now, name: 'The minutes', words: 'Example', press: 'move', onPick: (at: number) => moved.push(at) } });

test('the aircraft, the marks and the parts stand at their true minute', () => {
  const { place } = show({ ...along(130), mark: LATE_DOWN, here: 'air' });
  const dots = all(place, `${svg}.wl-chart__dot`).map((d) => Number(d.getAttribute('cx'))), flown = evening.moments.map((m) => m.flown!), left = dots[0], wide = (dots[4] - left) / (flown[4] - flown[0]);
  const x = (minute: number) => left + minute * wide, near = (found: number, minute: number, what: string) => assert.ok(Math.abs(found - x(minute)) < 0.1, `${what}: ${found}, not ${x(minute)}`);
  flown.forEach((minute, i) => near(dots[i], minute, `moment ${i}`));
  const stretch = numbers(place.querySelector(`${svg}[data-kind="stretch"]`)!), [from, to] = [stretch[0], stretch.at(-2)!];
  near(from, LATE_DOWN.kind === 'stretch' ? LATE_DOWN.plan : NaN, 'the plan of the mark');
  near(to, LATE_DOWN.kind === 'stretch' ? LATE_DOWN.flown : NaN, 'the mark');
  cellsOf(place).forEach((c, i) => { near(c.left, flown[i], `${c.part} begins`); near(c.right, flown[i + 1], `${c.part} ends`); });
  // Rough air met and told, and ATC: their ends too, and the line itself is gone where it shakes.
  const air = show({ ...along(130), stream: AHEAD }).place, xs = (what: string) => numbers(air.querySelector(`${svg}${what}`)!).filter((_, i) => i % 2 === 0), { met: [met], told, atc } = AHEAD;
  for (const [what, span] of [['.wl-evening-slip__rough', met], ['[data-told]', told!]] as const) { near(xs(what)[0], span.from, what); near(xs(what).at(-1)!, span.to, what); }
  const rail = air.querySelector(`${svg}.wl-evening-slip__atc`)!.getAttribute('d')!.match(/-?[\d.]+/g)!.map(Number);
  atc.forEach((a, i) => { near(rail[i * 3], a.from, 'ATC'); near(rail[i * 3 + 2], a.to, 'ATC'); });
  const line = air.querySelector(`${svg}.wl-evening-slip__flown`)!.getAttribute('d')!.split('M').slice(1).map((d) => d.match(/-?[\d.]+/g)!.map(Number).filter((_, i) => i % 2 === 0));
  assert.equal(line.length, 2);
  near(line[0].at(-1)!, met.from, 'the line before'); near(line[1][0], met.to, 'the line after');
  for (const minute of [0, 63, 64, 90, 130, 179, 185]) {
    const one = show(along(minute)).place;
    near(Number(one.querySelector('.wl-evening-slip__now-at')!.getAttribute('cx')), minute, 'the dot');
    near(Number(/translate\(([\d.]+)/.exec(one.querySelector('.wl-evening-slip__aircraft')!.getAttribute('transform')!)![1]), minute, 'the aircraft');
  }
});

test('risk 4: at every minute the aircraft and the marks stand on the line as it is drawn, and where its height is not known on the rail alone', () => {
  const one = slip({ plan: [49, 12, 105, 5], flown: [64, 14, 101, 6] }), flown = ([[78, 0], [100, 36000], [153, 36000], [153, null], [156, 34000], [176, 1200], [179, 0]] as const).map(([at, height]) => ({ at, height })), mark = { ...LATE_DOWN, plan: 94, flown: 100 };
  const { place, again } = show({ ...one, ...along(130), flown, mark }), rail = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!), x = (minute: number) => rail[0] + (minute / 185) * (rail[2] - rail[0]);
  const drawn = place.querySelector(`${svg}.wl-evening-slip__flown`)!.getAttribute('d')!.split('M').slice(1).map((d) => { const n = d.match(/-?[\d.]+/g)!.map(Number); return n.flatMap((v, i) => (i % 2 ? [] : [[v, n[i + 1]]])); });
  assert.equal(drawn.length, 2);
  const on = (left: number) => { const way = drawn.find((w) => w[0][0] <= left + 0.1 && w.at(-1)![0] >= left - 0.1); if (!way) return null; const i = Math.max(1, way.findIndex((p) => p[0] >= left - 0.1)), [a, b] = [way[i - 1], way[i]]; return a[1] + ((left - a[0]) / (b[0] - a[0])) * (b[1] - a[1]); };
  const aircraft = () => { const at = /translate\(([\d.]+) ([\d.]+)/.exec(place.querySelector('.wl-evening-slip__aircraft')?.getAttribute('transform') ?? ''); return at && [Number(at[1]), Number(at[2])]; };
  const stand = (now: number, high?: number | null) => { again(h(EveningSlip, { ...one, flown, mark, ...along(now), high, value: null, press: 'example', onPick: () => {} })); return aircraft(); };
  // Its own height is never the one it is drawn at, where there is a line.
  for (const high of [undefined, 20000]) for (let minute = 78; minute <= 179; minute++) { if (high && minute > 153 && minute < 156) continue; const at = stand(minute, high), wanted = on(x(minute)); assert.ok(at ? wanted !== null && Math.abs(at[1] - wanted) < 0.4 : minute > 153 && minute < 156, `${minute}: ${at}, ${wanted}`); }
  const stretch = numbers(place.querySelector(`${svg}[data-kind="stretch"]`)!);
  for (let i = 0; i < stretch.length; i += 2) assert.ok(Math.abs(stretch[i + 1] - on(stretch[i])!) < 0.4, `the mark at ${stretch[i]}`);
  const ground = numbers(place.querySelector(`${svg}.wl-evening-slip__thin`)!)[1];
  assert.deepEqual([stand(130, null), stand(130, 0)?.[1], stand(154, 0)?.[1], stand(30)?.[1]], [null, ground, ground, ground]);
  assert.ok(stand(154, 34000)![1] < ground && place.querySelector('.wl-evening-slip__now-at'));
});

test('risk 2: what the air was like stands in words, on the drawing where there is room and in the key always', () => {
  const words = (stream: typeof AHEAD) => { const { place } = show({ ...along(130), stream }); return { over: [...all(place, '[data-rough]'), ...all(place, '[data-most]')].map((t) => t.textContent), keys: signs(place), label: place.querySelector('caption')!.textContent! }; };
  const ahead = words(AHEAD), hole = words(HOLE);
  assert.deepEqual(ahead.over, ['rough air told, came', '16 kt ahead at most']);
  assert.deepEqual(ahead.keys, ['the wind on the way: wider and quicker is stronger', 'rough air told', 'rough air met', 'ATC online', 'you', 'plan']);
  assert.ok(ahead.label.endsWith(AHEAD.said));
  assert.deepEqual([hole.over.includes('16 kt behind at most'), hole.keys.slice(1, 3)], [true, ['rough air told, did not come', 'rough air met, not told']]);
  assert.equal(all(show().place, '.wl-wind-stream, .wl-evening-slip__rough, .wl-evening-slip__atc, [data-told]').length, 0, 'nothing is known, nothing is drawn');
});

test('risk 4: where only the wind is not known the line goes on and the band is open', () => {
  // Heights are known inside of the gap too, also less than a minute after its beginning.
  const flown = [...evening.flown, ...[125.5, 126.5, 133.5].map((at) => ({ at, height: 36000 }))].sort((a, b) => a.at - b.at), { place } = show({ ...along(130), flown, stream: HOLE }), xs = (d: string) => d.match(/-?[\d.]+/g)!.map(Number).filter((_, i) => i % 2 === 0), pieces = place.querySelector('.wl-wind-stream__band')!.getAttribute('d')!.split('M').slice(1).map(xs);
  const rail = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!), x = (minute: number) => rail[0] + (minute / 185) * (rail[2] - rail[0]), wind = HOLE.wind, gap = wind.findIndex((w) => w.kt === null);
  assert.equal(pieces.length, 2);
  const [from, to] = [wind[gap - 1].at, wind.slice(gap).find((w) => w.kt !== null)!.at];
  assert.ok(Math.abs(Math.max(...pieces[0]) - x(from)) < 1 && Math.abs(Math.min(...pieces[1]) - x(to)) < 1, `${Math.max(...pieces[0])} ${Math.min(...pieces[1])}, ${x(from)} ${x(to)}`);
});

/** Draws at a width, as a window has it. */
function at<T>(width: number, what: () => T): T {
  const { prototype } = window.Element, before = Object.getOwnPropertyDescriptor(prototype, 'clientWidth')!;
  Object.defineProperty(prototype, 'clientWidth', { configurable: true, get: () => width });
  try { return what(); } finally { Object.defineProperty(prototype, 'clientWidth', before); }
}
const cellsOf = (place: Element) => all(place, '.wl-evening-slip__cell').map((c) => { const at = (name: string) => Number(c.getAttribute(name)); return { part: c.getAttribute('data-part'), left: at('x') - 1, right: at('x') + at('width') + 1, open: c.hasAttribute('data-open') }; });
const placed = (place: Element, width = 1112) => (all(place, '.wl-evening-slip__band button') as HTMLButtonElement[]).map((b) => ({ part: b.value, look: b.dataset.look, ...(b.style.right ? { left: width - parseFloat(b.style.minWidth), right: width } : { left: parseFloat(b.style.left), right: parseFloat(b.style.left) + parseFloat(b.style.width) }) }));

test('risk 1: no words of two parts touch or leave the drawing, and those in a cell have room in it', () => {
  for (const [name, one] of Object.entries({ usual: slip(USUAL), hop: slip(HOP), stopped: stopped() })) for (const width of [320, 560, 1280]) {
    const { place } = at(width, () => show(one)), words = placed(place, width);
    // Without room the cells are bare and the words are a list.
    assert.deepEqual([words.length > 0, all(place, '.wl-evening-slip__parts button').length], width < 700 ? [false, name === 'stopped' ? 4 : 5] : [true, 0], `${name}, ${width}`);
    if (width === 1280) assert.deepEqual(words.map((w) => `${w.part} ${w.look}`), { usual: ['before cell', 'out under', 'air cell', 'in under', 'stand under'], hop: ['before cell', 'out cell', 'air cell', 'in under', 'stand under'], stopped: ['before cell', 'out under', 'air cell'] }[name], name);
  }
  // Every length of the parts, with the longest words they have.
  const texts = [['Dispatch to off blocks', '64 min as planned'], ['Taxi out', '12 min as planned'], ['Air time', '10:41 h as planned'], ['Taxi in', '12 min as planned'], ['On stand', '102 min early']] as const, long = texts.map(([a, b]) => Math.max(a.length, b.length) * 7.2);
  for (const width of [700, 1112, 1280]) for (const before of [1, 30, 90, 400]) for (const out of [1, 12, 60]) for (const air of [1, 40, 540]) for (const back of [1, 5, 90]) for (const missing of [null, 1, 2, 3]) {
    const minutes = [0, before, before + out, before + out + air, before + out + air + back].map((m, i) => (i === missing ? null : m)), end = minutes[4]!, x = (m: number) => 45 + (m / end) * (width - 51), of = `${width}, ${minutes}`;
    const cells = cellsIn(minutes, null, x), words = wordsOf(cells, minutes, texts, x, 45, width - 6), under = words.filter((w) => !w.inside).sort((a, b) => a.left - b.left);
    assert.equal(words.length, 5, of);
    for (const w of words) { const cell = cells.find((c) => c.part === w.part); assert.ok(w.inside ? w.left >= cell!.left && w.left + w.width <= cell!.right + 0.01 && w.width >= long[w.part] : w.left >= 0 && w.left + w.width <= width, `${of}: ${w.part}`); }
    under.forEach((w, i) => { const next = under[i + 1]; if (next) assert.ok(w.left + w.width + (width > 700 ? 8 : 3) <= next.left, `${of}: ${w.part} and ${next.part}`); });
  }
});

test('risk 2: a part too narrow for a finger has its words and its cell as one press, in the order of the evening', () => {
  const picked: string[] = [], { place } = at(1112, () => show(slip(USUAL), picked)), words = placed(place), cells = cellsOf(place);
  assert.ok(words.every((w) => w.right - w.left >= 48) && cells.find((c) => c.part === 'in')!.right - cells.find((c) => c.part === 'in')!.left < 30);
  assert.deepEqual(words.map((w) => w.part), ['before', 'out', 'air', 'in', 'stand']);
  const reach = place.querySelector<HTMLElement>('button[value="in"] .wl-evening-slip__reach')!, cell = cells.find((c) => c.part === 'in')!, from = words[3].left + parseFloat(reach.style.left);
  assert.ok(Math.abs(from - cell.left) < 0.1 && Math.abs(from + parseFloat(reach.style.width) - cell.right) < 0.1);
  click(reach);
  assert.deepEqual(picked, ['in']);
});

test('risk 3: a part without its end has an open cell as far as it was recorded, one that never came none', () => {
  const { place } = at(1112, () => show(stopped())), rail = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!), cells = cellsOf(place);
  assert.deepEqual(cells.map((c) => [c.part, c.open]), [['before', false], ['out', false], ['air', true]]);
  assert.ok(Math.abs(cells[2].right - rail[2]) < 0.2 && rail[2] < 900, 'the rail and the cell end together');
  const small = at(360, () => show(stopped())).place;
  assert.deepEqual(all(small, '.wl-evening-slip__parts button').map((b) => b.textContent).slice(2), ['Air time not known', 'Taxi in not known']);
  // Without its beginning, or with a later moment than its missing end, it has its words alone.
  const seen = (...lost: number[]) => { const { place } = at(1112, () => show({ moments: evening.moments.map((m, i) => (lost.includes(i) ? { ...m, flown: null } : m)) })); return [cellsOf(place).map((c) => `${c.part}${c.open ? ' open' : ''}`), placed(place).length]; };
  assert.deepEqual(seen(2), [['before', 'in'], 5]);
  assert.deepEqual(seen(2, 3), [['before'], 5]);
  assert.deepEqual(seen(0), [['out', 'air', 'in'], 5]);
});

test('risk 1: the words stay in the drawing where the plan begins or ends far from the flight, and no line from a cell runs along or over another one', () => {
  const texts = [['Dispatch to off blocks', '64 min as planned'], ['Taxi out', '12 min as planned'], ['Air time', '1:41 h as planned'], ['Taxi in', '12 min as planned'], ['On stand', '102 min early']] as const;
  let turned = 0;
  for (const width of [700, 760, 860, 1112]) for (const from of [0, -60, -200]) for (const later of [0, 60, 400]) for (const parts of [[30, 30, 30, 30], [70, 20, 30, 8], [1, 12, 40, 5], [90, 12, 540, 5]]) for (const lost of [null, 1, 2]) {
    const minutes = [0, 1, 2, 3, 4].map((n) => (n === lost ? null : parts.slice(0, n).reduce((a, b) => a + b, 0))), x = (m: number) => 45 + ((m - from) / (minutes[4]! + later - from)) * (width - 51), of = `${width}, ${from}, ${later}, ${minutes}`;
    const under = wordsOf(cellsIn(minutes, null, x), minutes, texts, x, 45, width - 6).filter((w) => !w.inside);
    under.forEach((w, i) => assert.ok(w.left >= -0.01 && w.left + w.width <= width - 5.99 && (!i || w.left - under[i - 1].left - under[i - 1].width > 3), `${of}: ${w.part} stands at ${w.left}`));
    const lines = under.flatMap((w) => { const n = w.tie?.match(/-?[\d.]+/g)?.map(Number); return n ? [{ w, x: n[0], down: n[2], to: n[3] ?? n[0] }] : []; });
    for (const a of lines) {
      assert.ok(a.to >= a.w.left - 0.01 && a.to <= a.w.left + a.w.width + 0.01, `${of}: the line of ${a.w.part} misses its words`);
      if (a.to === a.x) continue;
      turned++;
      const [left, right] = [Math.min(a.x, a.to), Math.max(a.x, a.to)];
      for (const b of lines) if (b !== a) assert.ok(Math.max(b.x, b.to) < left || Math.min(b.x, b.to) > right || (Math.abs(a.down - b.down) > 1.9 && (b.x < left || b.x > right || b.down < a.down)), `${of}: the lines of ${a.w.part} and ${b.w.part}`);
    }
  }
  assert.ok(turned > 100, `${turned}`);
});

test('the band is as high as its cells, and higher only with words under them', () => {
  const high = (one: object) => at(1112, () => show(one)).place.querySelector<HTMLElement>('.wl-evening-slip__band')!.style.height, long = { ...slip({ plan: [60, 60, 60, 60], flown: [60, 60, 60, 60] }) };
  assert.equal(high({ ...long, parts: { ...long.parts, stand: null } }), `${CELL}px`);
  assert.deepEqual([high(long), high(slip(USUAL))], [`${BAND}px`, `${BAND}px`]);
});

test('risk 2: the times are read before the parts and what is opened in them', () => {
  for (const width of [360, 1112]) {
    const { place } = at(width, () => show({ value: 'out', children: h('p', { className: 'opened' }) })), inOrder = all(place, 'table, .wl-evening-slip__part, .opened').map((e) => e.localName);
    assert.deepEqual(inOrder, ['table', 'button', 'button', 'button', 'button', 'button', 'p'], `${width}`);
  }
});

test('no dot of rough air that was told runs through a word, and the words of rough air stand all or not at all', () => {
  let most = 0, words = 0;
  for (const width of [280, 390, 656, 800, 1112]) for (let minute = 80; minute < 178; minute += 14) for (const [from, to] of [[84, 98], [100, 114], [118, 132], [116, 170], [140, 154], [160, 174], [100, 145]]) for (const met of [[104, 110], [150, 156]]) {
    const place = at(width, () => show({ ...along(130), mark: met[0] < 150 ? LATE_DOWN : undefined, stream: { ...AHEAD, told: { ...AHEAD.told!, from, to }, met: [{ from: met[0], to: met[1], text: 'rough air came, not told' }], most: { ...AHEAD.most!, at: minute } } }).place), of = `${width}, ${minute}, ${from}, ${met}`;
    const dots = place.querySelector('[data-told]')!.getAttribute('d')!.split('M').slice(1).map((d) => d.match(/-?[\d.]+/g)!.map(Number)), said = [...all(place, '[data-most]'), ...all(place, '[data-rough]')];
    for (const word of said) {
      const x = Number(word.getAttribute('x')), y = Number(word.getAttribute('y')), long = word.textContent!.length * 7, anchor = word.getAttribute('text-anchor'), left = anchor === 'end' ? x - long : anchor === 'middle' ? x - long / 2 : x;
      for (const way of dots) for (let i = 2; i < way.length; i += 2) for (let t = 0; t <= 1; t += 0.1) {
        const px = way[i - 2] + (way[i] - way[i - 2]) * t, py = way[i - 1] + (way[i + 1] - way[i - 1]) * t;
        assert.ok(px < left || px > left + long || py < y - 11 || py > y + 3, `${of}: "${word.textContent}"`);
      }
    }
    assert.ok([0, 2].includes(all(place, '[data-rough]').length), of);
    most += all(place, '[data-most]').length; words += all(place, '[data-rough]').length;
  }
  assert.ok(most > 300 && words > 40, `${most}, ${words}`);
  for (const width of [656, 800, 1112]) assert.equal(at(width, () => all(show({ ...along(103), mark: LATE_DOWN, stream: AHEAD }).place, '[data-rough]').length), 1, `${width}: there is room`);
});

test('risk 2: a finger that moves sideways moves the aircraft, one that moves up leaves it and the page scrolls', () => {
  const moved: number[] = [], { find } = show(along(100, moved)), control = find('[role="slider"]');
  control.getBoundingClientRect = () => ({ left: 0, width: 700, top: 0, height: 320 }) as DOMRect;
  const tell = (type: string, x: number, y: number) => act(() => { control.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: x, clientY: y, buttons: 1 }), { pointerType: 'touch' })); });
  tell('pointerdown', 300, 200); tell('pointermove', 304, 150); tell('pointermove', 330, 60); tell('pointercancel', 330, 60);
  // What the page has taken over moves nothing any more, and neither does the shake of a finger that rests.
  tell('pointermove', 400, 200);
  tell('pointerdown', 300, 200); tell('pointermove', 303, 200); tell('pointercancel', 303, 200);
  assert.deepEqual(moved, []);
  tell('pointerdown', 300, 200); tell('pointermove', 330, 204);
  assert.equal(moved.length, 1);
  tell('pointermove', 500, 120);
  assert.ok(moved.length === 2 && moved[1] > moved[0], 'once it is moved the finger may wander');
  tell('pointercancel', 500, 120);
  // A tap chooses where it is.
  tell('pointerdown', 200, 200); tell('click', 200, 200);
  assert.ok(moved.length === 3 && moved[2] < moved[0]);
});
