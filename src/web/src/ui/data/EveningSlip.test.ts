import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { broken, EVENING_1, FAST, LATE_DOWN, LONG, SHORT, slip, unknown } from '../gallery/slip.ts';

const EveningSlip = await part('data/EveningSlip');
const evening = slip(EVENING_1);
const show = (more = {}, picked: string[] = []) => draw(h(EveningSlip, { ...evening, value: null, press: 'example', onPick: (id: string) => picked.push(id), ...more }));
const all = (place: Element, what: string) => [...place.querySelectorAll(what)];
const pressed = (place: Element) => all(place, '[aria-pressed="true"]').map((b) => b.getAttribute('value'));
const filled = (place: Element) => all(place, '.wl-evening-slip__chosen').map((b) => b.getAttribute('data-part'));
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
  // The filled part reaches from the plan's minutes down to the pilot's.
  const [left, , right, you] = numbers(place.querySelector('.wl-evening-slip__chosen')!), slipAt = numbers(all(place, '[data-slip]')[0]);
  assert.ok(left < right && right < you);
  assert.deepEqual([right, you], [slipAt[0], slipAt[2]]);
});

test('what stood out is marked, and no part is filled before a press; the mark stays after it', () => {
  const { place } = show({ mark: LATE_DOWN });
  assert.deepEqual([pressed(place), filled(place), say(place)], [[], [], evening.parts.before.say]);
  const stretch = numbers(place.querySelector(`${svg}[data-kind="stretch"]`)!), ends = numbers(all(place, `${svg}.wl-evening-slip__mark`)[1]);
  assert.ok(stretch[0] < stretch[2] && ends[0] === stretch[0] && ends[3] === stretch[2]);
  assert.ok(all(place, `${svg}text`).some((t) => t.textContent === '6 min late'));
  assert.deepEqual(signs(place), ['you', 'plan', 'what was different']);
  const after = show({ mark: LATE_DOWN, value: 'in' }).place;
  assert.deepEqual([pressed(after), filled(after), say(after), all(after, `${svg}[data-kind="stretch"]`).length], [['in'], ['in'], evening.parts.in.say, 1]);
  assert.equal(all(show({ mark: FAST }).place, `${svg}circle.wl-evening-slip__mark`).length, 1);
  // An early one runs the other way, and one on the plan's point is a circle.
  const early = numbers(show({ mark: { ...LATE_DOWN, plan: 165 } }).place.querySelector(`${svg}[data-kind="stretch"]`)!);
  assert.ok(early[0] > early[2]);
  assert.equal(all(show({ mark: { ...LATE_DOWN, plan: 159 } }).place, `${svg}circle.wl-evening-slip__mark`).length, 1);
});

test('a part that stood out is filled, else the one farthest from the plan, and neither is a mark on the way', () => {
  const air = show({ mark: { kind: 'part', part: 'air' } }).place, plain = show().place;
  assert.deepEqual([pressed(air), filled(air), say(air)], [['air'], ['air'], evening.parts.air.say]);
  assert.deepEqual([pressed(plain), filled(plain), say(plain)], [['before'], ['before'], evening.parts.before.say]);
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
  assert.deepEqual(filled(show({ value: 'stand' }).place), []);
});

test('risk 2: the drawing says every time in words, and what stood out', () => {
  const { place, find } = show({ mark: LATE_DOWN });
  assert.equal(find('[role="img"]').getAttribute('aria-label'), `${evening.label} 6 min late into the descent.`);
  assert.deepEqual(all(place, 'tbody tr').map((r) => [...r.children].map((c) => c.textContent)), evening.moments.map((m) => [m.name, m.planTime, m.time]));
});

test('risk 1: times that would touch are left out, take-off first and then off blocks, never the first or the last', () => {
  assert.deepEqual(times(show().place), ['0', '1', '4'], 'drawn 700 px wide');
  assert.deepEqual(times(show(slip(LONG)).place), ['0', '4']);
  assert.deepEqual(times(show(slip({ plan: [70, 60, 90, 5], flown: [70, 60, 90, 5] })).place), ['0', '1', '2', '4']);
  // Take-off alone would have room here, and goes all the same: it is the first to go.
  assert.deepEqual(times(show(slip({ plan: [5, 90, 60, 5], flown: [5, 90, 60, 5] })).place), ['0', '4']);
  const short = times(show(slip(SHORT)).place);
  assert.ok(short.includes('0') && short.includes('4'));
});

test('a part that can\'t be told breaks the line, is never filled and says so; without the sum there is no press for it', () => {
  const { place } = show({ ...broken(), value: 'out' });
  assert.deepEqual([rail(place, 'flown'), rail(place, 'plan'), all(place, `${svg}[data-slip]`).length], [1, 1, 3]);
  const start = numbers(place.querySelector(`${svg}.wl-evening-slip__flown[data-rail]`)!)[0], dots = all(place, `${svg}.wl-chart__dot`).map((d) => Number(d.getAttribute('cx')));
  assert.ok(start === dots[1] && dots.length === 4, 'the line begins again at take-off');
  assert.deepEqual([pressed(place), filled(place), say(place)], [['out'], [], 'Off blocks was not recorded.']);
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
  // The plan begins at its off blocks: Dispatch has no point on it, and the filled part comes down from there.
  assert.equal(all(place, `${svg}.wl-evening-slip__at`).length, 4);
  assert.equal(place.querySelector('.wl-chart__said')!.textContent, evening.early);
  assert.equal(show().place.querySelector('.wl-chart__said'), null, 'said only where the point is left out');
  const shape = numbers(place.querySelector('.wl-evening-slip__chosen')!);
  assert.deepEqual([shape[0], shape[2], shape[5]], [from, from, you[0]]);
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
