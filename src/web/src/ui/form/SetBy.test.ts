import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const SetBy = await part('form/SetBy');
const words = { by: 'Set by Example Air:', facts: [{ value: '142 passengers', wire: 'pax' }, { value: 'FL250' }, { word: 'alternate', value: 'XEXC' }], events: '3 events', press: 'fly.events', onEvents: () => {} };

test('the facts in one line, then the link to the events', () => {
  let told = 0;
  const { find } = draw(h(SetBy, { ...words, onEvents: () => { told++; } }));
  assert.equal(find('p').textContent, 'Set by Example Air: 142 passengers, FL250, alternate XEXC');
  assert.equal(find('[data-v="pax"]').textContent, '142 passengers');
  click(find('button'));
  assert.deepEqual([told, find('button').textContent, find('button').dataset.press], [1, '3 events', 'fly.events']);
});

test('without events there is no link', () => {
  const { place } = draw(h(SetBy, { by: words.by, facts: words.facts }));
  assert.equal(place.querySelectorAll('button').length, 0);
});

test('risk 6: nothing but the link can be pressed, and markup from the airline is only text', () => {
  const text = '<img src=x onerror=alert(1)>', { find, place, again } = draw(h(SetBy, { ...words, by: text, facts: [{ word: text, value: text }] }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(find('p').textContent, `${text} ${text} ${text}`);
  const controls = () => [...place.querySelectorAll('a, button, input, select, textarea, [role], [tabindex], [contenteditable]')].map((c) => c.textContent);
  assert.deepEqual(controls(), ['3 events']);
  again(h(SetBy, { ...words, facts: [] }));
  assert.deepEqual([place.querySelector('p'), controls()], [null, ['3 events']]);
});
