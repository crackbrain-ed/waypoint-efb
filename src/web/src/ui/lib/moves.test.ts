import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { LATE, type Ladder } from '../line/lineClock.ts';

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
const marks = (place: Element) => [...place.querySelectorAll('.wl-conditions, .wl-wind-arrow')].map((e) => `${e.getAttribute('data-move')} ${e.getAttribute('data-held')}`);

test('D3.10: the weather moves while the window is shown and in front, and is held where it is behind another', () => {
  const { place } = draw(h(Sky));
  assert.deepEqual(marks(place), ['on null', 'on null']);
  for (const now of [{ focused: false }, { focused: true, shown: false }]) {
    to(now);
    assert.deepEqual(marks(place), ['on true', 'on true'], JSON.stringify(now));
  }
  to({ shown: true });
  assert.deepEqual(marks(place), ['on null', 'on null']);
});

test('weather that came while the window was behind is the whole still picture, not the first moment of a movement', () => {
  const { place, again } = draw(h(Sky));
  to({ focused: false });
  again(h(Sky, { rain: { precip: { kind: 'snow', strength: 'plain' } } }));
  assert.deepEqual(marks(place), ['null null', 'on true']);
  const other = draw(h(Sky));
  assert.deepEqual(marks(other.place), ['null null', 'null null']);
});

test('in still mode it never moves, and the first step of the ladder holds it', () => {
  assert.deepEqual(marks(draw(h(Sky, { still: true })).place), ['null null', 'null null']);
  const { place } = draw(h(Sky));
  late();
  assert.deepEqual([ladder.step(), marks(place)], [1, ['on true', 'on true']]);
});
