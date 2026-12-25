import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const AppStrip = await part('data/AppStrip');
const states = { notRunning: 'not running', running: 'running', failed: 'failed', unknown: 'not known' };
const apps = (...all: string[]) => all.map((state, i) => ({ id: `${i}`, name: `App ${i + 1}`, state }));
const up = Array(8).fill('running');
const said = (place: Element) => [...place.querySelectorAll('.wl-said')].map((s) => s.textContent);

test('risk 4: a name with markup is shown as it was typed, among the signs and behind the figure', () => {
  const name = '<img src=x onerror=alert(1)>', { place } = draw(h(AppStrip, { states, apps: apps(...up).map((a) => ({ ...a, name })) }));
  assert.equal(place.querySelector('img'), null);
  assert.deepEqual(said(place), [...Array(6).fill(`${name}, running`), `${name}, running; ${name}, running`]);
});

test('risk 4: with eight apps and the eighth failed, the failed one is among the six that are shown', () => {
  const { place } = draw(h(AppStrip, { states, apps: apps(...up.slice(1), 'failed') }));
  assert.equal(place.querySelectorAll('svg').length, 6);
  assert.deepEqual(said(place), ['App 1, running', 'App 2, running', 'App 3, running', 'App 4, running', 'App 5, running', 'App 8, failed', 'App 6, running; App 7, running']);
  assert.equal(place.querySelector('.wl-app-strip__more')!.textContent!.startsWith('+2'), true);
  assert.equal(place.querySelector('ul')!.dataset.failed, 'true');
});

test('when more have failed than there is room for, the figure is marked as failed', () => {
  const { find } = draw(h(AppStrip, { states, apps: apps(...Array(8).fill('failed')) }));
  assert.equal(find('.wl-app-strip__more').dataset.state, 'failed');
});

test('each state has its own look and its word; six apps need no figure', () => {
  const { place } = draw(h(AppStrip, { states, apps: apps('notRunning', 'running', 'failed', 'running', 'running', 'running') }));
  assert.deepEqual([...place.querySelectorAll('svg')].slice(0, 3).map((s) => s.dataset.state), ['dim', 'lit', 'failed']);
  assert.deepEqual([said(place)[2], place.querySelector('.wl-app-strip__more')], ['App 3, failed', null]);
});

test('while the apps are started, and without any app, nothing is drawn', () => {
  const { place, again } = draw(h(AppStrip, { states, apps: apps(...up), starting: true }));
  assert.equal(place.innerHTML, '');
  again(h(AppStrip, { states, apps: [] }));
  assert.equal(place.innerHTML, '');
});
