import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { at, focused, key, none } from '../../testing/over.ts';
import { put } from './place.ts';
import { IN_A_BOX } from '../lib/soft.ts';

const BottomSheet = await part('overlay/BottomSheet');

test('a sheet with its title, a close button and the page dimmed behind it', () => {
  let closed = 0;
  const sheet = (open: boolean) => h(BottomSheet, { open, title: 'Fuel', close: 'Close', onClose: () => { closed++; } }, h('p', null, 'Facts')), { again } = draw(sheet(false));
  assert.ok(none('.wl-bottom-sheet'));
  again(sheet(true));
  const box = at('.wl-bottom-sheet');
  for (const [name, value] of Object.entries(IN_A_BOX)) assert.equal(box.style.getPropertyValue(name), value, `${name}: a box has a ground of its own, and the plain fills and rules`);
  assert.deepEqual([box.getAttribute('role'), box.getAttribute('aria-modal'), at(`[id="${box.getAttribute('aria-labelledby')}"]`).textContent], ['dialog', 'true', 'Fuel']);
  assert.equal(focused(), box, 'the arrow keys scroll it');
  key('Tab');
  assert.equal(focused().textContent, 'Close');
  click(focused());
  key('Escape');
  click(at('.wl-scrim[data-dim]'));
  assert.equal(closed, 3);
  again(null);
});

test('risk 11: it ends under a caution, stands over a phone\'s keyboard, and has the height of its content without either', () => {
  const root = window.document.documentElement, { again, place } = draw(h('p', { className: 'wl-sentence', 'data-tone': 'caution' }, h('span', { className: 'wl-sentence__words' }, 'Your altimeter differs.')));
  Object.defineProperty(root, 'clientHeight', { value: 844, configurable: true });
  place.querySelector('span')!.getBoundingClientRect = () => ({ top: 300, bottom: 335, left: 20, right: 300 }) as DOMRect;
  const { again: sheet } = draw(null), one = h(BottomSheet, { open: true, title: 'Fuel', close: 'Close', onClose: () => {} }, 'Facts');
  sheet(one);
  assert.equal(at('.wl-bottom-sheet').style.maxHeight, `${844 - 335 - 4}px`);
  assert.equal(at('.wl-scrim').style.background, 'none', 'the caution is not dimmed');
  sheet(null);
  again(null);
  sheet(one);
  assert.deepEqual([at('.wl-bottom-sheet').style.maxHeight, at('.wl-scrim').style.background], ['', '']);
  sheet(null);
  Object.assign(window, { visualViewport: { offsetTop: 0, height: 500, addEventListener() {}, removeEventListener() {} } });
  sheet(one);
  assert.deepEqual([at('.wl-bottom-sheet').style.bottom, at('.wl-bottom-sheet').style.maxHeight], ['344px', '400px']);
  sheet(null);
  delete (window as any).visualViewport;
  delete (root as any).clientHeight;
});

test('a caution inside the sheet itself takes no room from it, and the page stays dimmed', () => {
  const root = window.document.documentElement, { again } = draw(null);
  Object.defineProperty(root, 'clientHeight', { value: 844, configurable: true });
  const words = (e: HTMLElement | null) => { if (e) e.getBoundingClientRect = () => ({ top: 300, bottom: 335, left: 20, right: 300 }) as DOMRect; };
  const caution = h('p', { className: 'wl-sentence', 'data-tone': 'caution' }, h('span', { className: 'wl-sentence__words', ref: words }, 'Closing in 30 s'));
  again(h(BottomSheet, { open: true, title: 'Record', close: 'Close', onClose: () => {} }, caution));
  assert.deepEqual([at('.wl-bottom-sheet').style.maxHeight, at('.wl-scrim').style.background], ['', '']);
  again(null);
  delete (root as any).clientHeight;
});

test('a caution inside a panel does not push the panel off its opener; one on the page does', () => {
  const at = (top: number, bottom: number) => () => ({ top, bottom, left: 100, right: 300, width: 200, height: bottom - top }) as DOMRect;
  const add = (to: Element, name: string, tone?: string) => { const e = to.appendChild(document.createElement('div')); e.className = name; if (tone) e.dataset.tone = tone; return e; };
  const opener = add(document.body, 'x'), box = add(document.body, 'x'), sentence = add(box, 'wl-sentence', 'caution'), words = add(sentence, 'wl-sentence__words');
  const root = document.documentElement, size = (e: Element, sizes: object) => { for (const [name, value] of Object.entries(sizes)) Object.defineProperty(e, name, { value, configurable: true }); };
  size(root, { clientWidth: 1280, clientHeight: 800 });
  size(box, { offsetWidth: 430, offsetHeight: 300 });
  opener.getBoundingClientRect = at(100, 150);
  put(box, opener);
  const free = box.style.top;
  words.getBoundingClientRect = at(160, 190);
  put(box, opener);
  assert.equal(box.style.top, free);
  document.body.append(sentence);
  put(box, opener);
  assert.notEqual(box.style.top, free);
  for (const e of [opener, box, sentence]) e.remove();
  delete (root as any).clientWidth;
  delete (root as any).clientHeight;
});
