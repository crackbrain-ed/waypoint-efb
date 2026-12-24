import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';

const Slider = await part('form/Slider');
const words = { label: 'Boxes and lists, solid', min: 70, max: 100, step: 5, unit: '%', press: 'set.solid' };
const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;

/** A slider in a page that gives the value back while it moves. */
function slider() {
  const told: string[] = [];
  let value = 80;
  const at = () => h(Slider, { ...words, value, onMove: (v: number) => { told.push(`move ${v}`); value = v; again(at()); }, onSet: (v: number) => told.push(`set ${v}`) });
  const { find, again } = draw(at()), one = find<HTMLInputElement>('input');
  const fire = (event: Event) => act(() => { one.dispatchEvent(event); });
  return {
    told, one, find,
    move: (v: number) => { set.call(one, String(v)); fire(new window.Event('input', { bubbles: true })); },
    change: () => fire(new window.Event('change', { bubbles: true })),
    key: (type: string) => fire(new window.KeyboardEvent(type, { key: 'ArrowRight', bubbles: true })),
    pointer: (type: string) => fire(new window.Event(type, { bubbles: true })),
    leave: () => { act(() => one.focus()); act(() => one.blur()); },
  };
}

test('the browser\'s own range, with its ends, its step, its name and the value in words beside it', () => {
  const { one, find } = slider();
  assert.deepEqual(['type', 'min', 'max', 'step', 'aria-label', 'aria-valuetext', 'data-press'].map((a) => one.getAttribute(a)), ['range', '70', '100', '5', 'Boxes and lists, solid', '80 %', 'set.solid']);
  assert.equal(find('.wl-slider__value').textContent, '80 %');
});

test('it tells each value while it moves and one when it is let go', () => {
  const { told, one, find, move, change } = slider();
  [85, 90, 95].forEach(move);
  assert.deepEqual([find('.wl-slider__value').textContent, one.getAttribute('aria-valuetext')], ['95 %', '95 %']);
  assert.deepEqual(told, ['move 85', 'move 90', 'move 95']);
  change();
  change();
  assert.deepEqual(told.slice(3), ['set 95']);
});

test('a key that is held sets once, when it comes up; leaving the slider sets what is still open', () => {
  const { told, move, change, key, leave } = slider();
  for (const v of [85, 90, 95]) { key('keydown'); move(v); change(); }
  assert.ok(!told.some((t) => t.startsWith('set')));
  key('keyup');
  assert.deepEqual(told.slice(3), ['set 95']);
  key('keydown');
  move(100);
  leave();
  key('keyup');
  assert.deepEqual(told.slice(4), ['move 100', 'set 100']);
});

test('busy shows the ring and lets it move on; disabled is the browser\'s', () => {
  const { find, place, again } = draw(h(Slider, { ...words, value: 80, busy: true, onMove: () => {}, onSet: () => {} }));
  assert.ok(place.querySelector('.wl-working-ring'));
  assert.equal(find<HTMLInputElement>('input').disabled, false);
  again(h(Slider, { ...words, value: 80, disabled: true, onMove: () => {}, onSet: () => {} }));
  assert.equal(find<HTMLInputElement>('input').disabled, true);
});

test('risk 3: the slider is 44 px high to press', () => {
  assert.match(readFileSync(new URL('../../../../../design-system/line/components/slider.css', import.meta.url), 'utf8'), /\.wl-slider__range \{[^}]*height: var\(--wl-size-hit\)/);
});

test('a touch that is cut off sets where it stands, and one that ends sets once', () => {
  for (const end of ['pointercancel', 'pointerup']) {
    const { told, move, change, pointer } = slider();
    [85, 95].forEach(move);
    pointer(end);
    assert.deepEqual(told.slice(2), ['set 95'], end);
    pointer('pointerup');
    change();
    assert.equal(told.length, 3, end);
  }
});
