import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { LATE, type Ladder } from '../line/lineClock.ts';
import { useMoves } from './moves.ts';

const useWeather = await part('lib/moves.ts', 'useWeather') as unknown as (still: boolean) => boolean;
const Conditions = await part('weather/Conditions'), WindArrow = await part('line/WindArrow');
const ladder = await part('line/lineClock.ts', 'ladder') as unknown as Ladder;
const is = { shown: true, focused: true }, { document } = window;
Object.defineProperty(document, 'hidden', { get: () => !is.shown });
Object.defineProperty(document, 'hasFocus', { value: () => is.focused });
Object.assign(globalThis, { window, document });
const to = (now: Partial<typeof is>) => act(() => { Object.assign(is, now); document.dispatchEvent(new window.Event('visibilitychange')); window.dispatchEvent(new window.Event(is.focused ? 'focus' : 'blur')); });
const late = () => act(() => { for (let t = 0; t <= 5000; t += 1000) ladder.took(LATE * 2, t); });
afterEach(() => { act(() => { Object.assign(is, { shown: true, focused: true }); ladder.reset(); }); });

const RAIN = { precip: { kind: 'rain', strength: 'plain' } };
const Sky = ({ still = false, rain = RAIN }: { still?: boolean; rain?: object }) => { const move = useWeather(still); return h('div', null, h(Conditions, { ...rain, move }), h('svg', null, h(WindArrow, { toDeg: 90, kt: 20, sky: { x: 0, y: 0, nth: 0 }, move }))); };
const marks = (place: Element) => [...place.querySelectorAll('.wl-conditions, .wl-wind-arrow')].map((e) => `${e.getAttribute('data-move')}`);

test('D3.10: the weather moves while the window is shown and in front, and stands whole behind another', () => {
  const { place } = draw(h(Sky));
  assert.deepEqual(marks(place), ['on', 'on']);
  for (const now of [{ focused: false }, { focused: true, shown: false }]) {
    to(now);
    assert.deepEqual(marks(place), ['null', 'null'], JSON.stringify(now));
  }
  to({ shown: true });
  assert.deepEqual(marks(place), ['on', 'on']);
});

test('in the sim\'s tablet nothing moves, whatever is shown', () => {
  const world = globalThis as { __TABLET__?: boolean }, One = () => h('p', null, `${useMoves({ current: null })}`);
  assert.equal(draw(h(One)).place.textContent, 'true');
  world.__TABLET__ = true;
  try { assert.equal(draw(h(One)).place.textContent, 'false'); } finally { world.__TABLET__ = false; }
});

test('in still mode it never moves, and the first step of the ladder makes it stand', () => {
  assert.deepEqual(marks(draw(h(Sky, { still: true })).place), ['null', 'null']);
  const { place } = draw(h(Sky));
  late();
  assert.deepEqual([ladder.step(), marks(place)], [1, ['null', 'null']]);
});
