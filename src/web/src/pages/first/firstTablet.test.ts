// The first start in the sim's tablet: another screen of this PC. What a phone leaves to the PC, it leaves too, and nothing leads outside.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { close } = await import('../../testing/dom.ts');
const { openFirst } = await import('../../testing/firstLine.ts');
const { firstViews } = await import('../../testing/firstViews.ts');
after(close);

test('the tablet goes through every question to the end, with no app to add, no PIN and no link', async () => {
  const told = firstViews.device(), { page, core, press, title, end } = await openFirst({ ...told, device: false }), seen: string[] = [];
  for (let i = 0; i < 12 && core.posts.at(-1)?.[0] !== 'done'; i++) {
    seen.push(title());
    assert.equal(page.all('.wl-page-first a, .wl-page-first [data-press^="flows.add"], .wl-page-first [data-press="flows.scan"], .wl-page-first [data-press="set.pin.set"]').length, 0, title());
    if (title() === 'How do you fly?') await press(page.find('[data-press="first.way"]'));
    const skip = page.all('.wl-page-first__go button').some((b) => b.textContent === 'Skip');
    await press(skip ? 'Skip' : page.all('.wl-page-first__go button')[0]);
  }
  assert.deepEqual(core.posts.map(([to]) => to), ['tools', 'scenarios', 'airline/skip', 'simbrief/skip', 'vatsim/skip', 'done']);
  assert.equal(seen.length, 6);
  end();
});

test('kept 1: the tablet has the switch "Use" it has in Plugins, and no switch that starts an app', async () => {
  const told = firstViews.device(), { page, core, press, end } = await openFirst({ ...told, device: false });
  assert.deepEqual(page.all('.wl-app-rows__app [role="switch"]').map((e) => e.dataset.press), ['plg.use.app']);
  await press(page.find('[data-press="plg.use.app"]'));
  assert.deepEqual(core.posts.map(([to]) => to), ['tools']);
  assert.equal(page.find('[data-press="plg.use.app"]').getAttribute('aria-checked'), 'false');
  end();
});
