// The sections of Settings: every row is in one, every way into Settings opens the right one, and what a press does with the list, the focus and what was typed.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { OpenOnArrival } from '../../places.ts';
import { act, close, document, media, shownSection, source, window } from '../../testing/dom.ts';
import { until } from '../../testing/line.ts';
import { allOpen, core, openSettings, tick } from '../../testing/settings.ts';
import { invented, settingsViews } from '../../testing/settingsViews.ts';
import { load, loadSetup } from '../../testing/snapshots.ts';

after(() => { window.close(); return close(); });
const { groups, LIST, sectionFor } = await source('/src/pages/settings/group.ts') as typeof import('./group.ts');
const NAMES = groups.flat().map((g) => g.name), entries = (page: { all: (s: string) => HTMLElement[] }) => page.all('.wl-sections__entry');
/**
 * The rows of each section, as Settings had them when it was one page. It is written down here on purpose: a row that is dropped, moved
 * or new fails until this list says so. In brackets what is no row with a name: pictures, links and paragraphs.
 */
const ROWS: Record<string, string> = {
  Look: 'look-name look-theme look-behind (look-pictures) look-motion look-tips look-charts',
  Window: 'window-startWithWindows window-onTop window-closeToTray window-keepAwake',
  Notifications: 'notify-where notify-test notify-needsYou notify-countdown notify-flightDone notify-updates notify-sound notify-atcAhead notify-atcOnline notify-atcMessages notify-pilotMessages notify-offVatsim notify-away notify-landing notify-topOfDescent notify-arrivalChanged notify-standReady notify-wrongAltimeter notify-samples (notify-foot)',
  Accounts: 'account-site account-plans account-live account-real',
  Plugins: 'plugin-site plugin-plans plugin-live plugin-real plugin-sky plugin-load plugin-track plugin-wx plugin-chat plugin-xtwn plugin-own-xjet plugin-yours.2 own-profiles',
  'Phone and tablet': 'phone-on pin tablet-app',
  Logbook: 'backup-on backup-folder history',
  wayPoint: 'waypoint-version waypoint-appVersions waypoint-report reset-settings reset-everything (reset-never) (waypoint-pages) (waypoint-legal)',
};
/** What a phone and a tablet have in their place. Where several rows are changed on the PC only, the line that says so stands over them. */
const OVER = '(over)', ON_DEVICE: Record<string, string> = {
  Look: ROWS.Look.replace('look-name ', ''), 'Phone and tablet': `${OVER} phone-on pin`,
  Notifications: `${OVER} ${ROWS.Notifications.replace('notify-test ', '')}`,
  ...Object.fromEntries(['Window', 'Plugins', 'wayPoint'].map((name) => [name, `${OVER} ${ROWS[name]}`])),
};
/** What a view has in their place. */
const KEPT = { Accounts: `${ROWS.Accounts} kept-gone` }, IN_VIEW: Record<string, Record<string, string>> = {
  keys: KEPT, keysOnDevice: { Accounts: `${OVER} ${KEPT.Accounts}` }, kept: KEPT,
  phone: { 'Phone and tablet': 'phone-on phone-address phone-pick phone-firewall phone-devices pin pin-after tablet-app' },
  pin: { 'Phone and tablet': 'phone-on pin pin-after tablet-app' },
  phoneOnDevice: { 'Phone and tablet': `${OVER} phone-on phone-address pin pin-after` },
  logbook: { Logbook: 'backup-on backup-notice backup-upgrade backup-folder history' },
};
/** The rows under the open ones, by the key each stands under. */
const UNDER = 'account-site-site account-site-signIn account-plans-identity account-plans-signIn account-plans-browser account-live-id account-live-signIn account-real-key account-real-ceiling plugin-site-bookForMe plugin-site-tracker plugin-wx-startClose plugin-xtwn-reads';

