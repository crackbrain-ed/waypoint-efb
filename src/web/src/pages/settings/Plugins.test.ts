// Plugins on the Settings page: what the rows say, what a switch does, and where a press leads. The page is whole; the core is the test's.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Plugin, PluginCatalogue, PluginSetting, Snapshot } from '../../state.ts';
import { act, close, document, shownSection, source, window } from '../../testing/dom.ts';
import { catalogueFor, ownProfiles } from '../../testing/plugins.ts';
import { until } from '../../testing/line.ts';
import { allOpen, core, onlyOnPc, openSettings, tick } from '../../testing/settings.ts';
import { load, loadSetup } from '../../testing/snapshots.ts';

// A test that fails leaves its page open, and with it the clock of the page.
after(() => { window.close(); return close(); });
const TAG = '<img src=x onerror=alert(1)>';
const full = (more = {}) => ({ ...loadSetup('vamsys-done'), ...more }) as ReturnType<typeof loadSetup>;
const use = (id: string, version = 'v1') => ({ route: `/api/plugins/${id}/settings`, field: 'value', with: { key: 'use', version } });
const plugin = (more: Partial<Plugin> & { id: string }): Plugin => ({ name: more.id, group: 'networks', icon: 'globe', benefit: 'What it gives.', state: 'on', reason: null, version: '1.0.14', ...more }) as Plugin;
const of = (...plugins: Plugin[]): PluginCatalogue => ({ plugins });
const refuse = (message: string) => ({ error: { code: 'refused', message } });
/** The shipped catalogue with a switch at each service, as the core gives it on the PC. */
const switches = (view = full(), device = false) => { const c = catalogueFor(view, undefined, device); if (!device) for (const p of c.plugins) if (p.ticked === undefined) p.use = use(p.id); return c; };
const show = (...plugins: Plugin[]) => openSettings({ holds: core(full(), of(...plugins)) });
const toggle = (row: HTMLElement) => row.querySelector('[role="switch"]');
const checked = (row: HTMLElement) => toggle(row)?.getAttribute('aria-checked') ?? null;
const rowsIn = (page: Awaited<ReturnType<typeof show>>['page']) => page.all('[data-v="plg.rows"] .wl-row');

test('F7.4: the groups and rows are the catalogue\'s, in its order, each with its versions, what it gives and a switch', async () => {
  const { page, row, end } = await openSettings({ holds: core(full(), switches()) });
  assert.deepEqual(page.all('[data-v="plg.rows"] h3').map((h) => h.textContent), ['Networks', 'Apps on this PC', 'Aircraft']);
  assert.equal(page.text('[data-v="plg.rows"] .wl-row-group__note'), 'The online services wayPoint works with.');
  assert.deepEqual(rowsIn(page).map((r) => r.querySelector('.wl-row__name')!.textContent), [...switches().plugins.map((p) => p.name), 'Your own profiles are files in one folder']);
  assert.match(row('plugin-gsx').textContent!, /^GSX1\.2\.3Boarding, refuelling and pushback progress\.plugin 1\.0\.0$/);
  assert.equal(rowsIn(page).filter((r) => toggle(r)).length, switches().plugins.length);
  assert.match(row('plugin-charts').textContent!, /"Show the Charts button" is in Look\./);
  end();
  const other = await show(plugin({ id: 'b', group: 'aircraft' }), plugin({ id: 'a', group: 'something-new' as Plugin['group'] }));
  assert.deepEqual(other.page.all('[data-v="plg.rows"] h3').map((h) => h.textContent), ['Aircraft', 'Other plugins']);
  other.end();
});

test('each state has its word, and one that failed says why and what wayPoint does meanwhile', async () => {
  const { text, row, end } = await show(...(['on', 'off', 'notFound', 'notSetUp', 'signInNeeded', 'failed', 'notUsed'] as const).map((state) => plugin({ id: state, state, reason: state === 'failed' ? 'It stopped answering.' : state === 'notUsed' ? 'Its file can not be read.' : null })));
  const word = (id: string) => row(`plugin-${id}`).querySelector('.wl-row__state')!.textContent;
  assert.deepEqual(['on', 'off', 'notFound', 'notSetUp', 'signInNeeded', 'failed', 'notUsed'].map(word), ['On', 'Off', 'Not found on this PC', 'Not set up', 'Sign-in needed', 'Not working', 'Not used']);
  assert.match(text('plugin-failed'), /It stopped answering\. Its values are not known\.(?! )/, 'no step is its own');
  assert.match(text('plugin-notUsed'), /Its file can not be read\./);
  end();
  const planner = await show(plugin({ id: 'simbrief', state: 'failed', reason: 'It stopped answering.' }));
  assert.match(planner.text('plugin-simbrief'), /It stopped answering\. Its values are not known; its step asks you\./);
  planner.end();
});

