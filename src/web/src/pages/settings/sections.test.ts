// The sections of Settings: every row is in one, every way into Settings opens the right one, and what a press does with the list, the focus and what was typed.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { OpenOnArrival } from '../../places.ts';
import { act, close, document, media, shownSection, source, window } from '../../testing/dom.ts';
import { allOpen, core, openSettings, tick } from '../../testing/settings.ts';
import { invented, settingsViews } from '../../testing/settingsViews.ts';
import { load, loadSetup } from '../../testing/snapshots.ts';

after(() => { window.close(); return close(); });
const { groups, LIST, sectionFor } = await source('/src/pages/settings/group.ts') as typeof import('./group.ts');
const NAMES = groups.flat().map((g) => g.name), entries = (page: { all: (s: string) => HTMLElement[] }) => page.all('.wl-sections__entry');
/** What the key of a row begins with, and the section the row belongs to. */
const BELONGS: [RegExp, string][] = [[/^account-|^kept-/, 'Accounts'], [/^plugin-|^own-/, 'Plugins'], [/^look-/, 'Look'], [/^window-/, 'Window'], [/^notify-/, 'Notifications'], [/^(phone|pin|tablet)(-|$)/, 'Phone and tablet'], [/^backup-/, 'Logbook'], [/^(waypoint|reset)(-|$)/, 'wayPoint']];

test('risk 1: every row of every view is in exactly one section, on the PC, on a tablet and on a phone', async () => {
  const strays = new Set<string>();
  for (const [name, make] of Object.entries(settingsViews)) for (const [device, phone] of [[false, false], [true, false], [true, true]] as const) {
    const { snapshot, view, catalogue, others } = make(), here = `${name} ${device} ${phone}`;
    media.phone = phone;
    const { page, section, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others }, lock: { here: device ? 'device' : 'pc' } });
    await allOpen(page);
    const rows = page.all('.wl-page-settings .wl-row'), seen = new Map<Element, string[]>();
    assert.ok(rows.length > 40, `${here}: ${rows.length} rows`);
    assert.deepEqual(entries(page).map((e) => e.textContent), ['Look', 'Window', 'Notifications', 'Accounts', 'Plugins', 'Phone and tablet', 'Logbook', 'wayPoint'], here);
    for (const one of NAMES) {
      section(one);
      assert.equal(shownSection(page), one, here);
      const there = page.all('.wl-sections__one:not([hidden]) .wl-row');
      assert.ok(there.length > 0, `${here}: nothing in ${one}`);
      for (const row of there) seen.set(row, [...(seen.get(row) ?? []), one]);
    }
    for (const row of page.all('.wl-page-settings .wl-row')) {
      const key = row.querySelector('.wl-row__name')!.id, label = `${here}: ${key} ${row.textContent!.slice(0, 40)}`, at = seen.get(row);
      assert.equal(at?.length, 1, label);
      const belongs = BELONGS.find(([start]) => start.test(key));
      if (belongs) assert.equal(at![0], belongs[1], label); else if (!row.closest('.wl-row__under')) strays.add(`${at![0]}: ${row.querySelector('.wl-row__name')!.textContent}`);
    }
    end();
  }
  media.phone = false;
  // The one row whose key does not say where it belongs.
  assert.deepEqual([...strays], ['Logbook: Bring in my Example Network history']);
});

/** Every way into Settings, by its file and its words in the code; with it what it opens and where. A new one is added here. */
const WAYS: Record<string, [opens: OpenOnArrival, section: string][]> = {
  "App.tsx: go('settings', { plugin: withRole('network') })": [[{ plugin: 'live' }, 'accounts']],
  "useFly.ts: go('settings', { plugin: 'vamsys' })": [[{ plugin: 'site' }, 'accounts']],
  "pages/flows/useApps.tsx: go('settings', plugin ? { plugin, switched } : undefined)": [[{ plugin: 'plans', switched: false }, 'accounts'], [{ plugin: 'live', switched: true }, 'plugins']],
  "pages/fly/Dispatch.tsx: go('settings', { plugin: b.args.plugin as string })": [[{ plugin: 'live' }, 'accounts'], [{ plugin: 'load' }, 'plugins']],
  "pages/fly/More.tsx: go('settings', { plugin: withRole('realFlights'), refused: true })": [[{ plugin: 'real', refused: true }, 'accounts']],
  "pages/fly/useBefore.ts: go('settings', { plugin, ...(form.case?.id !== 'account' && { switched: true }) })": [[{ plugin: 'live' }, 'accounts'], [{ plugin: 'live', switched: true }, 'plugins']],
  "pages/fly/useEventsPage.ts: go('settings', { plugin })": [[{ plugin: 'site' }, 'accounts']],
  "pages/fly/useEventsPage.ts: go('settings', { plugin, switched: true })": [[{ plugin: 'site', switched: true }, 'plugins']],
  "pages/settings/Look.tsx: lead({ group: 'plugins', plugin: args.plugin as string })": [],
  "pages/settings/useRows.tsx: lead({ group: 'accounts', plugin })": [],
  "pages/settings/useRows.tsx: lead({ group: 'plugins', plugin })": [],
};
/** From `go(` to the bracket that closes it. */
const call = (text: string, at: number) => { let deep = 0, i = text.indexOf('(', at); do { deep += text[i] === '(' ? 1 : text[i] === ')' ? -1 : 0; i++; } while (deep); return text.slice(at, i); };

