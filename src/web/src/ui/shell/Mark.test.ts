import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';

const Mark = await part('shell/Mark');
/** The drawing without its names, which each mark has of its own. */
const plain = (svg: Element) => {
  const names = [...svg.querySelectorAll('[id]')].map((e) => e.id);
  const of = (e: Element): unknown => [e.tagName, [...e.attributes].filter((a) => e !== svg && a.name !== 'xmlns')
    .map((a) => [a.name, names.reduce((v, name, i) => (v === name ? `name ${i}` : v.replace(`#${name})`, `#name ${i})`)), a.value)]).sort(), [...e.children].map(of)];
  return of(svg);
};

test('the mark is the one of design-system/brand, line for line', () => {
  const brand = new window.DOMParser().parseFromString(readFileSync(new URL('../../../../../design-system/brand/mark.svg', import.meta.url), 'utf8'), 'image/svg+xml').documentElement;
  const { find } = draw(h(Mark));
  assert.equal(find('svg').getAttribute('viewBox'), brand.getAttribute('viewBox'));
  assert.deepEqual(plain(find('svg')), plain(brand));
});

test('two marks share no name, and one without a label is not read out', () => {
  const { place } = draw(h('div', null, h(Mark), h(Mark, { label: 'wayPoint' })));
  const ids = [...place.querySelectorAll('[id]')].map((e) => e.id);
  assert.equal(new Set(ids).size, 10);
  const [quiet, named] = place.querySelectorAll('svg');
  assert.equal(quiet.getAttribute('aria-hidden'), 'true');
  assert.equal(named.getAttribute('role'), 'img');
  assert.equal(named.getAttribute('aria-label'), 'wayPoint');
});