test('off, a row says in the catalogue\'s words what is then the pilot\'s, each of several; on, it says what it gives', async () => {
  const away = (id: string, whenOff: string) => plugin({ id, state: 'off', isOff: true, whenOff, use: use(id) });
  const { text, row, end } = await show(away('one', 'You file it yourself.'), away('two', 'It can still be connected. You do that yourself.'), plugin({ id: 'three', use: use('three') }));
  assert.deepEqual([text('plugin-one'), text('plugin-two'), text('plugin-three')], ['oneOff. You file it yourself.plugin 1.0.14', 'twoOff. It can still be connected. You do that yourself.plugin 1.0.14', 'threeWhat it gives.plugin 1.0.14']);
  assert.deepEqual(['one', 'two', 'three'].map((id) => checked(row(`plugin-${id}`))), ['false', 'false', 'true']);
  end();
});

test('PL5: one that needs another keeps its own tick, says which one, and the words lead to that row', async () => {
  const { press, row, sent, end } = await show(plugin({ id: 'net', name: 'Example Net', state: 'off', isOff: true, use: use('net') }), plugin({ id: 'client', group: 'apps', ticked: true, state: 'off', reason: 'needs Example Net' }), plugin({ id: 'other', state: 'off', reason: 'needs Example Net', use: use('other') }));
  assert.deepEqual([checked(row('plugin-client')), checked(row('plugin-other')), checked(row('plugin-net'))], ['true', 'true', 'false']);
  await press('plugin-client', 'plg.toPlugins');
  assert.equal(document.activeElement!.id, 'plugin-net');
  assert.deepEqual(sent, []);
  end();
});

test('F7.5: not set up, a sign-in and a missing key lead to the account, which opens with the focus on its name', async () => {
  const holds = core(full({ identifier: null, simbrief: 'none', proof: null }), undefined, { ...load('start-empty'), sessions: { vatsim: 'signedOut' } });
  const { page, press, row, end } = await openSettings({ holds });
  for (const [id, words] of [['simbrief', 'Not set up'], ['vatsim', 'Sign-in needed'], ['fr24', 'Add key']]) {
    assert.equal(row(`plugin-${id}`).querySelector('[data-press="plg.toAccount"]')!.textContent, words);
    await press(`plugin-${id}`, 'plg.toAccount');
    assert.deepEqual([document.activeElement!.id, shownSection(page)], [`account-${id}`, 'Accounts']);
    assert.ok(row(`account-${id}`).querySelector('.wl-row__under'), id);
  }
  end();
});

test('risk 6: a switch shows only what the core has said: it works until the answer, and a refusal leaves the old state and says why', async () => {
  const one = (on: boolean, version: string) => plugin({ id: 'one', use: use('one', version), ...(on ? {} : { state: 'off', isOff: true }) }), { press, sent, row, holds, page, end } = await show(one(true, 'A1'));
  await press('plugin-one', 'plg.use.plugin');
  assert.deepEqual([checked(row('plugin-one')), toggle(row('plugin-one'))!.getAttribute('aria-busy')], ['true', 'true']);
  await press('plugin-one', 'plg.use.plugin');
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/plugins/one/settings', { key: 'use', version: 'A1', value: false }]], 'a second press while it works sends nothing');
  await sent.shift()!.answer(refuse('Your settings could not be saved.'), 500);
  await tick();
  assert.deepEqual([checked(row('plugin-one')), toggle(row('plugin-one'))!.getAttribute('aria-busy')], ['true', null]);
  assert.match(row('plugin-one').textContent!, /Your settings could not be saved\./);
  await press('plugin-one', 'plg.use.plugin');
  assert.doesNotMatch(row('plugin-one').textContent!, /could not be saved/, 'the next press takes the old refusal away');
  holds.catalogue = of(one(false, 'A2'));
  await sent.shift()!.answer({ plugins: [] });
  await tick();
  assert.equal(checked(row('plugin-one')), 'false');
  await press('plugin-one', 'plg.use.plugin');
  assert.deepEqual(sent[0].body, { key: 'use', version: 'A2', value: true });
  // Done, says the core, and holds the same: the switch does not claim more.
  await sent.shift()!.answer({ plugins: [] });
  await tick();
  assert.equal(checked(row('plugin-one')), 'false');
  assert.equal(page.all('[aria-busy="true"]').length, 0);
  end();
});

