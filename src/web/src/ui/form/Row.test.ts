import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Row = await part('form/Row'), Switch = await part('form/Switch'), Choice = await part('form/Choice'), Slider = await part('form/Slider'), TextField = await part('form/TextField');
const none = () => {};

test('the control has the row\'s label and the sentences under it', () => {
  const controls = [
    h(Switch, { on: true, press: 'a', onPress: none }), h(Choice, { options: [{ id: '1', text: 'Full' }, { id: '2', text: 'Less' }], value: '1', press: 'a', onPick: none }),
    h(Slider, { value: 5, min: 0, max: 9, press: 'a', onMove: none, onSet: none }), h(TextField, { press: 'a' }),
  ];
  for (const [at, control] of controls.entries()) {
    const { find } = draw(h('ul', null, h(Row, { label: 'Movement', note: 'A note.', consequence: 'What it brings.', says: 'Not saved.' }, control)));
    const named = find('[role="switch"], [role="radiogroup"], input'), text = (attribute: string) => named.getAttribute(attribute)!.split(' ').map((id) => find(`[id="${id}"]`).textContent);
    assert.deepEqual([text('aria-labelledby'), text('aria-describedby')], [['Movement'], ['A note.', 'What it brings.', 'Not saved.']], String(at));
    assert.equal(named.hasAttribute('aria-label'), false);
  }
});

test('sign, state and version stand in their places; without a note nothing is described', () => {
  const { find, place, again } = draw(h('ul', null, h(Row, { label: 'Charts', sign: h('svg'), state: 'Not found', tone: 'caution', version: 'plugin 1.0.0' })));
  assert.equal(find('li').className, 'wl-row wl-row--sign');
  assert.deepEqual([...find('li').children].map((c) => c.tagName.toLowerCase()), ['svg', 'span', 'span']);
  assert.deepEqual([find('.wl-row__state').textContent, find('.wl-row__state').dataset.tone, find('.wl-row__version').textContent], ['Not found', 'caution', 'plugin 1.0.0']);
  // Without a version its column stays, so every switch stands in one line.
  again(h('ul', null, h(Row, { label: 'Charts', sign: h('svg') }, h(Switch, { on: true, press: 'a', onPress: none }))));
  assert.deepEqual([find('li').children.length, find('.wl-row__version').textContent], [4, '']);
  again(h('ul', null, h(Row, { label: 'Charts', wide: true }, h(Switch, { on: true, press: 'a', onPress: none }))));
  assert.equal(find('li').className, 'wl-row wl-row--stack');
  assert.equal(find('button').hasAttribute('aria-describedby'), false);
  assert.equal(place.querySelector('.wl-row__state'), null);
});

test('what became of a change is said when it comes: its place is there before', () => {
  const at = (says?: string) => h('ul', null, h(Row, { label: 'Charts', says }));
  const { find, again } = draw(at());
  const status = find('[role="status"]');
  assert.equal(status.textContent, '');
  again(at('Not saved.'));
  assert.equal(find('[role="status"]'), status);
  assert.equal(status.textContent, 'Not saved.');
});

test('an unbroken word goes on in the next line and does not push the control out', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/row.css', import.meta.url), 'utf8');
  assert.match(css, /\.wl-row__text \{ min-width: 0;[^}]*overflow-wrap: break-word/);
  assert.match(css, /\.wl-row__state \{[^}]*max-width: 100%/);
  assert.equal(draw(h('ul', null, h(Row, { label: 'Charts' }))).find('.wl-row__name').parentElement!.className, 'wl-row__text');
});
