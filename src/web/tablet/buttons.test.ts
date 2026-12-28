import assert from 'node:assert/strict';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { convert } from './convert.mjs';

const window = new JSDOM('<!doctype html><body><div id="root"></div></body>', { pretendToBeVisual: true }).window;
Object.assign(globalThis, { window, document: window.document, IS_REACT_ACT_ENVIRONMENT: true });
const { act } = await import('react');
const { createRoot } = await import('react-dom/client');
const { jsx, jsxs } = await import('./buttons.mjs');

test('a button keeps its own press, state and focus with its content one element deeper', async () => {
  const root = createRoot(window.document.getElementById('root')!), told: string[] = [];
  const draw = (disabled: boolean, name: string) => act(async () => root.render(jsx('div', { onClick: () => told.push('around'),
    children: jsxs('button', { type: 'button', className: 'b', 'data-press': 'x', 'aria-expanded': true, disabled, onClick: () => told.push('press'), children: [jsx('i', { children: 'icon' }, 'i'), name] }) })));
  const button = () => window.document.querySelector('button')!;
  await draw(false, 'Fly');
  const first = button();
  assert.equal(first.innerHTML, '<wl-in><i>icon</i>Fly</wl-in>');
  assert.ok(first.matches('.b[data-press="x"][aria-expanded="true"]:enabled'));
  const icon = first.querySelector('i')!;
  assert.ok(icon.closest('button') === first);
  first.focus();
  await act(async () => icon.dispatchEvent(new window.MouseEvent('click', { bubbles: true })));
  assert.deepEqual(told.splice(0), ['press', 'around']);
  await draw(true, 'Flows');
  assert.ok(button() === first && window.document.activeElement === first, 'the same button, still in focus');
  assert.equal(first.textContent, 'iconFlows');
  await act(async () => first.click());
  assert.deepEqual(told, [], 'a button that is off does nothing');
  await act(async () => root.render(jsx('button', { type: 'button', 'aria-label': 'Close' })));
  assert.equal(button().innerHTML, '', 'nothing goes into an empty button');
  await act(async () => root.unmount());
});

test('a style for the child of a button finds it one element deeper, with the weight it had', () => {
  const { css } = convert('.a > .b { opacity: .5; color: rgb(1, 1, 1) } .a .b { color: rgb(2, 2, 2) }');
  window.document.body.innerHTML = '<div class="a"><p class="b"></p></div><button class="a"><wl-in><i class="b"></i></wl-in></button>';
  const style = window.document.createElement('style');
  style.textContent = css;
  window.document.head.append(style);
  for (const one of window.document.querySelectorAll('.b')) {
    const { opacity, color } = window.getComputedStyle(one);
    assert.equal(`${opacity} ${color}`, '0.5 rgb(2, 2, 2)', css);
  }
});
