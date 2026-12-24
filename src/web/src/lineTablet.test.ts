// The new look in the tablet's version: it stands still, and nothing opens on the PC before the page has asked.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { load } from './testing/snapshots.ts';

process.env.WAYPOINT_PAGE = 'tablet';
const { act, close, document, source, window } = await import('./testing/dom.ts');
const { openLine, tick } = await import('./testing/line.ts');
after(close);
const { post } = await source('/src/answer.ts') as typeof import('./answer.ts');

test('the question before a window on the PC stands beside the new page, and a press waits for its answer', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'), { lock: { here: 'device' }, still: false });
  assert.equal(page.all('.wl-app-shell').length, 1);
  assert.equal(document.documentElement.getAttribute('data-wl-motion'), 'still');
  const pressed = post('/api/pc/open', { name: 'charts', id: 'x' });
  await tick();
  const question = document.querySelector('#pc-question')!.closest('[role="dialog"]')!;
  assert.deepEqual(sent, [], 'nothing is sent before the answer');
  assert.ok(page.find('.wl-app-shell').closest('[inert]'), 'the page behind takes no press');
  act(() => { [...question.querySelectorAll('button')].at(-1)!.dispatchEvent(new window.MouseEvent('click', { bubbles: true })); });
  await tick();
  assert.equal(sent.length, 1);
  await sent[0].answer({ opened: true });
  await pressed;
  assert.equal(document.querySelector('#pc-question'), null);
  end();
});
