// The page of the events as the tablet in the sim has it: what would open on the PC asks first, and no link leads out of the page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { act, close, document } = await import('../../testing/dom.ts');
const { tick } = await import('../../testing/line.ts');
const { eventsViews } = await import('../../testing/eventsViews.ts');
const { openEvents } = await import('../../testing/openEvents.ts');

after(close);
const dialog = () => document.querySelector('.wl-dialog');
const answer = async (n: number) => { const all = [...dialog()!.querySelectorAll<HTMLButtonElement>('.wl-dialog__actions button')]; act(() => { all.at(n)!.click(); }); await tick(); };

test("the tablet: an event's page and the sign-in open on the PC, once the question is answered", async () => {
  const p = await openEvents(eventsViews.failed(), { lock: { here: 'device' } }), posts = () => p.posts().filter((url) => !/events|sessions\/check|airline\/read/.test(url));
  try {
    assert.equal(p.page.all('.wl-page-events a').length, 0);
    for (const press of ['fly.signIn', 'evt.site']) {
      const was = posts().length;
      await p.press(press);
      assert.ok(dialog(), `${press} asks`);
      assert.equal(posts().length, was, `${press}: nothing before the answer`);
      const labels = [...dialog()!.querySelectorAll('.wl-dialog__actions button')].map((b) => b.textContent!), no = labels.indexOf('Not now'), yes = 1 - no;
      assert.ok(no >= 0 && labels.length === 2, labels.join());
      await answer(no);
      assert.deepEqual([posts().length, !!dialog()], [was, false], press);
      await p.press(press);
      await answer(yes);
      assert.equal(p.posts().length > was && !dialog(), true, press);
    }
    assert.ok(p.posts().some((url) => /sign-in/.test(url)) && p.posts().some((url) => /pages|open/.test(url)), p.posts().join());
  } finally { p.end(); }
});