/** Each reading of `what` waits here for its answer. */
function hold<What extends 'view' | 'catalogue'>(holds: ReturnType<typeof core>, what: What) {
  const waits: ((now: unknown) => Promise<void>)[] = [];
  Object.defineProperty(holds, what, { configurable: true, get: () => new Promise((ok) => { waits.push(async (now) => { ok(now); await tick(); }); }) });
  return waits;
}

test('risk 6: a reading that another one overtakes does not end the work of a switch; it ends with an answer newer than the change', async () => {
  const one = (on: boolean) => of(plugin({ id: 'one', ...(on ? {} : { state: 'off', isOff: true }), use: use('one', on ? 'v1' : 'v2') }));
  const s = load('start-empty'), holds = core(full(), one(true)), { page, press, sent, row, end } = await openSettings({ snapshot: s, holds });
  const works = () => toggle(row('plugin-one'))!.getAttribute('aria-busy') === 'true';
  await press('plugin-one', 'plg.use.plugin');
  const waits = hold(holds, 'catalogue');
  await sent[0].answer({});
  await tick();
  assert.equal(waits.length, 1);
  page.update({ ...s, sessions: { vatsim: 'signedIn' } });
  await tick();
  assert.equal(waits.length, 2, 'a sign-in that changed reads the plugins once more');
  await waits[0](one(false));
  assert.deepEqual([checked(row('plugin-one')), works()], ['true', true], 'the older answer counts no more, and the newer one is not there');
  await waits[1](one(false));
  assert.deepEqual([checked(row('plugin-one')), works()], ['false', false]);
  end();
});

test('risk 6: a setup that was asked for before the change does not bring the old state back', async () => {
  const view = full(), tools = view.tools.map((t) => ({ ...t, found: true, ticked: true }));
  const s = load('start-empty'), before = { ...view, tools }, after = { ...view, version: 'v2', tools: tools.map((t) => (t.id === 'gsx' ? { ...t, ticked: false } : t)) };
  const holds = core(before), { page, press, sent, row, end } = await openSettings({ snapshot: s, holds });
  const waits = hold(holds, 'view');
  page.update({ ...s, plugins: [{ id: 'gsx', on: true }] } as unknown as Snapshot);
  await tick();
  assert.equal(waits.length, 1);
  await press('plugin-gsx', 'plg.use.app');
  holds.catalogue = core(after).catalogue;
  await sent.shift()!.answer(after);
  await tick();
  await waits[0](before);
  assert.equal(checked(row('plugin-gsx')), 'false');
  await press('plugin-vpilot', 'plg.use.app');
  assert.equal((sent[0].body as { version: string }).version, 'v2');
  end();
});

test('risk 6: without an answer the switch stays as it was, and one that failed can be switched off', async () => {
  const { press, sent, row, end } = await show(plugin({ id: 'one', state: 'failed', reason: 'It stopped answering.', use: use('one') }));
  assert.equal(checked(row('plugin-one')), 'true');
  await press('plugin-one', 'plg.use.plugin');
  assert.deepEqual(sent[0].body, { key: 'use', version: 'v1', value: false });
  await act(async () => { await sent[0].answer({}, 502); });
  await tick();
  assert.equal(checked(row('plugin-one')), 'true');
  assert.ok(row('plugin-one').querySelector('[data-tone="caution"][role="status"]')!.textContent);
  end();
});

