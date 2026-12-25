import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';
import { at, focused, key } from '../../testing/over.ts';

const Menu = await part('overlay/Menu'), Popover = await part('overlay/Popover');
const items = (told: string[]) => [
  { icon: 'route', text: 'Values now', press: 'values', onPress: () => { told.push('values'); } },
  { icon: 'coffee', text: 'Step away', press: 'away', note: 'Available in cruise', disabled: true, onPress: () => { told.push('away'); } },
  { icon: 'globe', text: 'Radar', press: 'radar', outside: 'opens another window', href: 'https://example.test/radar' },
];

test('its items by the keyboard: arrows go round, Home and End, a letter; the panel puts the focus on the first', () => {
  const { again } = draw(h(Popover, { anchor: { current: null }, open: true, onClose: () => {}, title: 'More', close: 'Close' }, h(Menu, { label: 'More', items: items([]), onClose: () => {} })));
  assert.deepEqual([at('.wl-menu').getAttribute('role'), at('.wl-menu').getAttribute('aria-label')], ['menu', 'More']);
  const on = () => focused().dataset.press;
  assert.equal(on(), 'values');
  for (const [name, to] of [['ArrowDown', 'away'], ['ArrowDown', 'radar'], ['ArrowDown', 'values'], ['ArrowUp', 'radar'], ['Home', 'values'], ['End', 'radar'], ['s', 'away']]) {
    key(name);
    assert.equal(on(), to, name);
  }
  again(null);
});

test('a press closes the menu before it does its work, by Enter too; one that is not available stays and does nothing', () => {
  const told: string[] = [], { find, again } = draw(h(Menu, { label: 'More', items: items(told), onClose: () => { told.push('closed'); } }));
  find('[data-press="values"]').focus();
  key('Enter');
  assert.deepEqual(told, ['closed', 'values']);
  const off = find('[data-press="away"]');
  assert.deepEqual([off.getAttribute('aria-disabled'), off.textContent], ['true', 'Step awayAvailable in cruise']);
  click(off);
  assert.equal(told.length, 2);
  again(null);
});

test('one that leaves wayPoint has the sign with its words, and leads to an address of the web only', () => {
  const { find, place, again } = draw(h(Menu, { label: 'More', items: items([]), onClose: () => {} })), link = find<HTMLAnchorElement>('a[role="menuitem"]');
  assert.deepEqual([link.href, link.target, link.rel], ['https://example.test/radar', '_blank', 'noreferrer']);
  assert.equal(link.querySelector('svg[role="img"]')!.getAttribute('aria-label'), 'opens another window');
  for (const href of ['javascript:alert(1)', '/api/x', 'http://example.test']) {
    again(h(Menu, { label: 'More', items: [{ ...items([])[2], href }], onClose: () => {} }));
    assert.equal(place.querySelector('a'), null, href);
  }
  again(h(Menu, { label: 'More', items: [{ ...items([])[0], text: '<img src=x>' }], onClose: () => {} }));
  assert.equal(place.querySelector('img'), null);
  again(null);
});
