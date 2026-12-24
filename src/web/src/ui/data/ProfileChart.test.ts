import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { distance, flight, read } from '../gallery/recorded.ts';
import { xOf } from '../lib/profile.ts';

const ProfileChart = await part('data/ProfileChart');
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
function drawn(props: object = flight) {
  let value: number | null = null;
  const at = () => h(ProfileChart, { ...props, reading: { value: read(value), onRead: (to: number | null) => { value = to; again(at()); }, step: 5, press: 'profile.read' } });
  const { place, find, again } = draw(at());
  return { place, find, value: () => value };
}

test('risk 2: the arrow keys move the reading along the flight, and it is announced', () => {
  const { find, value } = drawn(), chart = find('[role="slider"]'), said = () => [value(), chart.getAttribute('aria-valuetext'), find('[role="status"]').textContent];
  assert.equal(chart.tabIndex, 0);
  key(chart, 'ArrowRight');
  assert.deepEqual(said(), [3, '10:03Z', '10:03Z 0 ft']);
  key(chart, 'ArrowRight');
  key(chart, 'ArrowRight');
  assert.equal(value(), 13);
  key(chart, 'End');
  key(chart, 'ArrowRight');
  assert.deepEqual(said(), [91, '11:31Z', '11:31Z 0 ft']);
  key(chart, 'Home');
  assert.equal(value(), 3);
});

test('the finger and the mouse read; a press keeps the reading when the mouse goes', () => {
  const { find, value } = drawn(), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 0, width: 1000 }) as DOMRect;
  const send = (type: string, minute: number) => act(() => { chart.dispatchEvent(new window.MouseEvent(type, { bubbles: true, clientX: xOf(minute, flight.scale) * 10 })); });
  send('pointermove', 50);
  assert.equal(Math.round(value()!), 50);
  send('pointerout', 50);
  assert.equal(value(), null);
  send('click', 60);
  send('pointerout', 60);
  assert.equal(Math.round(value()!), 60);
});

test('risk 3: over a gap nothing is drawn as flown, and nothing is read', () => {
  const { place, find } = drawn(), chart = find('[role="slider"]');
  assert.deepEqual([place.querySelectorAll('.wl-profile-chart__flown').length, place.querySelectorAll('.wl-profile-chart__gap').length], [2, 1]);
  for (let i = 0; i < 9; i++) key(chart, 'ArrowRight');
  assert.equal(find('[role="status"]').textContent, '10:43Z Not recorded');
  assert.match(find('.wl-said').textContent!, /Not recorded 10:38Z to 10:46Z/);
});

test('every mark is told: where it has its room in the chart, else under it', () => {
  const { place } = drawn(), text = place.textContent!;
  for (const m of flight.marks) assert.ok(text.includes(m.text) && text.includes(m.words), m.text);
  assert.equal(place.querySelectorAll('[data-state="plan"]').length, 4);
});

test('without a recording there is nothing to read: a picture with its name, and the word for it', () => {
  const { place, find } = drawn({ ...flight, flown: [], plan: [], marks: [], gaps: [] });
  assert.equal(place.querySelector('[role="slider"]'), null);
  assert.equal(find('[role="img"]').getAttribute('aria-label'), flight.label);
  assert.match(find('svg').textContent!, /No track was recorded/);
});

test('over the distance the plan, the real flight and your own are three lines', () => {
  const { place } = drawn(distance);
  assert.deepEqual(['flown', 'plan', 'real'].map((k) => place.querySelectorAll(`.wl-profile-chart__${k}`).length), [1, 1, 1]);
});