test('risk 6: with settings that can\'t be read no switch is drawn and nothing is claimed', async () => {
  const snapshot = load('start-empty'), why = "Example is not used while your settings are not read.";
  snapshot.plugins = [{ id: 'gsx', on: false, reason: why }] as unknown as Snapshot['plugins'];
  const { page, text, sent, end } = await openSettings({ snapshot, holds: core(full(), switches()) });
  await allOpen(page);
  assert.equal(page.all(':is([data-v="acct.rows"], [data-v="plg.rows"]) :is([role="switch"], input)').length, 0);
  assert.match(text('plugin-gsx'), /Switch not read/);
  assert.match(text('notify-where'), /Not read/);
  for (const key of ['window-startWithWindows', 'window-onTop', 'window-closeToTray', 'window-keepAwake', 'notify-sound', 'notify-needsYou', 'notify-wrongAltimeter']) assert.match(text(key), /Switch not read/, key);
  assert.equal(page.all('[data-press="set.notify"], [data-press="set.notify.sound"], [data-press^="set.window"]').length, 0);
  assert.match(text('account-vatsim'), /^VATSIMAccount not read$/);
  assert.deepEqual(sent, []);
  end();
  const phone = await openSettings({ snapshot, holds: core(full(), switches()), lock: { here: 'device', pinSet: true } });
  await allOpen(phone.page);
  assert.match(phone.text('notify-where'), /Not read/);
  phone.end();
  // The wait for another plugin is no such fault.
  const waits = load('start-empty');
  waits.plugins = [{ id: 'gsx', on: false, reason: 'needs VATSIM' }] as unknown as Snapshot['plugins'];
  const fine = await openSettings({ snapshot: waits, holds: core(full(), switches()) });
  assert.ok(toggle(fine.row('plugin-gsx')));
  fine.end();
});

test('an app\'s switch sends the whole list with this one changed; two after each other keep both; one that is gone can be switched off', async () => {
  const view = full(), tools = view.tools.map((t) => ({ ...t, found: true, ticked: true }));
  tools.find((t) => t.id === 'any2gsx')!.found = false;
  const holds = core({ ...view, tools }), all = tools.map((t) => t.id), { press, sent, row, end } = await openSettings({ holds });
  await press('plugin-gsx', 'plg.use.app');
  await press('plugin-vpilot', 'plg.use.app');
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/setup/tools', { version: view.version, ticked: all.filter((id) => id !== 'gsx') }]]);
  const after = { ...view, version: 'v2', tools: tools.map((t) => (t.id === 'gsx' ? { ...t, ticked: false } : t)) };
  Object.assign(holds, core(after));
  await sent.shift()!.answer(after);
  for (let i = 0; i < 4; i++) await tick();
  assert.deepEqual(sent[0].body, { version: 'v2', ticked: all.filter((id) => id !== 'gsx' && id !== 'vpilot') });
  assert.equal(checked(row('plugin-gsx')), 'false');
  assert.match(row('plugin-any2gsx').textContent!, /Not found on this PC/);
  assert.equal(checked(row('plugin-any2gsx')), 'true');
  end();
  const none = await openSettings({ holds: core({ ...view, tools: tools.map((t) => (t.found ? t : { ...t, ticked: false })) }) });
  assert.equal(toggle(none.row('plugin-any2gsx')), null, 'neither there nor ticked: nothing to press');
  none.end();
});

test('risk 3: a plugin is a plain switch read "Use", never the step control of Flows; what wayPoint does there is words and a way to Flows', async () => {
  const { page, row, press, end } = await openSettings({ holds: core(full(), switches()) });
  await allOpen(page);
  const drawn = page.all('[data-v="plg.rows"] [role="switch"]');
  assert.ok(drawn.length > 10 && drawn.every((s) => /^Use \S/.test(s.getAttribute('aria-label')!) && s.matches('button.wl-switch')));
  assert.equal(page.all('[data-v="plg.rows"] .wl-row__under [role="switch"], [data-press^="flows."]').length, 0);
  assert.match(row('plugin-vatsim-fileForMe').textContent!, /^File the plan for me(On|Off)See Flows$/);
  await press('plugin-vatsim-fileForMe', 'plg.toFlows');
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Flows');
  end();
});

test('Tracker and Client lead to the row of that plugin, and "Start and order" to Flows', async () => {
  const { page, press, end } = await openSettings({ holds: core(full(), switches()) });
  await allOpen(page);
  await press('plugin-vatsim-client', 'plg.toPlugins');
  assert.equal(document.activeElement!.id, 'plugin-vpilot');
  await press('plugin-vamsys-tracker', 'plg.toPlugins');
  assert.equal(document.activeElement!.id, 'plugin-pegasus');
  page.click(page.button('Start and order: Flows'));
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Flows');
  end();
});

