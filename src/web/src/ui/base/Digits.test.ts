import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Digits = await part('base/Digits');
const reels = (place: Element) => [...place.querySelectorAll<HTMLElement>('.wl-digits__reel')].map((r) => r.style.transform);

test('a figure that changed is moved to, the others stand', () => {
  const { place, again } = draw(h(Digits, { text: '1,240' }));
  const before = [...place.querySelectorAll('.wl-digits__reel')];
  assert.deepEqual(reels(place), ['translateY(-10%)', 'translateY(-20%)', 'translateY(-40%)', 'translateY(0%)']);
  again(h(Digits, { text: '1,239' }));
  assert.deepEqual(reels(place), ['translateY(-10%)', 'translateY(-20%)', 'translateY(-30%)', 'translateY(-90%)']);
  assert.deepEqual([...place.querySelectorAll('.wl-digits__reel')], before, 'the same reels, so they roll');
  // Shorter by a figure and a comma: the ones stay the ones.
  again(h(Digits, { text: '999' }));
  assert.deepEqual([...place.querySelectorAll('.wl-digits__reel')], before.slice(1));
});

test('risk 1: an old reading has nothing that rolls, and a fresh one after it does not roll through', () => {
  const { place, again } = draw(h(Digits, { text: '442' }));
  const live = place.querySelector('.wl-digits__reel');
  again(h(Digits, { text: '442', still: true }));
  assert.deepEqual(reels(place), ['', '', '']);
  assert.equal([...place.querySelectorAll('.wl-digits__figure')].map((f) => f.textContent).join(''), '442');
  again(h(Digits, { text: '440', still: true }));
  assert.equal([...place.querySelectorAll('.wl-digits__figure')].map((f) => f.textContent).join(''), '440');
  assert.deepEqual(reels(place), ['', '', '']);
  again(h(Digits, { text: '451' }));
  assert.notEqual(place.querySelector('.wl-digits__reel'), live, 'a new reel stands at its figure at once');
});

test('a screen reader hears the number once, as one text', () => {
  const { place, find } = draw(h(Digits, { text: 'about 10:39' }));
  for (const hidden of place.querySelectorAll('[aria-hidden="true"]')) hidden.remove();
  assert.equal(place.textContent, 'about 10:39');
  assert.equal(find('.wl-said').textContent, 'about 10:39');
});

test('the only movement is one that ends, and takes no time in still mode', () => {
  const read = (file: string) => readFileSync(new URL(`../../../../../design-system/line/${file}`, import.meta.url), 'utf8');
  const css = read('components/digits.css');
  assert.deepEqual(css.match(/(transition|animation)[^;]*;/g), ['transition: transform calc(var(--wl-motion-long) * 20 / 21) steps(12);', 'transition: none;']);
  assert.match(css, /\[data-wl-motion="plain"\] \.wl-digits \.wl-digits__reel \{ transition: none; \}/, 'on the ladder');
  assert.match(read('tokens.css'), /\[data-wl-motion="still"\] \{[^}]*--wl-motion-long: 0s;/);
});
