// Where the core's own sentences send the pilot: each place they name is there under that name, and holds what the sentence is about. A new
// sentence that names a place fails until it stands here with what it is about.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, window } from '../../testing/dom.ts';
import { openFlowsPage } from '../../testing/flowsLine.ts';
import { flowsViews } from '../../testing/flowsViews.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { allOpen, core, openSettings } from '../../testing/settings.ts';
import { load, loadInsights, loadSetup } from '../../testing/snapshots.ts';
import { literals, sources } from '../../../../../tools/report/words.mjs';

after(() => { window.close(); return close(); });

/** "Settings, Accounts", "Settings › Phone and tablet", "the Logbook, on Flights", "see Flows". "Windows Settings, System" is a place of Windows. */
const NAMED = /\b((?!(?<=Windows )Settings, System\b)Settings(?:,| ›) [A-Z][\w ]*|Logbook, on [A-Z]\w*|see [A-Z][a-z]+|(?:on|line) in Flows)/;
/** By how each begins; a value in it is an underscore. What it is about, and the place that has it. */
const about: [RegExp, string, string][] = [
  [/^_'s answer was not read\. Correct your _ ID/, 'Accounts', "the network's ID"], [/^Save your _ ID/, 'Accounts', "the network's ID"],
  [/^Add a _ key/, 'Accounts', 'the key'], [/^_ did not accept the key\./, 'Accounts', 'the key'], [/^Finish setup for this scenario/, 'Accounts', 'every account'], [/^Add it in/, 'Accounts', 'every account'],
  [/^Switch filing on in/, 'Flows', 'the switch of the filing'], [/^The _ plugin: remove it from/, 'Flows', "the client's plugin"],
  [/^Switch it on in/, 'Plugins', 'the switch of a plugin'],
  [/^Fly for several airlines\?/, 'Accounts', 'the airlines'], [/^--bind _ is refused/, 'Phone and tablet', 'the phone'],
  [/^Your _ ID is saved, but the imported history couldn't be removed/, 'Flights', 'the history'],
  [/^wayPoint's plugin isn't in _/, 'Flows', "the client's plugin"], [/^see Flows$/, 'Flows', 'the start of the apps'],
];
const place = (sentence: string) => NAMED.exec(sentence)![1].replace(/^(Settings(,| ›)|Logbook, on|see|(on|line) in) /, '').replace(/ (first|to compare.*|if it is wrong)$/, '');

test('no sentence of the core names a place that does not hold the field it is about', async () => {
  const all = Object.values(sources() as Record<string, string[]>).flat().flatMap((text) => literals(text) as string[]).map((s) => s.replaceAll('\uFFFC', '_')).filter((s) => NAMED.test(s));
  const said = [...new Set(all)], wrong = said.filter((s) => { const known = about.filter(([begins]) => begins.test(s)); return known.length !== 1 || known[0][1] !== place(s); });
  assert.deepEqual(wrong, []);
  for (const [begins] of about) assert.ok(said.some((s) => begins.test(s)), `${begins}: no sentence says it any more`);
  assert.equal(place('Save your _ ID in Settings, Plugins first.'), 'Plugins', 'the old place would be found');

  // Settings: what stands under each heading, with every row open.
  const view = { ...loadSetup('vamsys-done'), realWorld: { hasKey: true, last4: '9876', ceiling: 2000, left: 1500, last30Days: 500 } } as ReturnType<typeof loadSetup>;
  const snapshot = load('start-signed-out');
  snapshot.lists = { version: 'v1', at: 'read', airline: { name: 'Example Air', list: [{ id: '1', name: 'Example Air', prefix: 'XEA', current: true }, { id: '2', name: 'Example Wings', prefix: 'XWN', current: false }], switch: { at: 'idle' } } } as unknown as typeof snapshot.lists;
  const holds = core(view, undefined, snapshot), [one] = holds.catalogue.plugins;
  Object.assign(one, { use: { route: `/api/plugins/${one.id}/settings`, field: 'value', with: { key: 'use', version: 'v1' } } });
  const settings = await openSettings({ snapshot, holds });
  await allOpen(settings.page);
  const under = (title: string) => { const h = settings.page.all('.wl-page-settings h2').find((e) => e.textContent === title); assert.ok(h, title); return h.closest('section, .wl-row-group') ?? h.parentElement!; };
  const accounts = under('Accounts'), plugins = under('Plugins');
  for (const [what, selector] of [["the network's ID", '#account-vatsim-id'], ['the key', '[data-press="acct.key.remove"]'], ['the airlines', '[data-press="fly.airline.switch"]'], ['every account', '[data-press="acct.save"]']]) {
    assert.ok(accounts.querySelector(selector), `${what} stands in Accounts`);
    assert.equal(plugins.querySelectorAll(selector).length, 0, `${what} does not stand in Plugins`);
  }
  assert.ok(plugins.querySelector('[data-press="plg.use.plugin"]'), 'the switch of a plugin');
  assert.ok(under('Phone and tablet').querySelector('[data-press^="set.phone"]'), 'the phone');
  settings.end();

  const flows = await openFlowsPage(flowsViews.line());
  await flows.press('[data-step="connect"] [data-press="flows.step.open"]');
  assert.ok(flows.page.all(`[data-step="file"] [role="switch"]`).length, "the switch of the filing");
  assert.match(flows.page.text('[data-step="connect"]'), /plugin/, "the client's plugin");
  assert.ok(flows.page.all('[data-step="start"]').length, 'the start of the apps');
  flows.end();

  const logbook = await openLogbook({ told: load('vatsim-cruise'), insights: loadInsights('full-imported'), history: historyAt() }, 'Flights');
  assert.ok(logbook.page.all('[data-press="hist.ask"]').length, 'the history');
  logbook.end();
});
