// The gallery's scene of a part that can't be shown is the page's: both draw the same.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { faultView } from '../../testing/faultViews.ts';
import { openHome } from '../../testing/openHome.ts';
import { inOrder } from '../../testing/topScene.ts';

after(close);

test('the scene draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const { error } = console;
  console.error = () => {};
  window.addEventListener('error', (e: Event) => e.preventDefault());
  const drawn = () => ['fault', 'answers'].map((id) => inOrder(document.querySelector(id === 'fault' ? '[data-v="page.part"]' : `[aria-labelledby="${id}"]`)!.parentElement!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/)));
  const { end } = await openHome(faultView(), { fault: () => {} }), page = drawn();
  end();
  console.error = error;
  document.body.innerHTML = '';
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-fault.tsx'), root = createRoot(document.body.appendChild(document.createElement('div')));
  act(() => root.render(createElement(Scene)));
  assert.deepEqual(drawn(), page);
  act(() => root.unmount());
});
