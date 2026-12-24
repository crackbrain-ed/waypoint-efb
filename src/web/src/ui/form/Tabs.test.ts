import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const Tabs = await part('form/Tabs');
const tabs = ['Insights', 'Flights', 'You'].map((text) => ({ id: text.toLowerCase(), text }));
const words = { tabs, value: 'insights', label: 'Logbook', panel: 'part', press: 'log.tab', onPick: () => {} };
const all = (place: Element) => [...place.querySelectorAll<HTMLButtonElement>('[role="tab"]')];
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });

test('the open one is marked and reached by Tab; the arrows move, a press opens', () => {
  const told: string[] = [], { find, place } = draw(h(Tabs, { ...words, onPick: (id: string) => told.push(id) }));
  assert.equal(find('[role="tablist"]').getAttribute('aria-label'), 'Logbook');
  assert.deepEqual(all(place).map((t) => [t.textContent, t.getAttribute('aria-selected'), t.tabIndex, t.dataset.press]), [['Insights', 'true', 0, 'log.tab'], ['Flights', 'false', -1, 'log.tab'], ['You', 'false', -1, 'log.tab']]);
  all(place)[0].focus();
  key(all(place)[0], 'ArrowRight');
  assert.equal(place.ownerDocument.activeElement, all(place)[1]);
  assert.deepEqual(told, []);
  click(all(place)[1]);
  click(all(place)[0]);
  assert.deepEqual(told, ['flights']);
});

test('the open one is brought into view by the row alone', () => {
  const { find, place, again } = draw(h(Tabs, words));
  const row = find('[role="tablist"]'), at = (left: number, right: number) => () => ({ left, right }) as DOMRect;
  row.getBoundingClientRect = at(18, 372);
  all(place)[2].getBoundingClientRect = at(400, 480);
  again(h(Tabs, { ...words, value: 'you' }));
  assert.equal(row.scrollLeft, 108);
  all(place)[0].getBoundingClientRect = at(-90, -20);
  again(h(Tabs, words));
  assert.equal(row.scrollLeft, 0);
});

test('each tab says which part of the page it changes, and has the id that part is named by', () => {
  const { place } = draw(h(Tabs, words));
  assert.deepEqual(all(place).map((t) => [t.getAttribute('aria-controls'), t.id]), [['part', 'part-insights'], ['part', 'part-flights'], ['part', 'part-you']]);
});
