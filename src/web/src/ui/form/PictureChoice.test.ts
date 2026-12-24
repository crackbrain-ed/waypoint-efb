import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const PictureChoice = await part('form/PictureChoice');
const options = [
  { id: '', name: 'Sky, by time of day', icon: 'weather-sun' }, { id: 'dusk', name: 'Dusk city', src: '/api/wallpapers/dusk/thumb' },
  { id: 'mine', name: 'My picture', src: '/api/wallpapers/mine/thumb', removable: true }, { id: 'new', name: 'Reading the picture.', loading: true, removable: true },
];
const words = { options, value: 'dusk', label: 'Behind the page', press: 'set.picture', onPick: () => {} };
const radios = (place: Element) => [...place.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });

test('each picture has its name, the chosen one its check, and one that is read the ring', () => {
  const { place, find } = draw(h(PictureChoice, words));
  assert.equal(find('[role="radiogroup"]').getAttribute('aria-label'), 'Behind the page');
  assert.deepEqual(radios(place).map((r) => [r.textContent, r.getAttribute('aria-checked'), !!r.querySelector('.wl-picture-choice__check'), r.disabled, r.tabIndex, r.dataset.press]), [
    ['Sky, by time of day', 'false', false, false, -1, 'set.picture'], ['Dusk city', 'true', true, false, 0, 'set.picture'],
    ['My picture', 'false', false, false, -1, 'set.picture'], ['Reading the picture.', 'false', false, true, -1, 'set.picture']]);
  assert.ok(radios(place)[3].querySelector('.wl-working-ring'));
});

test('the arrows only look; a press takes; Tab goes on from where the pilot looks', () => {
  const told: string[] = [], { place } = draw(h(PictureChoice, { ...words, onPick: (id: string) => told.push(id) }));
  act(() => radios(place)[1].focus());
  key(radios(place)[1], 'ArrowRight');
  assert.equal(place.ownerDocument.activeElement, radios(place)[2]);
  assert.deepEqual(radios(place).map((r) => r.tabIndex), [-1, -1, 0, -1]);
  assert.deepEqual(told, []);
  key(radios(place)[2], 'ArrowRight');
  assert.equal(place.ownerDocument.activeElement, radios(place)[0], 'past the one that is read, to the start');
  click(radios(place)[0]);
  click(radios(place)[1]);
  assert.deepEqual(told, ['']);
  act(() => (place.ownerDocument.activeElement as HTMLElement).blur());
  assert.deepEqual(radios(place).map((r) => r.tabIndex), [-1, 0, -1, -1]);
});

test('"Remove" is a button of its own with the picture\'s name; a new one is brought by its own place, until all are taken', () => {
  const told: string[] = [];
  const at = (more: object) => h(PictureChoice, {
    ...words, remove: { text: 'Remove', press: 'set.remove', onRemove: (id: string) => told.push(`remove ${id}`) }, add: { text: 'Add your own', press: 'set.add', onAdd: () => told.push('add') }, ...more,
  });
  const { place, again } = draw(at({}));
  const buttons = () => [...place.querySelectorAll<HTMLButtonElement>('button:not([role])')];
  assert.deepEqual(buttons().map((b) => [b.textContent, b.dataset.press]), [['Remove My picture', 'set.remove'], ['Add your own', 'set.add']]);
  buttons().forEach(click);
  assert.deepEqual(told, ['remove mine', 'add']);
  again(at({ add: { text: 'Reading the picture.', press: 'set.add', busy: true, onAdd: () => told.push('again') } }));
  click(buttons()[1]);
  again(at({ full: 'Six of six' }));
  assert.deepEqual(buttons().map((b) => b.textContent), ['Remove My picture']);
  assert.ok(place.textContent!.includes('Six of six'));
  assert.equal(told.length, 2);
});

test('risk 5: only an address of wayPoint itself is asked for; any other gives the flat ground with the name', () => {
  for (const src of ['https://example.test/a.png', 'http://example.test/a.png', '//example.test/a.png', '/\\example.test/a.png', '\\\\example.test/a.png', '/\t/example.test/a.png', '/\n/example.test/a.png',
    'data:image/png;base64,AAAA', 'javascript:alert(1)', 'a.png', ' //example.test/a.png', 'blob:http://example.test/1', '']) {
    const { place, find } = draw(h(PictureChoice, { ...words, options: [options[0], { id: 'x', name: 'Night coast', src }] }));
    assert.equal(place.querySelector('img'), null, JSON.stringify(src));
    assert.ok(!src || !place.innerHTML.includes('example.test'));
    assert.equal(find('.wl-picture-choice__picture .wl-picture-choice__name').textContent, 'Night coast');
    assert.equal(radios(place)[1].textContent, 'Night coast', 'the name stands there once');
  }
  assert.equal(draw(h(PictureChoice, words)).find('img').getAttribute('src'), '/api/wallpapers/dusk/thumb');
});

test('a picture that does not load shows its name on the flat ground and can still be chosen; another address is tried anew', () => {
  const told: string[] = [], at = (src: string) => h(PictureChoice, { ...words, value: '', options: [options[0], { id: 'x', name: 'Night coast', src }], onPick: (id: string) => told.push(id) });
  const { place, find, again } = draw(at('/a/thumb'));
  act(() => { find('img').dispatchEvent(new window.Event('error')); });
  assert.equal(place.querySelector('img'), null);
  assert.equal(find('.wl-picture-choice__picture .wl-picture-choice__name').textContent, 'Night coast');
  click(radios(place)[1]);
  assert.deepEqual(told, ['x']);
  again(at('/b/thumb'));
  assert.equal(find('img').getAttribute('src'), '/b/thumb');
});

test('markup in a name is only text', () => {
  const name = '<img src=x onerror=alert(1)>', { place } = draw(h(PictureChoice, { ...words, options: [options[0], { id: 'x', name }] }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(radios(place)[1].textContent, name);
});
