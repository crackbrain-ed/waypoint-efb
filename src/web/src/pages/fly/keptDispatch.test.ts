// "Stop here" while Dispatch runs, and the press at the airline under the values to copy.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { load, openLine, openMore, pressThere, tick } from '../../testing/aroundViews.ts';
import { dispatchViews } from '../../testing/dispatchViews.ts';
import { clipboard, close, document, media } from '../../testing/dom.ts';

after(close);
afterEach(() => { media.phone = false; });
const stop = () => [...document.querySelectorAll<HTMLButtonElement>('.wl-app-shell__stage [data-press="more.cancel"], .wl-app-shell__stage [data-press="more.end"]')];
const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
const words = () => dialog()!.textContent;

test('F14: "Stop here" stands beside the running step, asks what More asks, and sends nothing before the answer', async () => {
  for (const name of ['book', 'fill', 'failed', 'asks', 'three'] as const) for (const phone of [false, true]) {
    media.phone = phone;
    const { page, sent, end } = await openLine(dispatchViews[name]()[0]), all = stop();
    assert.deepEqual(all.map((b) => [b.textContent, b.classList.contains('wl-button--link')]), [['Stop here', true]], `${name}, ${phone}`);
    page.click(all[0]);
    const here = words();
    assert.match(here, /Cancel this flight\?.*wayPoint cancels nothing in any other system/);
    assert.equal(sent.length, 0);
    page.click(dialog()!.querySelector('[data-press="more.keep"]')!);
    await tick();
    assert.ok(!dialog());
    assert.equal(sent.length, 0);
    openMore(page);
    pressThere('more.cancel');
    await tick();
    assert.equal(words(), here, 'the question of More');
    end();
  }
});

test('risk 3: pressed twice, the flight is stopped once, by the route of today', async () => {
  const s = dispatchViews.book()[0], { page, sent, end } = await openLine(s);
  page.click(stop()[0]);
  page.click(stop()[0]);
  assert.equal(document.querySelectorAll('.wl-dialog').length, 1);
  const go = dialog()!.querySelector<HTMLButtonElement>('[data-press="more.cancel"]')!;
  page.click(go);
  page.click(go);
  await tick();
  assert.deepEqual(sent.map(({ url }) => url), [`/api/flights/${s.flight!.id}/cancel`]);
  end();
});

test('risk 4: a tablet has it as it has More\'s, one that is locked or has lost the core has none, and neither has a flight at the stand', async () => {
  const tablet = await openLine(dispatchViews.book()[0], { lock: { here: 'tablet' } });
  assert.equal(stop().length, 1);
  openMore(tablet.page);
  assert.equal(document.querySelectorAll(':is(.wl-popover, .wl-bottom-sheet) [data-press="more.cancel"]').length, 1, 'the same rule as in More');
  tablet.end();
  const lost = await openLine(dispatchViews.book()[0], { lost: true });
  assert.equal(stop().length, 0);
  lost.end();
  for (const name of ['plan-loading', 'vatsim-cruise'] as const) {
    const { end } = await openLine(load(name));
    assert.equal(stop().length, 0, name);
    end();
  }
});

test('F4: "Then press Create Booking" stands under the values, and nothing copies it', async () => {
  const { page, end } = await openLine(dispatchViews.asks()[0]);
  page.click(document.querySelector('[data-press="dis.values"]')!);
  const open = document.querySelector('.wl-popover')!;
  assert.match(open.textContent!, /Then press Create Booking$/);
  assert.ok(![...open.querySelectorAll('[role="menuitem"]')].some((b) => /Create Booking/.test(b.textContent!)));
  clipboard.text = null;
  end();
});
