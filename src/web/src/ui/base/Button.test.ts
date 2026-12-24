import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Button = await part('base/Button');
const press = { press: 'dispatch.start', onPress: () => {} };

test('the three kinds, the sign before the words, and the press\'s id', () => {
  const name = (props: object) => draw(h(Button, { ...press, ...props }, 'Dispatch')).find('button').className;
  assert.equal(name({}), 'wl-button');
  assert.equal(name({ kind: 'quiet' }), 'wl-button wl-button--quiet');
  assert.equal(name({ kind: 'link', wide: true }), 'wl-button wl-button--link wl-button--wide');
  const button = draw(h(Button, { ...press, icon: 'play' }, 'Dispatch')).find<HTMLButtonElement>('button');
  assert.equal(button.type, 'button');
  assert.equal(button.dataset.press, 'dispatch.start');
  assert.equal(button.firstElementChild!.getAttribute('class'), 'wl-icon wl-icon--s');
  assert.equal(button.textContent, 'Dispatch');
});

test('a press tells once; busy and disabled tell nothing, and busy is said', () => {
  let told = 0;
  const at = (props: object) => h(Button, { ...press, ...props, onPress: () => { told++; } }, 'Dispatch');
  const { find, again } = draw(at({}));
  click(find('button'));
  assert.equal(told, 1);
  assert.equal(find('button').hasAttribute('aria-busy'), false);
  for (const props of [{ busy: true }, { disabled: true }]) {
    again(at(props));
    click(find('button'));
    assert.equal(find<HTMLButtonElement>('button').disabled, true);
    assert.equal(find('button').getAttribute('aria-busy'), 'busy' in props ? 'true' : null);
  }
  assert.equal(told, 1);
});

test('risk 4: markup in a label is only text', () => {
  const words = '<img src="x" onerror="alert(1)">';
  const { find, place } = draw(h(Button, press, words));
  assert.equal(find('button').textContent, words);
  assert.equal(place.querySelector('img'), null);
});

test('risk 5: the ring of the keyboard is there, and the button\'s style does not take it away', () => {
  const read = (file: string) => readFileSync(new URL(`../../../../../design-system/line/${file}`, import.meta.url), 'utf8');
  assert.match(read('base.css'), /\.wl-root :focus-visible \{ outline: var\(--wl-size-stroke\) solid var\(--wl-color-accent\)/);
  assert.doesNotMatch(read('components/button.css'), /outline|:focus/);
});
