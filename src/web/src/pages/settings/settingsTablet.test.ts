// Settings in the sim's tablet: another screen of this PC, also where the core takes it for the PC. What a phone leaves to the PC it leaves too.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { close, document, window } = await import('../../testing/dom.ts');
const { allOpen, core, onlyOnPc, openSettings, tick } = await import('../../testing/settings.ts');
const { catalogueFor } = await import('../../testing/plugins.ts');
const { load, loadSetup } = await import('../../testing/snapshots.ts');
after(() => { window.close(); return close(); });

test('risk 5 and 10: the tablet has no field for a key and no switch of a service, and asks before a window opens on the PC', async () => {
  const snapshot = load('start-empty');
  snapshot.sessions = { vatsim: 'signedOut' };
  const view = loadSetup('vamsys-done'), catalogue = catalogueFor(view, snapshot.sessions);
  for (const p of catalogue.plugins) if (p.ticked === undefined) p.use = { route: `/api/plugins/${p.id}/settings`, field: 'value', with: { key: 'use', version: 'v1' } };
  const { page, press, sent, holds, end } = await openSettings({ snapshot, holds: core(view, catalogue), lock: { here: 'pc' } });
  await allOpen(page);
  for (const s of sent.splice(0)) await s.answer(holds.view);
  await tick();
  assert.equal(page.all('[data-press="plg.use.plugin"], [data-press^="acct.key.save"], [data-press="acct.key.remove"], [data-press="plg.folder"]').length, 0);
  assert.ok(page.all('[data-press="plg.use.app"]').length > 0);
  assert.equal(page.all('a[data-press="acct.find"]').length, 0, 'its own browser follows no link: the PC opens it');
  assert.ok(page.all('button[data-press="acct.find"]').length > 0);
  await press('account-vatsim-signIn', 'acct.sign');
  assert.equal(sent.length, 0);
  assert.match(document.querySelector('.wl-dialog')!.textContent!, /Open on the PC\?/);
  end();
});

test('risk 3 and 9: the tablet changes the notifications and the look only, and asks the core for no PIN, backup, reset or app of its own', async () => {
  const snapshot = load('start-empty'), view = loadSetup('vamsys-done');
  const { page, holds, row, end } = await openSettings({ snapshot, holds: core(view, catalogueFor(view, snapshot.sessions)), lock: { here: 'pc' } });
  const own = page.all('.wl-page-settings [data-press^="set."], .wl-page-settings [data-press="update.press"]').map((e) => e.dataset.press);
  assert.deepEqual([...new Set(own)].sort(), ['set.bg.pick', 'set.chartsButton', 'set.look.motion', 'set.look.tips', 'set.notify', 'set.notify.samples', 'set.page', 'set.section', 'set.sections', 'set.theme', 'set.toLogbook']);
  for (const key of ['window-startWithWindows', 'window-onTop', 'window-closeToTray', 'window-keepAwake', 'notify-where', 'notify-sound', 'phone-on', 'pin', 'tablet-app', 'backup-on', 'waypoint-version', 'waypoint-appVersions', 'reset']) assert.ok(onlyOnPc(row(key)), key);
  assert.deepEqual([...new Set(holds.reads)].sort(), ['plugins', 'setup']);
  assert.equal(page.all('a[data-press="set.page"]').length, 0, 'its own browser follows no link: the PC opens it');
  end();
});
