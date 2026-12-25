import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { stamps } from '../gallery/recorded.ts';

const Stamps = await part('data/Stamps');

test('risk 1: a list with the code and the words of each airport, home by its word; the city is not read out', () => {
  const { place } = draw(h(Stamps, { stamps, empty: 'None yet.' })), items = [...place.querySelectorAll('ul > li')];
  assert.deepEqual(items.map((i) => [...i.querySelectorAll('span')].map((s) => s.textContent)), stamps.map((s) => [s.code, s.text]));
  assert.ok(items.some((i) => i.textContent!.endsWith('home')));
  assert.deepEqual(items.map((i) => [i.querySelector('svg')!.getAttribute('aria-hidden'), i.querySelector('use')!.getAttribute('href')]), stamps.map((s) => ['true', `#sky-${s.drawing}`]));
});

test('before the first landing its sentence stands there', () => {
  const { place } = draw(h(Stamps, { stamps: [], empty: 'None yet.' }));
  assert.deepEqual([place.textContent, place.querySelector('ul')], ['None yet.', null]);
});
