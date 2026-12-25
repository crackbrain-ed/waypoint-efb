// The new pages register themselves, each with one line. What nobody registers is drawn by the page of today in the new frame.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import type { PageId } from '../page.ts';
import { close, source } from '../testing/dom.ts';
import { openLine } from '../testing/line.ts';
import { load } from '../testing/snapshots.ts';

after(close);
const { around, entryFor, gathered, pages, placeFor } = await source('/src/pages/registry.ts') as typeof import('./registry.ts');
const here = fileURLToPath(new URL('.', import.meta.url)), folders = readdirSync(here, { withFileTypes: true }).filter((e) => e.isDirectory()).map((e) => e.name);

test('risk 9: every folder with a page registers it, in one file of its own', () => {
  const withPage = folders.filter((f) => f !== 'around' && readdirSync(join(here, f)).some((n) => /Page\.tsx$/.test(n)));
  assert.ok(withPage.includes('fly'));
  for (const f of withPage) assert.ok(existsSync(join(here, f, 'page.ts')), `pages/${f}/page.ts`);
  assert.deepEqual(pages.map((e) => e.id), folders.filter((f) => existsSync(join(here, f, 'page.ts'))).sort());
  assert.equal(around.length, folders.includes('around') ? readdirSync(join(here, 'around')).filter((n) => /\.ts$/.test(n) && !n.endsWith('.test.ts')).length : 0);
  for (const f of withPage) assert.equal(readFileSync(join(here, f, 'page.ts'), 'utf8').split('\n').filter((l) => l && !/^(import|\/\/)/.test(l)).length, 1, `pages/${f}/page.ts is one line`);
});

test('risk 9: no id twice, and no page of today with two that stand for it', () => {
  const one = { id: 'one', shows: ['flight'] };
  assert.deepEqual(gathered({ a: { default: { id: 'two' } }, b: { default: one } }).map((e) => e.id), ['one', 'two']);
  assert.throws(() => gathered({ a: { default: one }, b: { default: { id: 'one' } } }), /one/);
  assert.throws(() => gathered({ a: { default: one }, b: { default: { id: 'two', shows: ['flight'] } } }), /page:flight/);
});

test('each page of today marks its place', () => {
  const marked = (['flight', 'start', 'firstRun', 'debrief', 'flows', 'logbook', 'settings'] as PageId[]).map((p) => placeFor(p, false));
  assert.deepEqual(marked, ['fly', 'fly', 'fly', 'fly', 'flows', 'logbook', 'settings']);
  assert.equal(placeFor('debrief', true), 'logbook');
});

test('risk 9: a page nobody registered is the page of today in the new frame', async () => {
  assert.equal(entryFor('flows'), null);
  const { page, end } = await openLine(load('vatsim-cruise'));
  const place = () => page.find('.wl-nav-rail__place[aria-current="page"]').textContent;
  assert.equal(place(), 'Fly');
  assert.equal(page.all('.wp-app').length, 0);
  // Settings and the Logbook have pages of their own: settings/SettingsPage.test.ts, logbook/.
  for (const name of ['Flows']) {
    page.click(page.button(name));
    assert.equal(place(), name);
    assert.equal(page.all('.wl-page-around__today .wp-app').length, 1, name);
    assert.equal(page.all('.wl-page-around__head .wl-header').length, 1, name);
    // The reset of the new styles would take the page of today apart.
    assert.equal(page.all('.wl-root .wp-app').length, 0, name);
  }
  page.click(page.button('Fly'));
  assert.equal(page.all('.wl-app-shell').length, 1);
  end();
});
