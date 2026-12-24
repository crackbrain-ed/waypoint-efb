import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const HowMeasured = await part('data/HowMeasured');
const props = { label: 'How scored', title: 'Landing score', measure: { source: 'Your recordings', age: '2 days', method: 'The <b>middle</b> of ten.', footer: 'Only your own flights.' }, words: { source: 'Source', age: 'Age', method: 'Method' }, press: 'example' };

test('the link opens source, age, method and footer, and closes them again', () => {
  const { find } = draw(h(HowMeasured, props)), link = find('button'), sheet = find('[role="region"]');
  assert.deepEqual([link.textContent, link.getAttribute('aria-expanded'), link.getAttribute('aria-controls'), sheet.hidden], ['How scored', 'false', sheet.id, true]);
  click(link);
  assert.deepEqual([link.getAttribute('aria-expanded'), sheet.hidden, sheet.getAttribute('aria-label')], ['true', false, 'Landing score']);
  assert.equal(sheet.textContent, 'Landing scoreSourceYour recordingsAge2 daysMethodThe <b>middle</b> of ten.Only your own flights.');
  click(link);
  assert.equal(sheet.hidden, true);
});

test('Escape closes it and nothing behind it, and the focus is on the link', () => {
  const heard: string[] = [], { find } = draw(h('div', { onKeyDown: (e: KeyboardEvent) => heard.push(e.key) }, h(HowMeasured, props))), link = find('button');
  const escape = () => act(() => { find('[role="region"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  click(link);
  escape();
  assert.deepEqual([find('[role="region"]').hidden, window.document.activeElement === link, heard], [true, true, []]);
  escape();
  assert.deepEqual(heard, ['Escape']);
});

test('without an age there is no row for it', () => {
  assert.deepEqual([...draw(h(HowMeasured, { ...props, measure: { ...props.measure, age: undefined } })).place.querySelectorAll('dt')].map((t) => t.textContent), ['Source', 'Method']);
});
