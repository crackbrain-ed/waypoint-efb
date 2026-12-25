import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part, window } from '../../testing/ui.ts';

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
  // The count on More is no place, and has its own.
  assert.equal(css.replace(/\.wl-nav-rail__count \{[^}]*\}/, '').match(/background|border/g)!.length, 1);
});

/** The drawing without its names, which each mark has of its own. */
const plain = (svg: Element) => {
  const names = [...svg.querySelectorAll('[id]')].map((e) => e.id);
  const of = (e: Element): unknown => [e.tagName, [...e.attributes].filter((a) => e !== svg && a.name !== 'xmlns')
    .map((a) => [a.name, names.reduce((v, name, i) => (v === name ? `name ${i}` : v.replace(`#${name})`, `#name ${i})`)), /^#[0-9A-F]{6}$/.test(a.value) ? a.value.toLowerCase() : a.value)]).sort(), [...e.children].map(of)];
  return of(svg);
};

test('the mark is the one of design-system/brand, line for line, and needs no sprite', () => {
  const brand = new window.DOMParser().parseFromString(readFileSync(new URL('../../../../../design-system/brand/mark.svg', import.meta.url), 'utf8'), 'image/svg+xml').documentElement;
  const mark = draw(rail({})).find('.wl-nav-rail__mark');
  assert.equal(mark.getAttribute('viewBox'), brand.getAttribute('viewBox'));
  assert.deepEqual(plain(mark), plain(brand));
  assert.equal(mark.getAttribute('role'), 'img');
  assert.equal(mark.getAttribute('aria-label'), 'wayPoint');
  assert.equal(mark.querySelector('use'), null);
});

test('two marks on one page share no name: a hidden one would take the colours of the other with it', () => {
  const ids = [...draw(h('div', null, rail({}), rail({}))).place.querySelectorAll('[id]')].map((e) => e.id);
  assert.equal(ids.length, 10);
  assert.equal(new Set(ids).size, 10);
});

test('More is the last entry on a phone: a press that opens a sheet, and never the place shown', () => {
  let told = 0;
  const { place, again } = draw(rail({ value: 'more', more: { text: 'More', press: 'more.open', onPress: () => { told++; } } }));
  const last = () => [...place.querySelectorAll('button')].at(-1)!;
  assert.deepEqual([last().textContent, last().dataset.press, last().getAttribute('aria-haspopup'), last().getAttribute('aria-expanded'), last().getAttribute('aria-current')], ['More', 'more.open', 'dialog', 'false', null]);
  click(last());
  assert.equal(told, 1);
  again(rail({ more: { text: 'More', press: 'more.open', onPress: () => {}, open: true } }));
  assert.equal(last().getAttribute('aria-expanded'), 'true');
  const css = (name: string) => readFileSync(new URL(`../../../../../design-system/line/components/${name}.css`, import.meta.url), 'utf8').split('@media (max-width: 700px)');
  assert.match(css('nav-rail')[0], /__more \{ display: none; \}/);
  assert.match(css('nav-rail')[1], /__more \{ display: grid; \}/);
  assert.match(css('header')[1], /__more \{ display: none; \}/);
});

test('without a way to pick, the places are only shown', () => {
  const { place } = draw(rail({ onPick: undefined, value: undefined }));
  assert.ok([...place.querySelectorAll('button')].every((b) => b.disabled && !b.hasAttribute('aria-current')));
});

test('what waits in More is counted on it, in words too', () => {
  const { place } = draw(rail({ more: { text: 'More', press: 'more', onPress() {}, count: { n: 2, words: 'more for you' } } }));
  assert.equal(place.querySelector('.wl-nav-rail__more')!.textContent, 'More 2 more for you');
});
