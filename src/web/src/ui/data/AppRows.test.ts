import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const AppRows = await part('data/AppRows');
const app = (id: string, on = true, more = {}) => ({ id, name: `App ${id}`, on, ...more });
const words = { press: 'app.on', switchName: (a: string) => `Start ${a}`, onSwitch: () => {} };
const order = (onMove: (id: string, by: number) => void) => ({ onMove, press: { earlier: 'app.earlier', later: 'app.later' }, earlier: (a: string) => `${a} earlier`, later: (a: string) => `${a} later` });
const active = () => document.activeElement?.getAttribute('aria-label');

test('risk 1: a name with markup is shown as it was typed, and nothing of it runs', () => {
  const name = '<img src=x onerror=alert(1)>';
  const { place } = draw(h(AppRows, { ...words, order: order(() => {}), apps: [app('a', true, { name, state: { text: name, tone: 'caution' } })] }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(place.querySelector('.wl-app-rows__name')!.textContent, name + name);
  assert.equal(place.querySelector('[role="switch"]')!.getAttribute('aria-label'), `Start ${name}`);
});

test('an app that was not found has its sign and its word', () => {
  const { find } = draw(h(AppRows, { ...words, apps: [app('a', false, { state: { text: 'Not found', tone: 'caution' } })] }));
  const state = find('[data-tone="caution"]');
  assert.deepEqual([state.textContent, state.querySelectorAll('svg').length], ['Not found', 1]);
});

test('only apps that are on have an order; the first can not go earlier, the last not later', () => {
  const told: unknown[] = [];
  const { place } = draw(h(AppRows, { ...words, order: order((...a) => told.push(a)), apps: [app('a'), app('b'), app('c', false)] }));
  const moves = [...place.querySelectorAll<HTMLButtonElement>('.wl-app-rows__move')];
  assert.deepEqual(moves.map((b) => [b.getAttribute('aria-label'), b.disabled]), [['App a earlier', true], ['App a later', false], ['App b earlier', false], ['App b later', true]]);
  click(moves[1]);
  assert.deepEqual(told, [['a', 1]]);
});

test('an app that has moved keeps the focus, at the end of the way on its other button', () => {
  let apps = [app('a'), app('b'), app('c')];
  const at = () => h(AppRows, { ...words, apps, order: order((id, by) => { const from = apps.findIndex((a) => a.id === id), to = [...apps]; to.splice(from + by, 0, ...to.splice(from, 1)); apps = to; again(at()); }) });
  const { place, again } = draw(at());
  const press = (name: string) => { const b = place.querySelector<HTMLButtonElement>(`[aria-label="${name}"]`)!; b.focus(); click(b); };
  press('App c earlier');
  assert.equal(active(), 'App c earlier');
  press('App c earlier');
  assert.deepEqual([apps.map((a) => a.id).join(''), active()], ['cab', 'App c later']);
});

test('an app opens by its name, stands under the word of its part, and has the ways it is given and a press of its own', () => {
  const told: unknown[] = [];
  const { place, find } = draw(h(AppRows, { ...words, opens: { press: 'app.open', onOpen: (...a: unknown[]) => told.push(a) }, order: order((...a) => told.push(a)), apps: [
    app('a', true, { part: 'Before', open: false, press: 'tool.on', way: { earlier: null, later: 'App a over the middle' } }), app('b', false, { open: true, more: h('p', null, 'rows of b'), word: 'With it', way: null, notes: ['Read this.'] }), app('c', false, { way: { earlier: 'App c earlier', later: null } }),
  ] }));
  assert.equal(place.querySelector('h3')!.textContent, 'Before');
  assert.deepEqual([...place.querySelectorAll<HTMLButtonElement>('.wl-app-rows__move')].map((b) => [b.getAttribute('aria-label'), b.disabled]), [['App a earlier', true], ['App a over the middle', false], ['App c earlier', false], ['App c later', true]]);
  assert.equal(place.querySelectorAll('[data-press="tool.on"]').length, 1);
  assert.match(place.textContent!, /With it.*rows of b/);
  click(find('[data-opens="a"]'));
  click(find('[data-opens="b"]'));
  assert.deepEqual(told, [['a', true], ['b', false]]);
  assert.equal(place.querySelectorAll('[data-opens]').length, 2, 'one that has nothing to open is no button');
});

test('while an order is being saved a second press moves nothing, and the button keeps the focus', () => {
  const told: unknown[] = [], at = (busy: boolean) => h(AppRows, { ...words, apps: [app('a'), app('b')], order: { ...order((...a) => told.push(a)), busy } }), { find, again } = draw(at(false));
  const later = find<HTMLButtonElement>('[aria-label="App a later"]');
  later.focus();
  click(later);
  again(at(true));
  click(later);
  assert.deepEqual([told, later.getAttribute('aria-disabled'), document.activeElement === later], [[['a', 1]], 'true', true]);
  again(at(false));
  click(later);
  assert.equal(told.length, 2);
});

test('a device can only read: a word for each switch, and nothing to press', () => {
  const { place } = draw(h(AppRows, { ...words, order: order(() => {}), readOnly: { on: 'On', off: 'Off' }, apps: [app('a', true, { more: h('button', null, 'More') }), app('b', false, { link: { text: 'Plugins', press: 'x', onPress: () => {} } })] }));
  assert.equal(place.querySelector('button'), null);
  assert.deepEqual([...place.querySelectorAll('.wl-app-rows__end')].map((e) => e.textContent), ['On', 'Off']);
});

test('drawn again before the new order has come, it still gives the focus to the app that moved', () => {
  let apps = [app('a'), app('b'), app('c')];
  const at = () => h(AppRows, { ...words, apps: [...apps], order: order(() => {}) }), { place, again } = draw(at());
  const button = place.querySelector<HTMLButtonElement>('[aria-label="App b earlier"]')!;
  button.focus();
  click(button);
  again(at());
  apps = [apps[1], apps[0], apps[2]];
  again(at());
  assert.equal(active(), 'App b later');
  // Something else has the focus when the order comes: it keeps it.
  click(place.querySelector('[aria-label="App b later"]')!);
  const other = place.querySelector<HTMLButtonElement>('[aria-label="Start App c"]')!;
  other.focus();
  apps = [apps[1], apps[0], apps[2]];
  again(at());
  assert.equal(document.activeElement, other);
});

test('a part that comes twice has its heading both times, also after an app has moved, and React has no doubled key to warn of', () => {
  const warned: unknown[][] = [], before = console.error;
  console.error = (...all: unknown[]) => { warned.push(all); };
  try {
    const a = app('a', true, { part: 'Before MSFS' }), b = app('b', true, { part: 'MSFS' }), c = app('c', true, { part: 'Before MSFS' });
    const at = (apps: unknown[]) => h(AppRows, { ...words, apps }), { place, again } = draw(at([a, b, c]));
    const parts = () => [...place.querySelectorAll('h3')].map((x) => x.textContent);
    assert.deepEqual(parts(), ['Before MSFS', 'MSFS', 'Before MSFS']);
    again(at([c, a, b]));
    assert.deepEqual(parts(), ['Before MSFS', 'Before MSFS', 'MSFS']);
    again(at([b]));
    assert.deepEqual(parts(), ['MSFS']);
    assert.deepEqual(warned, []);
  } finally { console.error = before; }
});
