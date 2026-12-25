import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { all, at, focused, key, none, phone } from '../../testing/over.ts';

const HowMeasured = await part('data/HowMeasured');
Object.assign(globalThis, { MutationObserver: window.MutationObserver });
const props = { label: 'How scored', title: 'Landing score', measure: { source: 'Your recordings', age: '2 days', method: 'The <b>middle</b> of ten.', footer: 'Only your own flights.' }, words: { source: 'Source', age: 'Age', method: 'Method' }, close: 'Close', press: 'example' };
const open = (more = {}) => { const drawn = draw(h(HowMeasured, { ...props, ...more })), link = drawn.find<HTMLButtonElement>('button'); link.focus(); click(link); return { link, end: () => drawn.again(null) }; };
afterEach(() => phone(false));

test('the link opens a panel over the page with source, age, method and footer', () => {
  const { find, again } = draw(h(HowMeasured, props)), link = find('button');
  assert.deepEqual([link.textContent, link.getAttribute('aria-haspopup'), link.getAttribute('aria-expanded'), none('.wl-popover')], ['How scored', 'dialog', 'false', true]);
  click(link);
  const panel = at('.wl-popover');
  assert.deepEqual([link.getAttribute('aria-expanded'), panel.getAttribute('role'), document.getElementById(panel.getAttribute('aria-labelledby')!)!.textContent], ['true', 'dialog', 'Landing score']);
  assert.equal(panel.textContent, 'Landing scoreSourceYour recordingsAge2 daysMethodThe <b>middle</b> of ten.Only your own flights.');
  again(null);
});

test('Escape closes it and nothing behind it, and the focus goes back to the link', () => {
  const heard: string[] = [], hear = (e: Event) => { heard.push((e as KeyboardEvent).key); };
  window.document.addEventListener('keydown', hear);
  const { link, end } = open();
  assert.notEqual(focused(), link);
  key('Escape');
  assert.deepEqual([none('.wl-popover'), focused() === link, link.getAttribute('aria-expanded'), heard], [true, true, 'false', []]);
  key('Escape');
  assert.deepEqual(heard, ['Escape'], 'closed, the key is the page\'s again');
  window.document.removeEventListener('keydown', hear);
  end();
});

test('on a phone it is a sheet with its title once and a close button', () => {
  phone(true);
  const { link, end } = open();
  assert.deepEqual([none('.wl-popover'), at('.wl-bottom-sheet').textContent!.split('Landing score').length], [true, 2]);
  act(() => all('.wl-bottom-sheet button').find((b) => b.textContent === 'Close' || b.getAttribute('aria-label') === 'Close')!.click());
  assert.deepEqual([none('.wl-bottom-sheet'), focused() === link], [true, true]);
  end();
});

test('without an age there is no row for it', () => {
  const { end } = open({ measure: { ...props.measure, age: undefined } });
  assert.deepEqual(all('.wl-popover dt').map((t) => t.textContent), ['Source', 'Method']);
  end();
});