test('risk 1: every row Settings had is in its section and nowhere else, in its order, on the PC, on a tablet and on a phone', async () => {
  const expected = (rows: string) => rows.split(' ').map((key) => (key.startsWith('(') ? '' : key));
  try {
    for (const [name, make] of Object.entries(settingsViews)) for (const phone of make().device ? [false, true] : [false]) {
      const { snapshot, view, catalogue, others, device } = make(), here = `${name} ${device ? 'device' : 'pc'} ${phone}`;
      media.phone = phone;
      const { page, section, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others }, lock: { here: device ? 'device' : 'pc', pinSet: others.pin.pinSet } });
      await allOpen(page);
      assert.deepEqual(entries(page).map((e) => e.textContent), Object.keys(ROWS), here);
      const all = page.all('.wl-page-settings li').filter((li) => !li.closest('.wl-sections__list')), seen = new Set<Element>();
      for (const [one, rows] of Object.entries({ ...ROWS, ...(device && ON_DEVICE), ...IN_VIEW[name] })) {
        section(one);
        assert.equal(shownSection(page), one, here);
        const top = page.all('.wl-sections__one:not([hidden]) .wl-row-group > ul > li, .wl-sections__one:not([hidden]) .wl-row-group > div > ul > li');
        assert.deepEqual(top.map((li) => (li.matches('.wl-row') ? li.querySelector('.wl-row__name')!.id : '')), expected(rows), `${here}: ${one}`);
        for (const li of page.all('.wl-sections__one:not([hidden]) li')) { assert.ok(!seen.has(li), `${here}: twice`); seen.add(li); }
      }
      assert.equal(seen.size, all.length, `${here}: a row is in no section`);
      if (name === 'accounts') assert.equal(page.all('.wl-row__under .wl-row__name').map((e) => e.id).join(' '), UNDER, here);
      end();
    }
  } finally { media.phone = false; }
});

/** Every way into Settings, by its file and its words in the code; with it what it opens and where. A new one is added here. */
const WAYS: Record<string, [opens: OpenOnArrival, section: string][]> = {
  "App.tsx: go('settings', { plugin: withRole('network') })": [[{ plugin: 'live' }, 'accounts']],
  "App.tsx: hop('settings', open.plugin)": [[{ plugin: 'live' }, 'accounts'], [{ plugin: 'gone' }, 'plugins']],
  "useFly.ts: go('settings', { plugin: 'vamsys' })": [[{ plugin: 'site' }, 'accounts']],
  "pages/around/Lines.tsx: goTo('settings', plugin ? { plugin, ...(section === 'plugins' && { switched: true, details: true }) } : { section })": [[{ plugin: 'live' }, 'accounts'], [{ plugin: 'live', switched: true, details: true }, 'plugins'], [{ section: 'phone' }, 'phone']],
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
  await until(() => page.all('.wl-page-settings').length);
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

test('after a press in the list the focus is on the name of the section, and after a dialog on the press that opened it', async () => {
  const { snapshot, view, catalogue, others } = settingsViews.keys(), { page, section, press, control, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others } }), dialog = () => document.querySelector('.wl-dialog');
  section('Accounts');
  await press('account-real', 'acct.open');
  for (const [name, key, id, text] of [
    ['wayPoint', 'waypoint-report', 'report.open', 'Report a problem'], ['wayPoint', 'waypoint-report', 'report.open', 'Suggest an improvement'],
    ['wayPoint', 'reset-settings', 'set.reset.open'], ['wayPoint', 'reset-everything', 'set.reset.open'], ['Accounts', 'account-real-key-saved', 'acct.key.remove'],
  ] as const) {
    section(name);
    assert.ok(document.activeElement === page.find('.wl-sections__one:not([hidden]) .wl-sections__title'), name);
    const opener = control(key, id, text as string | undefined)!;
    opener.focus();
    page.click(opener);
    await until(dialog);
    assert.ok(dialog()!.contains(document.activeElement), key);
    page.key('Escape');
    assert.ok(!dialog(), key);
    assert.ok(document.activeElement === opener, `${key}: the focus goes back`);
  }
  end();
});

test('"Show the setting" about a damaged file opens the place of what is off, and sends nothing', async () => {
  const snapshot = load('start-empty'), holds = core(loadSetup('vamsys-done'), invented());
  for (const [leftOff, section, shows] of [
    [{ name: 'Example switch', section: 'plugins', plugin: 'plans' }, 'Plugins', '[aria-expanded="true"][data-press="plg.details"]'], [{ name: 'Example switch', section: 'accounts', plugin: 'plans' }, 'Accounts', '#account-plans'],
    [{ name: 'Example switch', section: 'phone' }, 'Phone and tablet', '#phone-on'],
  ] as const) {
    const { page, sent, end } = await openSettings({ snapshot: { ...snapshot, leftOff: [leftOff] }, holds });
    sent.length = 0;
    page.click(page.find('[data-press="set.leftOff.show"]'));
    await tick();
    assert.deepEqual([shownSection(page), !!page.find('.wl-sections__one:not([hidden])').querySelector(shows), sent.length], [section, true, 0]);
    end();
  }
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
