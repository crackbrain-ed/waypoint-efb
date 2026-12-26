// The new pages register themselves, each with one line. What nobody registers would be drawn by the old page in the new frame.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { pageFor, type PageId } from '../page.ts';
import { ownEnded } from '../stage/debrief/flight.ts';
import { interrupted, interruptedOf } from '../stage/interrupted.ts';
import { stageModel } from '../stage/model.ts';
import type { Snapshot } from '../state.ts';
import { close, source } from '../testing/dom.ts';
import { openLine } from '../testing/line.ts';
import { loadInsights, ofToday } from '../testing/snapshots.ts';
import { answers } from '../testing/wire.ts';

after(close);
const { around, entryFor, gathered, pages, placeFor, places } = await source('/src/pages/registry.ts') as typeof import('./registry.ts');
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

test('risk 1: every address has a new page, and nothing the core tells leads to an old one', async () => {
  const every: Record<PageId, string> = { flight: 'fly', start: 'before', firstRun: 'first', debrief: 'debrief', flows: 'flows', logbook: 'logbook', settings: 'settings', events: 'events' };
  assert.deepEqual(Object.fromEntries((Object.keys(every) as PageId[]).map((p) => [p, entryFor(p)?.id])), every);
  assert.deepEqual(places.map(({ id }) => pages.some((e) => e.rail === id)), [true, true, true, true]);
  // The Logbook: each tab, what is one press away, and each section of Insights.
  const { tabFor } = await source('/src/pages/logbook/tab.ts') as typeof import('./logbook/tab.ts'), { homeFor, homeOrder, leftOfToday } = await source('/src/pages/logbook/homePart.ts') as typeof import('./logbook/homePart.ts');
  for (const tab of ['home', 'approach', 'logbook', 'you', 'aircraft', 'type', 'airports', 'airport', 'evenings'] as const) assert.ok(tabFor(tab), tab);
  for (const { id } of homeOrder) assert.ok(homeFor(id), id);
  assert.equal(leftOfToday(loadInsights('full-imported'), (tab) => !!tabFor(tab)), null);
  // A flight has a stage of its own, the question of an interrupted one, or its debrief; also once the core is lost.
  const seen = { stage: 0, resume: 0, debrief: 0, other: 0 };
  for (const [file, answer] of answers().live) for (const lost of [false, true]) {
    const told = answer as Snapshot;
    if (pageFor(told, null) !== 'flight') seen.other++;
    else if (interrupted(told)) { assert.ok(interruptedOf(told, { lost, last: null }), file); seen.resume++; }
    else if (ownEnded(told)) seen.debrief++;
    else { assert.ok(stageModel(told, { lost }).built, file); seen.stage++; }
  }
  assert.ok(seen.stage > 100 && seen.resume > 2 && seen.debrief > 10 && seen.other > 5, JSON.stringify(seen));
});

test('before the core has told anything there is the frame alone, nothing of an old page', async () => {
  const { page, end } = await openLine(null);
  assert.deepEqual([page.all('.wl-nav-rail').length, page.all('.wl-page-around__today > *').length], [1, 0]);
  end();
});

test('risk 9: a page nobody registered is the page of today in the new frame', async () => {
  assert.equal(entryFor('start', []), null);
  const { page, end } = await openLine(ofToday());
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Fly');
  assert.ok(page.all('.wl-page-around__today .wp-app').length > 0);
  assert.equal(page.all('.wl-page-around__head .wl-header').length, 1);
  // The reset of the new styles would take the page of today apart.
  assert.equal(page.all('.wl-root .wp-app').length, 0);
  end();
});