test('risk 2: every way into Settings in the code is in the list, and opens the section of its row', () => {
  const src = new URL('../../', import.meta.url), found: string[] = [];
  for (const name of (readdirSync(src, { recursive: true }) as string[]).map((f) => f.replaceAll('\\', '/')).filter((f) => /\.tsx?$/.test(f) && !/\.test\.|^testing\/|^ui\/gallery\//.test(f))) {
    const text = readFileSync(new URL(name, src), 'utf8');
    for (const { index } of text.matchAll(/\b\w+\(\s*(?:'settings'\s*[,)]|\{ group: ')/g)) found.push(`${name}: ${call(text, index)}`);
    // Nobody makes the page or the place in another way.
    assert.ok(!/setView\('settings'\)/.test(text), name);
  }
  assert.deepEqual(found.sort(), Object.keys(WAYS).sort());
  const { plugins } = invented();
  for (const [way, cases] of Object.entries(WAYS)) for (const [opens, section] of cases) {
    assert.ok(LIST.flat().includes(section as never));
    assert.equal(sectionFor(opens, plugins), section, `${way} ${JSON.stringify(opens)}`);
  }
});

test('the first section is there at first; the one chosen last is there again after another page, on the PC beside the list', async () => {
  const { page, section, end } = await openSettings();
  assert.equal(shownSection(page), 'Look');
  section('Plugins');
  assert.deepEqual([shownSection(page), document.activeElement!.textContent, entries(page).filter((e) => e.getAttribute('aria-current') === 'true').map((e) => e.textContent)], ['Plugins', 'Plugins', ['Plugins']]);
  page.click(page.button('Fly'));
  await tick();
  page.click(page.button('Settings'));
  for (let i = 0; i < 300 && !page.all('.wl-page-settings').length; i++) await tick();
  assert.equal(shownSection(page), 'Plugins');
  end();
});

test('a phone opens on the list, a press opens the section, and the way back and Settings in the bar bring the list again', async () => {
  media.phone = true;
  try {
    const { page, section, end } = await openSettings({ lock: { here: 'device' } }), open = () => page.find('.wl-sections').hasAttribute('data-open');
    assert.deepEqual([open(), entries(page).filter((e) => e.hasAttribute('aria-current')).length], [false, 0]);
    section('Logbook');
    assert.deepEqual([open(), shownSection(page), document.activeElement!.textContent], [true, 'Logbook', 'Logbook']);
    page.click(page.find('.wl-sections__one:not([hidden]) [data-press="set.sections"]'));
    assert.deepEqual([open(), document.activeElement!.textContent], [false, 'Logbook']);
    section('Window');
    page.click(page.button('Settings'));
    await tick();
    assert.equal(open(), false);
    end();
  } finally { media.phone = false; }
});

test('what was typed and not saved is still there after another section', async () => {
  const { page, section, type, press, row, sent, end } = await openSettings({ snapshot: load('start-empty'), holds: core(loadSetup('vamsys-done'), invented()) });
  section('Accounts');
  await press('account-plans', 'acct.open');
  type('account-plans-identity', 'half-typed');
  section('Look');
  assert.equal(shownSection(page), 'Look');
  section('Accounts');
  assert.equal(row('account-plans-identity').querySelector('input')!.value, 'half-typed');
  assert.equal(sent.filter((s) => /simbrief/.test(s.url)).length, 0);
  end();
});

test('a word that leads to another row opens its section, with the focus on the row', async () => {
  const { page, section, press, end } = await openSettings({ snapshot: load('start-empty'), holds: core(loadSetup('vamsys-done'), invented()) });
  section('Plugins');
  await press('plugin-plans', 'plg.toAccount');
  assert.deepEqual([shownSection(page), document.activeElement!.id], ['Accounts', 'account-plans']);
  await act(async () => {});
  end();
});