test('risk 4: every route has one control, and every control a name of its own', async () => {
  const view = full({ realWorld: { hasKey: true, last4: '9876', ceiling: 2000 } }), { page, press, sent, type, holds, end } = await openSettings({ holds: core(view, switches(view)) });
  await allOpen(page);
  for (const s of sent.splice(0)) await s.answer(holds.view);
  await tick();
  const seen: string[] = [];
  const controls = page.all('.wl-page-settings button[data-press]').filter((b) => /^(acct\.(save|browser|sign|key)|plg\.use)/.test(b.dataset.press!)).map((b) => [b.closest('.wl-row')!.querySelector('.wl-row__name')!.id, b.dataset.press!] as const);
  for (const [row, id] of controls) {
    if (/save|limit/.test(id)) type(row, id === 'acct.key.limit' ? '3000' : row.includes('vatsim') ? '9000002' : 'https://example.test');
    await press(row, id);
    if (id === 'acct.key.remove') { page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].at(-1)!); await tick(); }
    const { url, body, answer } = sent.pop()!;
    seen.push(url === '/api/setup/tools' ? `${url} ${row}` : `${url} ${JSON.stringify((body as { key?: string }).key ?? '')}`);
    await answer(holds.view);
    await tick();
  }
  assert.deepEqual(seen.filter((r, i) => seen.indexOf(r) !== i), []);
  for (const route of ['airline', 'simbrief', 'simbrief/browser', 'vatsim', 'fr24', 'fr24/remove', 'fr24-ceiling', 'fr24/usage']) assert.ok(seen.some((r) => r.startsWith(`/api/setup/${route} `)), route);
  const names = page.all('.wl-page-settings [data-press]').filter((c) => c.tagName !== 'INPUT').map((c) => c.getAttribute('aria-label') ?? c.querySelector('.wl-said')?.textContent ?? c.textContent);
  assert.deepEqual(names.filter((n, i) => !n || names.indexOf(n) !== i), []);
  end();
});

test('V1f.26: a missing key is called the same in Plugins and in Accounts; on a device, where none can be added, the word says how it stands', async () => {
  const holds = core(full({ identifier: null, simbrief: 'none', proof: null })), word = (at: Awaited<ReturnType<typeof openSettings>>) => at.row('plugin-fr24').querySelector('[data-press="plg.toAccount"]')!.textContent;
  const pc = await openSettings({ holds });
  assert.deepEqual([word(pc), pc.row('account-fr24').querySelector('[data-press="acct.open"]')!.textContent], ['Add key', 'Add key']);
  pc.end();
  const phone = await openSettings({ holds, lock: { here: 'device' } });
  assert.equal(word(phone), 'No key');
  await phone.press('plugin-fr24', 'plg.toAccount');
  assert.match(phone.text('account-fr24'), /No key/);
  phone.end();
});

test('risk 5: on a device no service, profile or key can be switched, and it says where; an app\'s tick can', async () => {
  const view = full(), catalogue = switches(view, true);
  catalogue.plugins.push(...ownProfiles(true));
  const { page, row, press, sent, end } = await openSettings({ holds: core(view, catalogue), lock: { here: 'device' } });
  await allOpen(page);
  for (const p of catalogue.plugins) {
    if (p.ticked !== undefined) assert.ok(toggle(row(`plugin-${p.id}`)), p.id);
    else {
      assert.equal(toggle(row(`plugin-${p.id}`)), null, p.id);
      if (p.state !== 'notUsed') assert.ok(onlyOnPc(row(`plugin-${p.id}`)), p.id);
    }
  }
  assert.ok(onlyOnPc(row('own-profiles')));
  assert.equal(page.all('[data-press="plg.folder"], [data-press="plg.use.plugin"]').length, 0);
  await press('plugin-gsx', 'plg.use.app');
  assert.equal(sent.at(-1)!.url, '/api/setup/tools');
  end();
  // Even with a switch in the catalogue, which a core never gives a device.
  const odd = await openSettings({ holds: core(view, switches(view)), lock: { here: 'device' } });
  assert.equal(odd.page.all('[data-press="plg.use.plugin"]').length, 0);
  odd.end();
});

