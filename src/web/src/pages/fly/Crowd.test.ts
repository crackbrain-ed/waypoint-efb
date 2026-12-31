// Stops of the line so close that a finger can't tell them apart: the list of each leads to the others.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, document, window } from '../../testing/dom.ts';
import { openLine } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';

after(close);

test('on a phone the list of a stop ends with a press for each one close beside it, and that opens its list', async () => {
  // Not placed, the flight has more of its line in the picture, and closer.
  const unplaced = load('vatsim-climb');
  unplaced.flight!.place = null;
  const { page, end } = await openLine(unplaced), clientWidth = Object.getOwnPropertyDescriptor(window.HTMLElement.prototype, 'clientWidth')!;
  const stops = () => page.all('[data-press="more.stop"]') as HTMLButtonElement[], beside = () => [...document.querySelectorAll<HTMLElement>('.wl-popover [data-press="more.beside"]')], title = () => document.querySelector('.wl-popover h2')?.textContent;
  assert.ok(stops().every((b) => !b.dataset.crowd), 'on the PC each has its own room');
  page.click(stops()[0]);
  assert.equal(beside().length, 0);
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  try {
    Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', { get: () => 360, configurable: true });
    await act(async () => { window.dispatchEvent(new window.Event('resize')); });
    const one = stops().find((b) => b.dataset.crowd)!, crowd = one.dataset.crowd!.split(' '), names = crowd.map((id) => stops().find((b) => b.dataset.stop === id)!.getAttribute('aria-label')!.split(',')[0]);
    assert.ok(crowd.length > 1 && crowd.includes(one.dataset.stop!));
    page.click(one);
    for (let n = 0; n < crowd.length; n++) {
      const now = title()!;
      assert.deepEqual(beside().map((b) => b.textContent), names.filter((name) => name !== now));
      const next = beside()[0];
      page.click(next);
      assert.equal(title(), next.textContent);
      assert.ok(document.querySelector('.wl-popover')!.contains(document.activeElement), 'the focus stays in the list');
    }
  } finally { Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', clientWidth); }
  end();
});
