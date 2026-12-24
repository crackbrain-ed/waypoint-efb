import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const NavRail = await part('shell/NavRail');
const places = [{ id: 'fly', name: 'Fly', icon: 'flight' }, { id: 'flows', name: 'Flows', icon: 'flows' }];
const rail = (props: object) => h(NavRail, { places, value: 'fly', onPick: () => {}, press: 'nav.place', label: 'Places', mark: 'wayPoint', ...props });

test('each place is a button with its sign and its word, and a press gives its id', () => {
  const picked: string[] = [], { place, find } = draw(rail({ onPick: (id: string) => picked.push(id) }));
  assert.equal(find('nav').getAttribute('aria-label'), 'Places');
  const buttons = [...place.querySelectorAll('button')];
  assert.deepEqual(buttons.map((b) => [b.type, b.textContent, b.dataset.press, Boolean(b.querySelector('svg'))]), [['button', 'Fly', 'nav.place', true], ['button', 'Flows', 'nav.place', true]]);
  click(buttons[1]);
  assert.deepEqual(picked, ['flows']);
});

test('risk 5: the place shown is told by aria-current, by its weight and by a stroke, and by no ground of its own', () => {
  const { place, again } = draw(rail({}));
  const here = () => [...place.querySelectorAll('[aria-current="page"]')].map((b) => b.textContent);
  assert.deepEqual(here(), ['Fly']);
  again(rail({ value: 'flows' }));
  assert.deepEqual(here(), ['Flows']);
  const css = readFileSync(new URL('../../../../../design-system/line/components/nav-rail.css', import.meta.url), 'utf8');
  assert.match(css, /__place\[aria-current="page"\] \{[^}]*--wl-type-small-strong/);
  assert.match(css, /__place\[aria-current="page"\]::before \{[^}]*width: var\(--wl-size-line\)[^}]*background: currentColor/);
  assert.equal(css.match(/background|border/g)!.length, 1);
});

test('the mark needs no sprite', () => {
  const mark = draw(rail({})).find('.wl-nav-rail__mark');
  assert.equal(mark.getAttribute('aria-label'), 'wayPoint');
  assert.equal(mark.querySelector('use'), null);
});