test('F7.7: the pilot\'s own profiles say Yours, have a switch each, say why one is not used, and the folder is a press', async () => {
  const { row, text, press, page, section, sent, holds, end } = await show(plugin({ id: 'known', group: 'aircraft', use: use('known') }), ...ownProfiles());
  assert.deepEqual(['example-xtwn', 'example-xjet', 'yours.3'].map((id) => [row(`plugin-${id}`).querySelector('.wl-row__state')!.textContent, checked(row(`plugin-${id}`))]), [['Yours', 'false'], ['Yours', 'true'], ['Yours, not used', null]]);
  assert.match(text('plugin-yours.3'), /It has a field wayPoint doesn't know\./);
  await press('plugin-example-xtwn', 'plg.details');
  assert.match(text('plugin-example-xtwn'), /flap names; parking brake.*the flap names count at once/s);
  await press('plugin-example-xtwn', 'plg.use.plugin');
  const post = sent.pop()!;
  assert.deepEqual([post.url, post.body], ['/api/plugins/example-xtwn/settings', { key: 'use', version: 'A1', value: true }]);
  await post.answer(refuse('That file has changed.'), 409);
  await tick();
  assert.match(text('plugin-example-xtwn'), /That file has changed\./);
  await press('own-profiles', 'plg.folder');
  assert.deepEqual([sent[0].url, sent[0].body], ['/api/plugins/aircraft.own/settings', { key: 'open' }]);
  const reads = holds.reads.length;
  section('Plugins');
  page.click(page.button('Read again: aircraft profiles'));
  await tick();
  assert.deepEqual(holds.reads.slice(reads), ['plugins']);
  end();
});

test('risk 2: a name, a benefit, a version, a reason and what is refused are text, and a long version is cut', async () => {
  const words: PluginSetting = { key: 'i', kind: 'info', label: `Label ${TAG}`, words: `Words ${TAG}` };
  const { page, press, sent, text, end } = await show(plugin({ id: 'x', name: `Name ${TAG}`, benefit: `Gives ${TAG}`, version: '<b>1</b>', programVersion: '<i>2</i>', use: use('x'), settings: [words] }), plugin({ id: 'y', state: 'failed', reason: `Why ${TAG}`, version: '1.0.14-beta.3+build.2026.12.25' }));
  await allOpen(page);
  await press('plugin-x', 'plg.use.plugin');
  await sent[0].answer(refuse(`No ${TAG}`), 409);
  await tick();
  for (const w of ['Name', 'Gives', 'Label', 'Words', 'Why', 'No']) assert.ok(page.text().includes(`${w} ${TAG}`), w);
  assert.match(text('plugin-x'), /<i>2<\/i>.*plugin <b>1<\/b>/);
  assert.equal(page.all('.wl-page-settings :is(img:not(.wl-picture-choice__image), [data-v="plg.rows"] b, i)').length, 0);
  assert.match(text('plugin-y'), /plugin 1\.0\.14-beta\.3\+build\.202…$/);
  assert.doesNotMatch(page.text(), /newest|up to date|update available/i);
  end();
});

test('a refused description gives no group, sign or line, and the row still stands', async () => {
  const { text, page, end } = await show({ id: 'bare', name: 'Bare', state: 'failed', reason: 'Its description was refused.' } as Plugin);
  assert.equal(page.text('[data-v="plg.rows"] h3'), 'Other plugins');
  assert.match(text('plugin-bare'), /^BareNot workingIts description was refused\./);
  end();
});

test('a kind of setting nobody knows draws nothing, and the console is told once', async () => {
  const told: string[] = [], warn = console.warn;
  console.warn = (words: string) => { told.push(words); };
  try {
    const odd = { key: 'o', kind: 'slider', label: 'An odd one' } as unknown as PluginSetting, plain: PluginSetting = { key: 'i', kind: 'info', label: 'Known', words: 'yes' };
    const { page, text, end } = await show(plugin({ id: 'one', settings: [odd, plain] }), plugin({ id: 'two', settings: [odd] }));
    await allOpen(page);
    assert.doesNotMatch(page.text(), /An odd one/);
    assert.match(text('plugin-one'), /Knownyes$/);
    end();
  } finally { console.warn = warn; }
  assert.equal(told.filter((t) => /slider/.test(t)).length, 1);
});

test('plugins that can\'t be read again say so on the page, and no row keeps what it said before', async () => {
  const holds = core(full(), switches()), { page, press, sent, row, end } = await openSettings({ holds });
  holds.fails = { plugins: Response.json(refuse('It is busy.'), { status: 500 }) };
  await press('plugin-gsx', 'plg.use.app');
  await sent[0].answer(holds.view);
  await tick();
  assert.match(page.text('.wl-page-settings__problem'), /The plugins were not read\.\s*It is busy\. Until they are read again, it is not known which plugins are on\./);
  assert.ok(page.all(':is([data-v="acct.rows"], [data-v="plg.rows"]) .wl-row').every((r) => /Can't tell: not read again$/.test(r.querySelector('.wl-row__state')!.textContent!)));
  assert.equal(page.all(':is([data-v="acct.rows"], [data-v="plg.rows"]) .wl-row :is(input, button)').length, 0);
  delete holds.fails;
  page.click(page.find('.wl-page-settings__problem button'));
  await tick();
  assert.equal(page.all('.wl-page-settings__problem').length, 0);
  assert.equal(checked(row('plugin-gsx')), 'true');
  end();
});

test('an empty list, one that fails and one that is slow each say so', async () => {
  const empty = await openSettings({ holds: core(full(), of()) });
  assert.match(empty.page.text('[data-v="plg.rows"]'), /wayPoint has no plugins to show\./);
  empty.end();
  const failing = await openSettings({ holds: { ...core(full()), fails: { setup: Response.json(refuse('The file is locked.'), { status: 500 }) } } });
  assert.match(failing.page.text(), /Your settings were not read\.\s*The file is locked\./);
  assert.equal(failing.page.all(':is([data-v="acct.rows"], [data-v="plg.rows"]) .wl-row, #window-onTop, #notify-needsYou').length, 0);
  delete failing.holds.fails;
  failing.page.click(failing.page.button('Read again'));
  await tick();
  assert.ok(failing.page.all(':is([data-v="acct.rows"], [data-v="plg.rows"]) .wl-row').length > 10);
  failing.end();
  let answer: (c: PluginCatalogue) => void = () => {};
  const holds = core(full());
  Object.defineProperty(holds, 'catalogue', { get: () => new Promise((ok) => { answer = ok; }) });
  const slow = await openSettings({ holds, waits: true });
  assert.match(slow.page.text('.wl-page-settings'), /Reading your settings/);
  answer(of(plugin({ id: 'late' })));
  await tick();
  assert.ok(slow.row('plugin-late'));
  slow.end();
});

test('a lost connection asks nothing and keeps the rows; both are read when it is back', async () => {
  const s = load('start-empty'), { page, holds, row, end } = await openSettings({ snapshot: s, holds: core(full(), switches()) }), reads = holds.reads.length;
  assert.deepEqual([...holds.reads].sort(), [...new Set(holds.reads)].sort(), 'each is asked once');
  page.update(s, true);
  await tick();
  assert.equal(holds.reads.length, reads);
  assert.ok(row('plugin-gsx'));
  assert.equal(page.all('.wl-page-settings__problem').length, 0);
  page.update(s);
  await tick();
  assert.deepEqual(holds.reads.slice(reads).sort(), ['backup', 'notify', 'phone', 'pin', 'plugins', 'reset', 'setup', 'tablet']);
  end();
});

test('an answer that comes after the page is left changes nothing', async () => {
  const errors: unknown[] = [], error = console.error;
  console.error = (...all: unknown[]) => { errors.push(all); };
  try {
    const { page, press, sent, holds, end } = await openSettings({ holds: core(full(), switches()) });
    await press('plugin-gsx', 'plg.use.app');
    await press('plugin-vpilot', 'plg.use.app');
    page.click(page.button('Fly'));
    const reads = holds.reads.length;
    await sent[0].answer(holds.view);
    await tick();
    assert.deepEqual([sent.length, holds.reads.length], [1, reads], 'what waited behind it is not sent either');
    end();
  } finally { console.error = error; }
  assert.deepEqual(errors, []);
});

test('Account at each step of Flows opens that account with the focus on its name, and Back brings it to the step', async () => {
  const snapshot = load('start-signed-out');
  snapshot.setup.featured = 'vamsysVatsim';
  const { page, holds, sent, row, end } = await openSettings({ snapshot, holds: core(full(), switches()) });
  for (const [line, id] of [['book', 'vamsys'], ['plan', 'simbrief'], ['file', 'vatsim'], [null, 'fr24']] as const) {
    page.click(page.button('Flows'));
    const at = line ? `[data-step="${line}"]` : '.wl-page-flows > ul', opener = line ? `${at} > [aria-expanded]` : '#flow-real';
    await until(() => page.all(at).length);
    if (line && page.find(opener).getAttribute('aria-expanded') === 'false') page.click(page.find(opener));
    page.click(page.find(`${at} [data-press="plg.toAccount"]`));
    await until(() => document.activeElement!.id === `account-${id}`);
    assert.deepEqual([document.activeElement!.id, shownSection(page)], [`account-${id}`, 'Accounts']);
    assert.ok(row(`account-${id}`).querySelector('.wl-row__under'), id);
    for (const s of sent.splice(0)) await s.answer(holds.view);
    await act(async () => {
      const gone = new Promise((done) => { window.addEventListener('popstate', () => setTimeout(done), { once: true }); });
      window.history.back();
      await gone;
    });
    await tick();
    assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Flows');
    await until(() => document.activeElement!.matches(opener));
    assert.equal(document.activeElement, page.find(opener), id);
  }
  end();
});

test('risk 8: no file of the page or of what it says names a product', () => {
  const at = new URL('../../', import.meta.url), files = ['stage/accounts.ts', 'stage/plugins.ts', 'stage/settings.ts', 'wire/presses/plugins.ts', 'wire/values/plugins.ts', 'ui/form/SettingRows.tsx', ...readdirSync(new URL('pages/settings/', at), { recursive: true }).map((f) => `pages/settings/${String(f).replaceAll('\\', '/')}`).filter((f) => /\.tsx?$/.test(f) && !/\.test\./.test(f))];
  assert.ok(files.length > 12);
  // The one file that may: whose the marks and the data are, and under which licence.
  assert.ok(files.includes('pages/settings/legal.ts'));
  for (const f of files.filter((one) => one !== 'pages/settings/legal.ts')) assert.doesNotMatch(readFileSync(new URL(f, at), 'utf8'), /vamsys|vatsim|simbrief|flightradar|fr24|vpilot|pegasus|gsx|navigraph|active ?sky/i, f);
});

test('risk 8: under an invented catalogue, one without a name, an empty one and none, each sentence has a word in it', async () => {
  const setting = (more: Partial<PluginSetting>): PluginSetting => ({ key: 'k', kind: 'secret', label: 'Key', value: 'set', ending: '1234', canChange: true, save: { route: '/api/setup/fr24', field: 'token' }, ...more });
  const limit = setting({ key: 'n', kind: 'number', value: 5, label: 'Limit', save: { route: '/api/setup/fr24-ceiling', field: 'ceiling' } });
  for (const [name, says] of [['Example Radar', /Credits used in the last 30 days: not read from Example Radar/], [TAG, /not read from <img src=x onerror=alert\(1\)>/]] as const) {
    const holds = core(full({ realWorld: { hasKey: true, last4: '1234', ceiling: 5 } }), { ...of(plugin({ id: 'radar', name, settings: [setting({}), limit] })), page: { about: [{ id: 'radar', role: 'realFlights' }], tiles: [], scenarios: [], asks: {} } } as unknown as PluginCatalogue);
    const { page, press, text, end } = await openSettings({ holds });
    await press('account-radar', 'acct.open');
    assert.match(text('account-radar'), says);
    assert.equal(page.all('.wl-page-settings img:not(.wl-picture-choice__image)').length, 0);
    end();
  }
  const nobody = await openSettings({ holds: core(full({ realWorld: { hasKey: true, last4: '1234', ceiling: 5 } }), { ...of(plugin({ id: 'radar', name: 'Radar', settings: [setting({}), limit] })), page: { about: [], tiles: [], scenarios: [], asks: {} } } as unknown as PluginCatalogue) });
  await nobody.press('account-radar', 'acct.open');
  assert.match(nobody.text('account-radar'), /not read from the real flights/);
  assert.doesNotMatch(nobody.page.text('.wl-page-settings'), /\{|undefined|null/);
  nobody.end();
});

test('each of the eight groups is there, in its order, and no way to today\'s page is left', async () => {
  const { LIST, groups } = await source('/src/pages/settings/group.ts') as typeof import('./group.ts');
  assert.deepEqual(LIST.map((some) => some.length), [3, 3, 2]);
  assert.deepEqual(groups.flat().map((g) => g.id), LIST.flat());
  const { page, end } = await openSettings({ holds: core(full(), switches()) });
  assert.deepEqual(page.all('.wl-page-settings h2').map((h) => h.textContent), ['Look', 'Window', 'Notifications', 'Accounts', 'Plugins', 'Phone and tablet', 'Logbook', 'wayPoint']);
  assert.doesNotMatch(page.text(), /as today|new Settings/);
  end();
});
