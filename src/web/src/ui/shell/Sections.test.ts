import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const Sections = await part('shell/Sections'), RowGroup = await part('form/RowGroup'), Row = await part('form/Row');
const one = (id: string, name: string) => ({ id, name, icon: 'app', rows: h(RowGroup, { title: name }, h(Row, { label: `${name} row` })) });
const page = (props: object = {}) => h(Sections, { groups: [[one('look', 'Look'), one('window', 'Window')], [one('plugins', 'Plugins')]], value: 'look', open: false, onPick: () => {}, press: 'set.section', label: 'Sections', back: { name: 'Back to the list', press: 'set.sections', onPress: () => {} }, ...props });
const { document } = window;
const css = readFileSync(new URL('../../../../../design-system/line/components/sections.css', import.meta.url), 'utf8');
const shown = (place: Element) => [...place.querySelectorAll('.wl-sections__one:not([hidden])')];

test('the list is one navigation in groups, and one section is shown under its name', () => {
  const { place, find, again } = draw(page());
  assert.equal(find('nav').getAttribute('aria-label'), 'Sections');
  assert.deepEqual([...place.querySelectorAll('.wl-sections__group')].map((g) => [...g.querySelectorAll('button')].map((b) => [b.textContent, b.dataset.press, !!b.querySelector('svg')])), [[['Look', 'set.section', true], ['Window', 'set.section', true]], [['Plugins', 'set.section', true]]]);
  const here = () => [...place.querySelectorAll('[aria-current="true"]')].map((b) => b.textContent);
  assert.deepEqual([here(), shown(place).map((s) => s.querySelector('h2')!.textContent)], [['Look'], ['Look']]);
  // The name stands once: the group has no word of its own there.
  assert.equal(shown(place)[0].querySelectorAll('h2').length, 1);
  assert.equal(document.getElementById(shown(place)[0].getAttribute('aria-labelledby')!)!.textContent, 'Look');
  again(page({ value: 'plugins', over: h('p', { className: 'over' }, 'Said of all') }));
  assert.deepEqual([here(), shown(place).map((s) => s.querySelector('h2')!.textContent), place.querySelectorAll('.over').length, !!shown(place)[0].querySelector('.over')], [['Plugins'], ['Plugins'], 1, true]);
});

test('a press gives the id and puts the focus on the name; the way back puts it on the entry', () => {
  const picked: string[] = [];
  let value = 'look', open = false;
  const props = () => ({ value, open, onPick: (id: string) => { picked.push(id); value = id; open = true; again(page(props())); }, back: { name: 'Back to the list', press: 'set.sections', onPress: () => { open = false; again(page(props())); } } });
  const { place, find, again } = draw(page(props()));
  click([...place.querySelectorAll<HTMLElement>('.wl-sections__entry')][2]);
  assert.deepEqual([picked, document.activeElement!.textContent, document.activeElement!.tagName, find('.wl-sections').hasAttribute('data-open')], [['plugins'], 'Plugins', 'H2', true]);
  const back = shown(place)[0].querySelector<HTMLElement>('.wl-sections__back')!;
  assert.deepEqual([back.getAttribute('aria-label'), back.dataset.press], ['Back to the list', 'set.sections']);
  click(back);
  assert.deepEqual([(document.activeElement as HTMLButtonElement).value, find('.wl-sections').hasAttribute('data-open')], ['plugins', false]);
});

test('the arrows go along the list and choose nothing; Tab reaches every entry', () => {
  const picked: string[] = [], { place } = draw(page({ onPick: (id: string) => picked.push(id) })), entries = [...place.querySelectorAll<HTMLButtonElement>('.wl-sections__entry')];
  const key = (name: string) => act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
  entries[0].focus();
  const went = ['ArrowDown', 'ArrowDown', 'ArrowDown', 'End', 'Home', 'ArrowUp'].map((name) => { key(name); return (document.activeElement as HTMLButtonElement).value; });
  assert.deepEqual(went, ['window', 'plugins', 'look', 'plugins', 'look', 'plugins']);
  assert.deepEqual([picked, entries.filter((e) => e.tabIndex !== 0).length], [[], 0]);
});

test('where the two have no room beside each other the list alone marks nothing', () => {
  const was = window.matchMedia;
  window.matchMedia = ((asks: string) => ({ matches: asks === '(max-width: 700px)', addEventListener() {}, removeEventListener() {} })) as unknown as typeof window.matchMedia;
  try { assert.equal(draw(page()).place.querySelectorAll('[aria-current]').length, 0); } finally { window.matchMedia = was; }
  assert.match(css, /@media \(max-width: 700px\)/, 'the same width in the style');
});

test('the entry shown has a ground, a stroke and bold words, and only the rows scroll', () => {
  assert.match(css, /__entry\[aria-current="true"\] \{[^}]*background: [^}]*--wl-type-control-strong/);
  assert.match(css, /__entry\[aria-current="true"\]::before \{[^}]*width: var\(--wl-size-line\)[^}]*background: currentColor/);
  assert.match(css, /__rows \{[^}]*overflow-y: auto/);
  assert.doesNotMatch(css, /sticky/);
});
