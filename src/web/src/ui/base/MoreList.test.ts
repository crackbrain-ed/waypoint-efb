import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const MoreList = await part('base/MoreList');

test('its title names it, each row is a name with its words and its id', () => {
  const { place, find } = draw(h(MoreList, { title: 'Fuel', rows: [{ wire: 'more.fuel.landing', label: 'Landing fuel', text: '3,180 kg', tag: 'plan' }, { wire: 'more.source', label: 'Read from', text: 'the sim, 4 s ago' }] }));
  assert.equal(find(`[id="${find('.wl-more-list').getAttribute('aria-labelledby')}"]`).textContent, 'Fuel');
  assert.deepEqual([...place.querySelectorAll('dt')].map((n) => n.textContent), ['Landing fuel', 'Read from']);
  assert.deepEqual([...place.querySelectorAll('dd')].map((d) => [d.dataset.v, d.textContent]), [['more.fuel.landing', '3,180 kg plan'], ['more.source', 'the sim, 4 s ago']]);
  assert.equal(place.querySelector('.wl-more-list__actions'), null);
});

test('a heading names the rows after it, and its text stands there once', () => {
  const { place } = draw(h(MoreList, { rows: [{ label: 'Wind here', text: '250° 8 kt' }, { head: true, label: 'From the plan', text: 'Example, read 10:00Z' }, { label: 'Air time', text: '35 min' }, { label: 'Alternate', text: 'XEXC' }, { head: true, label: 'About this time' }, { label: 'How it is measured', text: 'A plan time.' }] }));
  const parts = [...place.querySelectorAll('[role="group"]')].map((g) => [place.querySelector(`[id="${g.getAttribute('aria-labelledby')}"]`)!.textContent, [...g.querySelectorAll('dt')].map((n) => n.textContent)]);
  assert.deepEqual(parts, [['From the plan', ['Air time', 'Alternate']], ['About this time', ['How it is measured']]]);
  assert.deepEqual([...place.querySelectorAll('h3')].map((n) => n.nextElementSibling?.textContent), ['Example, read 10:00Z', undefined]);
  assert.ok(!place.querySelector('dt')!.closest('[role="group"]'), 'what stands before it is not under it');
});

test('all steps of an action stand in it, however many', () => {
  const { place } = draw(h(MoreList, { title: 'Plan', rows: Array.from({ length: 30 }, (_, i) => ({ label: `Step ${i + 1}`, ...(i < 3 && { text: 'done' }) })) }));
  assert.equal(place.querySelectorAll('.wl-more-list__row').length, 30);
});

test('risk 3: markup in a row is only text', () => {
  const words = '<img src="x" onerror="alert(1)">';
  const { place } = draw(h(MoreList, { title: words, rows: [{ label: words, text: words, tag: words }] }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(place.textContent!.split(words).length, 5);
});

test('a long text stands under its label, a short one beside it', () => {
  const { place } = draw(h(MoreList, { rows: [{ label: 'Autopilot', text: 'On' }, { label: 'How it is read', text: 'The switch in the sim. Off is said only once it was on.' }] }));
  assert.deepEqual([...place.querySelectorAll<HTMLElement>('.wl-more-list__row')].map((r) => r.dataset.long), [undefined, 'true']);
});

test('its presses are in a part that stays in sight, after every row', () => {
  const { find } = draw(h(MoreList, { rows: [{ label: 'Alternate', text: 'XEXC' }], actions: h('button', null, 'Read it again') }));
  assert.ok(find('.wl-more-list--acts'));
  assert.ok(find('.wl-more-list').lastElementChild === find('.wl-more-list__actions'));
});
