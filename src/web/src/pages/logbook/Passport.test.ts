// The rhythm in the page (H4): where it stands, and today's lines over the new page.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { close, window, type Page } from '../../testing/dom.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { passportViews } from '../../testing/passportViews.ts';
import { load } from '../../testing/snapshots.ts';
import type { Insights, Snapshot } from '../../state.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const open = (view: Insights, told: Snapshot = load('start-recent'), options = {}) => openLogbook({ told, insights: view, history: historyAt() }, 'Insights', options);
const chosen = (page: Page) => page.find('[role="tab"][aria-selected="true"]').textContent;
const lines = (page: Page) => page.all('.wl-banner').map((b) => b.textContent);

test('H4.4: the rhythm stands on Evenings, and not on Insights', async () => {
  const { page, go, end } = await open(passportViews.full());
  assert.equal(page.all('[data-v="ins.rhythm"]').length, 0);
  await go('Evenings');
  assert.equal(chosen(page), 'Evenings');
  assert.equal(page.all('[aria-labelledby="rhythm"] [data-v="ins.rhythm"] .wl-chart__bar, [aria-labelledby="rhythm"] [data-v="ins.rhythm"] .wl-chart__dot').length, 10);
  end();
});

test("the lines about wayPoint itself stand over the new page: the countdown with its press, a changed program's question and the backup's line", async () => {
  const closing = { ...load('start-recent'), closing: load('closing-countdown').closing };
  const first = await open(passportViews.full(), closing);
  assert.match(lines(first.page).join(), /Closing your apps in 30 s/);
  first.page.click(first.page.button('Keep them open'));
  await settle();
  assert.deepEqual([first.sent[0].url, first.sent[0].body], ['/api/closing/keep', { round: 1 }]);
  first.end();

  const asks = await open(passportViews.full(), load('app-changed-start'));
  assert.match(lines(asks.page).join(), /has changed since you added it/);
  asks.page.click(asks.page.button("Don't start"));
  await settle();
  assert.equal((asks.sent[0].body as { start: boolean }).start, false);
  asks.end();

  const backup = await open(passportViews.full(), { ...load('start-recent'), backup: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } });
  assert.match(lines(backup.page).join(), /The backup after XAMPLE1 could not be made\./);
  assert.ok(backup.page.button('Try again') && backup.page.button('Not now'));
  backup.end();
});

test("they are there once on Flights and while the flights are read, and nothing stands there without one", async () => {
  const { page, go, end } = await open(passportViews.full(), load('start-recent'), { lost: true });
  assert.equal(page.all('.wl-banner').length, 1);
  await go('Flights');
  assert.equal(page.all('.wl-banner').length, 1);
  end();
  const reading = await openLogbook({ told: load('start-recent'), insights: 'reading', history: historyAt() }, null, { lost: true });
  assert.equal(reading.page.all('.wl-banner').length, 1);
  reading.end();
  const calm = await open(passportViews.full());
  assert.deepEqual(lines(calm.page), []);
  calm.end();
});
