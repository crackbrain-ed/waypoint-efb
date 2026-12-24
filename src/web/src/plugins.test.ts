import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { findLink } from './findHelp.ts';
import type { Plugin, PluginCatalogue, PluginSetting, SetupView } from './state.ts';
import { act, close, document, media, render, window, type Page } from './testing/dom.ts';
import { accountOf, field, input, lineOf, link, openAccount, openFlows, openPlugin, openPlugins, rowOf, type } from './testing/flows.ts';
import { catalogue, catalogueFor, cataloguePage, helps, ownProfiles, pcOnly } from './testing/plugins.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const TAG = '<img src=x onerror=alert(1)>';
const full = (over: Partial<SetupView> = {}): SetupView => ({
  ...loadSetup('vamsys-connections'),
  realWorld: { hasKey: true, last4: '9999', ceiling: 1234, monthUsed: 34, left: 1200, fr24Last30Days: 34, usageReadAt: null, source: 'fr24' }, ...over,
});
const names = (page: Page) => page.all('.wp-conn-group .wp-flow-step__name').map((n) => n.textContent!);
const opened = (page: Page) => page.all('.wp-conn-group [data-open]').map((r) => r.querySelector('.wp-flow-step__name')!.id);
const focused = () => document.activeElement as HTMLElement;
const plugin = (over: Partial<Plugin> = {}): Plugin => ({
  id: 'example-tool', name: 'Example Tool', group: 'networks', icon: 'plane', tint: 'slate', benefit: 'An invented line.', state: 'on', reason: null, ...over,
});
const only = (...list: Plugin[]) => async (): Promise<PluginCatalogue> => ({ plugins: list });

test('the page draws the groups and rows of the catalogue, in its order', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openPlugins(page);
  assert.equal(page.text('.wp-settings__sub'), 'Your accounts, the apps wayPoint uses and the aircraft it knows.');
  assert.deepEqual(page.all('.wp-conn-group__title').map((t) => t.textContent), ['Networks', 'Apps on this PC', 'Aircraft']);
  assert.deepEqual(names(page), catalogue().plugins.map((p) => p.name));
  page.unmount();

  // Another catalogue, another page: the groups and the order are the core's, and an unknown group is drawn without a title.
  const turned = render(load('start-empty'), {
    setup: full(), plugins: only(plugin({ id: 'b', name: 'B', group: 'aircraft', benefit: 'Types: XTWN' }), plugin({ id: 'a', name: 'A', group: 'apps' }), plugin({ id: 'c', name: 'C', group: 'later' })),
  });
  await openPlugins(turned);
  assert.deepEqual(names(turned), ['B', 'A', 'C']);
  assert.deepEqual(turned.all('.wp-conn-group__title').map((t) => t.textContent), ['Aircraft', 'Apps on this PC']);
  turned.unmount();
});

test('K10.7: an aircraft shows its types and what is read, with nothing to press, and a profile\'s text is text', async () => {
  const reads = (words: string): PluginSetting => ({ key: 'example-xtwn.reads', kind: 'info', label: 'Reads', words });
  const page = render(load('start-empty'), {
    setup: full(), plugins: only(plugin({ id: 'example-xtwn', name: `${TAG} XTWN`, group: 'aircraft', benefit: `Types: XTWN ${TAG}`, settings: [reads(`flap names. ${TAG}`)] })),
  });
  await openPlugins(page);
  await openPlugin(page, `${TAG} XTWN`);
  const text = rowOf(page, `${TAG} XTWN`).textContent!;
  assert.ok(text.includes(`Types: XTWN ${TAG}`) && text.includes(`Reads: flap names. ${TAG}`), text);
  assert.equal(page.all('.wp-conn-group img, .wp-conn-group input, .wp-conn-group a, .wp-conn-group [role="switch"]').length, 0);
  page.unmount();
});

test('each state has its word, and a failed one says why and what wayPoint does meanwhile', async () => {
  const states = { on: 'On', off: 'Off', notFound: 'Not found on this PC', notSetUp: 'Not set up', signInNeeded: 'Sign-in needed', failed: 'Failed' } as const;
  const page = render(load('start-empty'), {
    setup: full(),
    plugins: only(...Object.keys(states).map((state) => plugin({ id: state, name: state, state: state as Plugin['state'], reason: state === 'failed' ? 'It stopped answering. It is off until wayPoint restarts.' : null }))),
  });
  await openPlugins(page);
  for (const [state, word] of Object.entries(states)) assert.equal(rowOf(page, state).querySelector('.wp-flow-step__state')!.textContent, word);
  assert.match(rowOf(page, 'failed').textContent!, /It stopped answering\. It is off until wayPoint restarts\.Its values say can't tell; its step asks you\./);
  assert.equal(page.all('.wp-flow-step__toggle').length, 0, 'nothing to open where there is nothing in it');
  page.unmount();
});

test('a refused description gives no group, icon or line, and the row still stands', async () => {
  const page = render(load('start-empty'), {
    setup: full(), plugins: only(plugin({ group: null, icon: null, tint: null, benefit: null, state: 'failed', reason: 'Example Tool is not used: its description is not right.' }), plugin({ id: 'b', name: 'B' })),
  });
  await openPlugins(page);
  assert.match(rowOf(page, 'Example Tool').textContent!, /Failed.*its description is not right/);
  assert.deepEqual(names(page), ['Example Tool', 'B']);
  page.unmount();
});

test('X29: names, labels, help, reasons and refusals are text, and there is no way to markup in the section', async () => {
  const settings: PluginSetting[] = [
    { key: 'a', kind: 'account', label: `${TAG} name`, help: `${TAG} help`, value: 'x', save: { route: '/api/setup/simbrief', field: 'value' }, canChange: true },
    { key: 'i', kind: 'info', label: `${TAG} info`, words: `${TAG} words` },
    { key: 's', kind: 'switch', label: `${TAG} switch`, help: `${TAG} more`, value: true, save: { route: '/api/setup/simbrief/browser', field: 'on' }, canChange: true },
    { key: 'c', kind: 'choice', label: `${TAG} choice`, help: 'x', value: 'v', choices: [{ value: 'v', label: `${TAG} option` }], save: { route: '/api/setup/example', field: 'v' }, canChange: true },
  ];
  const page = render(load('start-empty'), {
    setup: full({ proof: null }), plugins: only(plugin({ name: `${TAG} Tool`, benefit: `${TAG} line`, state: 'failed', reason: `${TAG} reason`, settings })),
    postSetup: async () => { throw new Error(`${TAG} refused`); },
  });
  await openPlugin(page, `${TAG} Tool`);
  const seen = ['Tool', 'line', 'reason', 'name', 'help', 'info', 'words', 'switch', 'more', 'choice', 'option'];
  for (const words of seen) assert.ok(page.app.textContent!.includes(`${TAG} ${words}`), words);
  type(input(page, `${TAG} name`), 'other');
  page.click(page.button(`Save: ${TAG} name`));
  await tick();
  assert.equal(field(page, `${TAG} name`).querySelector('.wp-field__error')!.textContent, `${TAG} refused`);
  assert.equal(page.all('img').length, 0);
  page.unmount();
  for (const f of readdirSync(new URL('components/', import.meta.url)).filter((f) => /^(Plugin|Airline)/.test(f))) {
    assert.ok(!readFileSync(new URL(`components/${f}`, import.meta.url), 'utf8').includes('dangerouslySetInnerHTML'), f);
  }
});

test('X29: a help link is drawn only over https to an official page', () => {
  const hosts = helps().vatsim.hosts!;
  const to = (link: string, of: string[] | undefined = hosts) => findLink({ steps: [], cant: '', link, words: 'x', hosts: of });
  for (const url of ['http://my.vatsim.net', 'https://my.vatsim.net.example', 'https://example.com/my.vatsim.net', 'javascript:alert(1)', 'nothing', 'https://my.vatsim.net@example.com',
    'https://name:word@my.vatsim.net', 'https://my.vatsim.net:8443', 'https://vamsys.io/select']) {
    assert.equal(to(url), null, url);
  }
  assert.ok(hosts.every((h) => to(`https://${h}/`)));
  assert.equal(to('https://my.vatsim.net', []), null, 'a plugin without a host has no link');
  assert.equal(findLink({ steps: [], cant: '', link: 'https://my.vatsim.net', words: 'x' }), null);
});

test('no plugin is named in the components of the section', () => {
  for (const f of ['components/PluginsPage.tsx', 'components/PluginRow.tsx', 'components/PluginField.tsx', 'components/AirlineLines.tsx', 'components/Settings.tsx', 'pluginNotes.ts', 'usePlugins.ts']) {
    const code = readFileSync(new URL(f, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '');
    for (const { id } of catalogue().plugins) {
      assert.equal(code.match(new RegExp(`(?<![\\w.])${id}(?!\\w)`, 'g'))?.length ?? 0, 0, `${f}: ${id}`);
    }
  }
});

test('an unknown kind draws nothing and the console is told once', async () => {
  const told: string[] = [];
  const warn = console.warn;
  console.warn = (words: string) => { told.push(words); };
  try {
    const odd = { key: 'o', kind: 'slider', label: 'An odd one' }, plain = { key: 'i', kind: 'info', label: 'Known', words: 'yes' };
    const page = render(load('start-empty'), { setup: full(), plugins: only(plugin({ settings: [odd, plain] }), plugin({ id: 'two', name: 'Two', settings: [odd] })) });
    await openPlugin(page, 'Example Tool');
    assert.equal(page.text('.wp-flow-step__panel'), 'Known: yes');
    page.click(rowOf(page, 'Two').querySelector('.wp-flow-step__toggle')!);
    await tick();
    assert.equal(page.text('.wp-flow-step__panel'), '');
    page.unmount();
  } finally { console.warn = warn; }
  assert.equal(told.length, 1);
  assert.match(told[0], /slider/);
});

// Every route a control of the old account sheet posted to, and those of the programs and Pegasus beside them, with the one
// place whose control posts to it now.
const homes: Record<string, 'Settings' | 'Flows'> = {
  '/api/setup/simbrief': 'Settings', '/api/setup/simbrief/browser': 'Settings', '/api/setup/vatsim': 'Settings', '/api/setup/airline': 'Settings',
  '/api/setup/fr24': 'Settings', '/api/setup/fr24/remove': 'Settings', '/api/setup/fr24-ceiling': 'Settings', '/api/setup/tools': 'Settings',
  '/api/sessions/vamsys/sign-in': 'Settings', '/api/sessions/vatsim/sign-in': 'Settings',
  '/api/setup/simbrief/make': 'Flows', '/api/setup/vatsim/window': 'Flows', '/api/setup/airline/window': 'Flows', '/api/setup/vpilot/connect': 'Flows',
  '/api/setup/pegasus': 'Flows', '/api/setup/pegasus/submit': 'Flows',
};

test('every control of the old account sheet has one home: each route is posted to by exactly one control', async () => {
  const posted: Record<string, string[]> = {};
  const snapshot = load('start-empty');
  snapshot.sessions = { vamsys: 'signedOut', vatsim: 'signedOut', simbrief: 'signedOut' };
  const view = full();
  // Pegasus is handled: then the flight report has its switch.
  view.flows!.vamsysVatsim.find((l) => l.id === 'report')!.control!.enabled = true;
  const fresh = () => render(snapshot, { setup: view, postSetup: async () => view });
  const note = (page: Page, home: string) => {
    for (const route of [...page.setupPosts.map(([step]) => `/api/setup/${step}`), ...page.signIns.map((site) => `/api/sessions/${site}/sign-in`)]) (posted[route] ??= []).push(home);
  };
  // Settings: every press in every opened row, each on a page of its own.
  const pressesOf = (page: Page, name: string) => [...rowOf(page, name).querySelectorAll<HTMLButtonElement>('.wp-flow-step__panel button')];
  let presses = 0;
  for (const { name, settings } of catalogue().plugins) {
    if (!settings) continue;
    const looked = fresh();
    await openPlugin(looked, name);
    const count = pressesOf(looked, name).length;
    looked.unmount();
    for (let i = 0; i < count; i++) {
      const page = fresh();
      await openPlugin(page, name);
      // What opening the row asks is no control's.
      assert.deepEqual(page.setupPosts.splice(0), name === 'Flightradar24' ? [['fr24/usage']] : [], name);
      const button = pressesOf(page, name)[i];
      if (button.disabled) type(button.closest('.wp-field')!.querySelector('input')!, 'invented-token');
      page.click(button);
      await tick();
      assert.equal(page.setupPosts.length + page.signIns.length, 1, `${name}: ${button.getAttribute('aria-label')}`);
      note(page, 'Settings');
      page.unmount();
      presses++;
    }
  }
  assert.equal(presses, 9);
  const app = fresh();
  await openPlugins(app);
  app.click(app.button('Use GSX'));
  await tick();
  note(app, 'Settings');
  app.unmount();
  // Flows: the switches that post for the pilot, on the flow that has them.
  for (const [kind, name] of [['vAMSYS', 'vAMSYS'], ['vAMSYS', 'VATSIM'], ['vAMSYS', 'vPilot'], ['vAMSYS', 'Pegasus'], ['vAMSYS', 'Flight report'], ['SimBrief', 'SimBrief']] as const) {
    const page = fresh();
    await openFlows(page, kind);
    const change = lineOf(page, name).querySelector('.wp-flow-step__toggle');
    if (change) page.click(change);
    for (const button of lineOf(page, name).querySelectorAll('[role="switch"]')) {
      page.click(button);
      await tick();
    }
    note(page, 'Flows');
    page.unmount();
  }
  // Whether an app starts is Flows' own, as it was.
  delete posted['/api/setup/starting/tool'];
  assert.deepEqual(Object.entries(posted).sort(), Object.entries(homes).map(([route, home]) => [route, [home]]).sort());
  // And the catalogue names no other route.
  for (const p of catalogue().plugins) for (const s of p.settings ?? []) for (const r of [s.save, s.remove]) if (r) assert.equal(homes[r.route.replace('{site}', p.id)], 'Settings', r.route);
});

test('what is saved is posted with the names the catalogue gives, and nothing more', async () => {
  const view = full();
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openPlugin(page, 'SimBrief');
  type(input(page, 'SimBrief Pilot ID or username'), ' other-pilot ');
  page.click(page.button('Save: SimBrief Pilot ID or username'));
  await tick();
  page.click(rowOf(page, 'Flightradar24').querySelector('.wp-flow-step__toggle')!);
  await tick();
  assert.deepEqual(opened(page), ['plugin-name-fr24'], 'one row is open at a time');
  type(input(page, 'Monthly credit ceiling'), '500');
  page.click(page.button('Save: Monthly credit ceiling'));
  await tick();
  assert.deepEqual(page.setupPosts, [['simbrief', { from: 'connections', value: 'other-pilot' }], ['fr24/usage'], ['fr24-ceiling', { ceiling: 500 }]]);
  page.unmount();
});

test('the switch of a program sends the whole list with this one changed, and one that is gone can still be switched off', async () => {
  const view = full();
  view.tools = view.tools.map((t) => (t.id === 'activeSky' ? { ...t, found: false, ticked: true } : t.id === 'pegasus' ? { ...t, found: false, ticked: false } : t));
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openPlugins(page);
  assert.equal(page.button('Use vAMSYS Pegasus').disabled, true);
  page.click(page.button('Use Active Sky'));
  await tick();
  page.click(page.button('Use GSX'));
  await tick();
  assert.deepEqual(page.setupPosts, [['tools', { ticked: ['msfs2024', 'gsx', 'any2gsx', 'vpilot'] }], ['tools', { ticked: ['msfs2024', 'any2gsx', 'activeSky', 'vpilot'] }]]);
  page.unmount();
});

test('a typed key is gone from the field with Save, refused or not, and with the row', async () => {
  let refuse = true;
  const view = full();
  const page = render(load('start-empty'), {
    setup: view,
    postSetup: async () => {
      if (refuse) throw new Error('Flightradar24 did not accept this token. Nothing was saved.');
      return view;
    },
  });
  const TOKEN = 'invented-token-0001', LABEL = 'Flightradar24 API token';
  await openPlugin(page, 'Flightradar24');
  type(input(page, LABEL), TOKEN);
  page.click(page.button(`Save: ${LABEL}`));
  assert.equal(input(page, LABEL).value, '', 'gone before the answer');
  await tick();
  assert.equal(input(page, LABEL).value, '');
  assert.equal(field(page, LABEL).querySelector('.wp-field__error')!.textContent, 'Flightradar24 did not accept this token. Nothing was saved.');
  refuse = false;
  type(input(page, LABEL), TOKEN);
  page.click(page.button(`Save: ${LABEL}`));
  await tick();
  assert.equal(input(page, LABEL).value, '');
  type(input(page, LABEL), TOKEN);
  page.click(page.button('Change Flightradar24'));
  page.click(page.button('Change Flightradar24'));
  await tick();
  assert.equal(input(page, LABEL).value, '');
  // Disabled only while nothing is typed: the state is empty too.
  assert.equal(page.button(`Save: ${LABEL}`).disabled, true);
  assert.ok(!document.documentElement.outerHTML.includes(TOKEN));
  assert.equal(page.setupPosts.filter(([step]) => step === 'fr24').length, 2);
  page.unmount();
});

/** The browser's Back, which jsdom answers a little later. */
const goBack = (press: () => void) => act(async () => {
  const gone = new Promise((done) => { window.addEventListener('popstate', () => setTimeout(done), { once: true }); });
  press();
  await gone;
});

test('Account on each line of Flows opens that plugin\'s row with the focus on its name, and Back brings it to the press', async () => {
  for (const [line, id] of [['vAMSYS', 'vamsys'], ['SimBrief', 'simbrief'], ['VATSIM', 'vatsim'], ['Flightradar24', 'fr24']] as const) {
    const page = render(load('start-empty'), { setup: full() });
    await openAccount(page, line);
    assert.equal(page.text('h1'), 'Settings');
    assert.equal(page.text('.wp-settings__title'), 'Plugins');
    assert.deepEqual(opened(page), [`plugin-name-${id}`]);
    assert.equal(focused().id, `plugin-name-${id}`);
    await goBack(() => window.history.back());
    assert.equal(page.text('h1'), 'Flows');
    assert.equal(focused(), accountOf(page, line), line);
    page.unmount();
  }
});

test('no Back press is dead: a step is in the history only while Back has somewhere to go, on a phone too', async () => {
  const place = (page: Page) => page.text('.wp-nav-rail__item[aria-current="page"]');
  // Where the pilot was before wayPoint's own step: a Back from here leaves the page, as it always did.
  window.history.replaceState('before', '');
  for (const phone of [false, true]) {
    media.phone = phone;
    try {
      const page = render(load('start-empty'), { setup: full() });
      for (let i = 0; i < 3; i++) {
        await openAccount(page, 'VATSIM');
        assert.notEqual(window.history.state, 'before');
        await goBack(() => window.history.back());
        assert.deepEqual([place(page), focused(), window.history.state], ['Flows', accountOf(page, 'VATSIM'), 'before']);
      }
      // Left by the rail, or by a link to Flows: the step goes with it, and nothing moves.
      for (const leave of [() => page.click(link(page, 'Logbook')), () => page.click(link(page, 'Fly')), () => page.click(page.find('a[aria-label="Book for me in vAMSYS: see Flows"]'))]) {
        await openAccount(page, 'vAMSYS');
        const length = window.history.length;
        await goBack(leave);
        const at = place(page);
        assert.notEqual(at, 'Settings');
        assert.deepEqual([window.history.state, window.history.length], ['before', length]);
        assert.equal(place(page), at);
      }
      // Opened again before the browser took the old step off: Back still leads to Flows.
      await openAccount(page, 'vAMSYS');
      const real = window.history.back;
      window.history.back = () => { setTimeout(() => real.call(window.history), 40); };
      const told = new Promise((done) => { window.addEventListener('popstate', done, { once: true }); });
      page.click(link(page, 'Flows'));
      await tick();
      page.click(accountOf(page, 'VATSIM'));
      assert.equal(place(page), 'Settings', 'before the step is off');
      await act(async () => { await told; });
      window.history.back = real;
      assert.equal(place(page), 'Settings');
      await goBack(() => window.history.back());
      assert.deepEqual([place(page), window.history.state], ['Flows', 'before']);
      // Forward onto the step that is used up: it is taken off again.
      await goBack(() => window.history.forward());
      if (window.history.state !== 'before') await goBack(() => {});
      assert.deepEqual([place(page), window.history.state], ['Flows', 'before']);
      page.unmount();
    } finally { media.phone = false; }
  }
});

test('Alt with the left arrow goes back where the browser\'s keys are out', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openAccount(page, 'VATSIM');
  await goBack(() => page.key('ArrowLeft', { altKey: true }));
  assert.equal(focused(), accountOf(page, 'VATSIM'));
  page.unmount();
});

test('Account is a button, so Space presses it as Enter does', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openFlows(page);
  for (const line of ['vAMSYS', 'SimBrief', 'VATSIM', 'Flightradar24']) assert.deepEqual([accountOf(page, line).tagName, accountOf(page, line).getAttribute('type')], ['BUTTON', 'button'], line);
  page.unmount();
});

const says = (page: Page) => page.text('.wp-settings__panel');
test('a list that is read again and fails is told on the page, and no row keeps what it said before', async () => {
  let fails = false;
  const view = full();
  const page = render(load('start-empty'), { setup: view, plugins: async () => { if (fails) throw new Error("wayPoint isn't answering"); return catalogueFor(view); } });
  await openPlugin(page, 'SimBrief');
  const NAME = 'SimBrief Pilot ID or username';
  fails = true;
  type(input(page, NAME), 'other-pilot');
  page.click(page.button(`Save: ${NAME}`));
  await tick();
  assert.equal(page.setupPosts.length, 1);
  assert.equal(page.text('[role="alert"]'), "wayPoint isn't answering. Until the plugins are read again, their rows can't tell.");
  assert.ok(page.all('.wp-conn-group .wp-flow-step__state').every((s) => s.textContent === "Can't tell: not read again"));
  assert.equal(page.all('.wp-conn-group :is(input, [role="switch"], .wp-flow-step__toggle, .wp-flow-step__panel)').length, 0);
  fails = false;
  page.click(page.button('Read again'));
  await tick();
  assert.equal(page.all('[role="alert"]').length, 0);
  assert.equal(rowOf(page, 'SimBrief').querySelector('.wp-flow-step__state')!.textContent, 'On');
  assert.deepEqual(opened(page), ['plugin-name-simbrief']);
  page.unmount();
});

test('a lost connection asks nothing and keeps the rows under its own line; the list is read when it is back', async () => {
  let reads = 0;
  const page = render(load('start-empty'), { setup: full(), plugins: async () => { reads++; return catalogueFor(full()); } });
  await openPlugins(page);
  assert.equal(reads, 1);
  page.update(load('start-empty'), true);
  await tick();
  assert.deepEqual([reads, page.all('[role="alert"]').length], [1, 0]);
  page.update(load('start-empty'));
  await tick();
  assert.equal(reads, 2);
  page.unmount();
});

test('an empty list, one that fails and one that is slow each say so', async () => {
  const empty = render(load('start-empty'), { setup: full(), plugins: only() });
  await openPlugins(empty);
  assert.match(says(empty), /wayPoint has no plugins to show\.$/);
  empty.unmount();

  let answer: () => Promise<PluginCatalogue> = async () => { throw new Error('wayPoint is not answering.'); };
  const failing = render(load('start-empty'), { setup: full(), plugins: () => answer() });
  await openPlugins(failing);
  assert.match(says(failing), /wayPoint is not answering\.Read again$/);
  assert.equal(names(failing).length, 0);
  answer = only(plugin());
  failing.click(failing.button('Read again'));
  await tick();
  assert.deepEqual([names(failing), failing.all('[role="alert"]').length], [['Example Tool'], 0]);
  failing.unmount();

  let done: (list: PluginCatalogue) => void = () => {};
  const slow = render(load('start-empty'), { setup: full(), plugins: () => new Promise((ok) => { done = ok; }) });
  await openPlugins(slow);
  assert.equal(slow.all('.wp-settings__panel .wp-reading__ring').length, 1);
  await act(async () => done({ plugins: [plugin()] }));
  assert.deepEqual(names(slow), ['Example Tool']);
  slow.unmount();
});

test('an answer that comes after the page is left changes nothing, and its row does not open on a later visit', async () => {
  const view = full();
  for (const leave of ['Appearance', 'Logbook'] as const) {
    const waiting: ((list: PluginCatalogue) => void)[] = [];
    const page = render(load('start-empty'), { setup: view, plugins: () => new Promise((ok) => { waiting.push(ok); }) });
    await openAccount(page, 'Flightradar24');
    page.click(link(page, leave));
    await tick();
    const before = page.app.innerHTML;
    await act(async () => waiting[0](catalogueFor(view)));
    assert.equal(page.app.innerHTML, before, leave);
    await openPlugins(page);
    await act(async () => waiting.at(-1)!(catalogueFor(view)));
    assert.equal(names(page).length > 0, true);
    assert.deepEqual([opened(page), page.setupPosts], [[], []], leave);
    page.unmount();
  }
});

test('see Flows leads to the line there, and Tracker and Client to that row', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openFlows(page);
  await openPlugin(page, 'vAMSYS');
  page.click(page.find('a[aria-label="Tracker: Pegasus"]'));
  await tick();
  assert.equal(focused().textContent, 'vAMSYS Pegasus');
  assert.deepEqual(opened(page), ['plugin-name-pegasus']);
  page.click(rowOf(page, 'VATSIM').querySelector('.wp-flow-step__toggle')!);
  await tick();
  page.click(page.find('a[aria-label="Client: vPilot"]'));
  await tick();
  page.click(page.find('a[aria-label="Connect vPilot for me: see Flows"]'));
  await tick();
  assert.equal(page.text('h1'), 'Flows');
  assert.equal(focused().getAttribute('aria-label'), 'Change vPilot');
  page.unmount();
});

test('X31: opening the section and every other row posts nothing, and the Flightradar24 row only its question for the credits used, each time', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openPlugins(page);
  let rows = 0;
  for (const name of names(page)) {
    for (let i = 0; i < 2; i++) {
      const toggle = rowOf(page, name).querySelector('.wp-flow-step__toggle');
      if (!toggle) continue;
      page.click(toggle);
      await tick();
      rows += opened(page).length;
    }
  }
  assert.equal(rows, 7 + catalogue().plugins.filter((p) => p.group === 'aircraft').length, 'each opened once');
  page.click(link(page, 'Appearance'));
  await tick();
  assert.deepEqual([page.setupPosts, page.signIns, page.planned, page.listed, page.started, page.checks], [[['fr24/usage']], [], [], [], [], 0]);
  await openPlugin(page, 'SimBrief');
  assert.equal(page.setupPosts.length, 1);
  await openPlugin(page, 'Flightradar24');
  assert.deepEqual(page.setupPosts, [['fr24/usage'], ['fr24/usage']]);
  page.unmount();
});

test('X26: on a phone what only the PC may change says so, without a field or a press; the rest can be changed', async () => {
  const view = full();
  const page = render(load('start-empty'), { setup: view, lock: { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' } });
  await openPlugin(page, 'Flightradar24');
  const key = field(page, 'Flightradar24 API token');
  assert.equal(key.textContent, 'Flightradar24 API tokenSaved, ends in 9999. Change this on the PC.');
  assert.equal(key.querySelectorAll('input, button').length, 0);
  assert.equal(input(page, 'Monthly credit ceiling').value, '1234');
  page.unmount();

  // Whatever its kind and its route, a setting that may not be changed from here is words.
  for (const route of pcOnly) {
    const kinds: PluginSetting[] = [
      { key: 'a', kind: 'account', label: 'A', value: 'WPT101' }, { key: 'b', kind: 'secret', label: 'B', value: 'not set' }, { key: 'c', kind: 'number', label: 'C', value: 7 },
      { key: 'd', kind: 'switch', label: 'D', value: true }, { key: 'e', kind: 'choice', label: 'E', value: 'x', choices: [{ value: 'x', label: 'Example' }] },
    ].map((s) => ({ ...s, save: { route, field: 'x' }, canChange: false }));
    const words = render(load('start-empty'), { setup: view, plugins: only(plugin({ settings: kinds })) });
    await openPlugin(words, 'Example Tool');
    assert.equal(words.text('.wp-flow-step__panel'),
      'AWPT101. Change this on the PC.BChange this on the PC.C7. Change this on the PC.DOn. Change this on the PC.EExample. Change this on the PC.');
    assert.equal(words.all('.wp-flow-step__panel :is(input, button)').length, 0);
    words.unmount();
  }
});

/** The core behind the two presses on them: what is sent there, answered with `refuse` or the list. */
function presses(refuse?: string) {
  const sent: [string, unknown][] = [], before = globalThis.fetch;
  globalThis.fetch = (async (url: string, init: RequestInit) => {
    sent.push([url, JSON.parse(init.body as string)]);
    return new Response(JSON.stringify(refuse ? { error: { code: 'x', message: refuse } } : { plugins: [] }), { status: refuse ? 409 : 200 });
  }) as typeof fetch;
  return { sent, restore: () => { globalThis.fetch = before; } };
}

test('K28: the pilot\'s own profiles are listed with Yours, a switch each and the folder under them', async () => {
  let reads = 0, list = ownProfiles();
  const page = render(load('start-empty'), { setup: full(), plugins: async () => { reads++; return { plugins: [plugin({ id: 'known', name: 'Known', group: 'aircraft' }), ...list] }; } });
  await openPlugins(page);
  assert.deepEqual(page.all('.wp-conn-group .wp-flow-step').map((r) => [...r.querySelectorAll('.wp-flow-step__name, .wp-badge, .wp-flow-step__state')].map((e) => e.textContent).join(' · ')),
    ['Known · On', 'Example XTWN · Yours · Off', 'Example XJET · Yours · On', 'broken.json · Yours · Not used']);
  const broken = rowOf(page, 'broken.json');
  assert.equal(broken.querySelector('.wp-flow-step__left')!.textContent, "It has a field wayPoint doesn't know.");
  assert.equal(broken.querySelectorAll('button').length + rowOf(page, 'Known').querySelectorAll('button').length, 0);
  assert.equal(page.text('.wp-flow-foot'), 'Your own profiles are files in one folder.Open the folderRead again');
  await openPlugin(page, 'Example XTWN');
  assert.deepEqual([...rowOf(page, 'Example XTWN').querySelectorAll('.wp-conn__quiet')].map((l) => l.textContent),
    ['Reads: flap names; parking brake from the aircraft\'s own switch.', 'Once switched on: the flap names count at once, the rest from the next start of the sim. No automatic step goes by it.']);

  const core = presses();
  try {
    const toggle = page.button('Use Example XTWN');
    assert.equal(toggle.getAttribute('aria-checked'), 'false');
    list = list.map((p) => (p.id === 'example-xtwn' ? { ...p, state: 'on' } : p));
    page.click(toggle);
    await tick();
    await tick();
    assert.equal(page.button('Use Example XTWN').getAttribute('aria-checked'), 'true');
    page.click(page.button('Use Example XJET'));
    await tick();
    await tick();
    page.click(page.button('Open the folder'));
    await tick();
    await tick();
    assert.deepEqual(core.sent, [
      ['/api/plugins/example-xtwn/settings', { key: 'use', version: 'A1', value: true }], ['/api/plugins/example-xjet/settings', { key: 'use', version: 'B2', value: false }],
      ['/api/plugins/aircraft.own/settings', { key: 'open' }],
    ]);
    const before = reads;
    page.click(page.button('Read again'));
    await tick();
    assert.deepEqual([reads, core.sent.length], [before + 1, 3]);
  } finally { core.restore(); }
  page.unmount();
});

test('K28: a press that is refused says so under the group until the next one', async () => {
  const page = render(load('start-empty'), { setup: full(), plugins: only(...ownProfiles()) });
  await openPlugins(page);
  const core = presses(`That file has changed. ${TAG}`);
  try {
    page.click(page.button('Use Example XTWN'));
    await tick();
    await tick();
  } finally { core.restore(); }
  assert.equal(page.text('.wp-conn-group [role="alert"]'), `That file has changed. ${TAG}`);
  assert.equal(page.all('.wp-conn-group img').length, 0);
  page.click(page.button('Read again'));
  await tick();
  assert.equal(page.all('.wp-conn-group [role="alert"]').length, 0);
  page.unmount();
});

test('a service has a switch where the core gives one: off keeps its tick off whatever its state, and the setup is read again', async () => {
  const use = (version: string) => ({ route: '/api/plugins/example/settings', field: 'value', with: { key: 'use', version } });
  let one = plugin({ id: 'example', name: 'Example', group: 'networks', state: 'failed', reason: 'Example stopped answering.', use: use('A1') });
  const page = render(load('start-empty'), { setup: full(), plugins: async () => ({ plugins: [one, plugin({ id: 'bare', name: 'Bare', group: 'networks' })] }) });
  await openPlugins(page);
  assert.equal(rowOf(page, 'Bare').querySelectorAll('[role="switch"]').length, 0);
  const core = presses();
  try {
    const state = () => page.button('Use Example').getAttribute('aria-checked');
    assert.equal(state(), 'true');
    one = { ...one, isOff: true, whenOff: 'Not asked.', use: use('A2') };
    page.click(page.button('Use Example'));
    await tick();
    await tick();
    assert.equal(state(), 'false');
    page.click(page.button('Use Example'));
    await tick();
    await tick();
    assert.deepEqual(core.sent, [
      ['/api/plugins/example/settings', { key: 'use', version: 'A1', value: false }], ['/api/plugins/example/settings', { key: 'use', version: 'A2', value: true }],
    ]);
    assert.deepEqual(page.setupPosts, []);
  } finally { core.restore(); }
  page.unmount();
});

test('K28, X26: a phone sees the pilot\'s own profiles without a switch and without their folder', async () => {
  const page = render(load('start-empty'), { setup: full(), plugins: only(...ownProfiles(true)), lock: { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' } });
  await openPlugins(page);
  assert.deepEqual(names(page), ['Example XTWN', 'Example XJET', 'broken.json']);
  assert.equal(page.all('.wp-conn-group [role="switch"]').length, 0);
  assert.equal(page.text('.wp-flow-foot'), 'Your own profiles are files in one folder. Change this on the PC.Read again');
  page.unmount();
});

test('until its account is there a row holds only the field for it, with Save as the primary', async () => {
  const page = render(load('start-empty'), { setup: full({ identifier: null, simbrief: 'none', proof: null }) });
  await openPlugin(page, 'SimBrief');
  assert.equal(rowOf(page, 'SimBrief').querySelector('.wp-flow-step__state')!.textContent, 'Not set up');
  assert.equal(input(page, 'SimBrief Pilot ID or username').placeholder, 'Pilot ID or username');
  assert.match(page.button('Save: SimBrief Pilot ID or username').className, /--primary/);
  assert.equal(page.all('.wp-flow-step__panel :is([role="switch"], .wp-conn__quiet)').length, 0);
  page.unmount();
});

test('a number is held to the range it is declared with', async () => {
  const setting: PluginSetting = { key: 'n', kind: 'number', label: 'How many', value: 3, min: 1, max: 9, save: { route: '/api/setup/example', field: 'n' }, canChange: true };
  const page = render(load('start-empty'), { setup: full(), plugins: only(plugin({ settings: [setting] })) });
  await openPlugin(page, 'Example Tool');
  for (const bad of ['0', '10', '2.5', 'x']) {
    type(input(page, 'How many'), bad);
    page.click(page.button('Save: How many'));
    await tick();
    assert.equal(field(page, 'How many').querySelector('.wp-field__error')!.textContent, 'Choose a whole number from 1 to 9.', bad);
  }
  assert.equal(page.setupPosts.length, 0);
  page.unmount();
});

test('the sign-in line follows the live session, and a failed plugin can\'t tell', async () => {
  const snapshot = load('start-empty');
  snapshot.sessions = { vatsim: 'signedOut' };
  const page = render(snapshot, { setup: full() });
  await openPlugin(page, 'VATSIM');
  assert.match(page.text('.wp-conn__more'), /VATSIM sign-in: Not signed in/);
  page.click(page.button('Sign in to VATSIM'));
  assert.deepEqual(page.signIns, ['vatsim']);
  page.update({ ...snapshot, sessions: { vatsim: 'signedIn' } });
  await tick();
  assert.match(page.text('.wp-flow-step__panel'), /VATSIM sign-in: Signed in/);
  page.unmount();

  const broken = catalogueFor(full(), { vatsim: 'signedOut' });
  broken.plugins.find((p) => p.id === 'vatsim')!.state = 'failed';
  const failed = render(snapshot, { setup: full(), plugins: async () => broken });
  await openPlugin(failed, 'VATSIM');
  assert.match(failed.text('.wp-flow-step__panel'), /VATSIM sign-in: Can't tell while it has failed/);
  assert.throws(() => failed.button('Sign in to VATSIM'));
  failed.unmount();
});

test('a failed SimBrief shows the help in the place of the plan it told of before', async () => {
  const broken = catalogueFor(full());
  const page = render(load('start-empty'), { setup: full(), plugins: async () => broken });
  await openPlugin(page, 'SimBrief');
  const help = () => field(page, 'SimBrief Pilot ID or username').querySelector('.wp-field__help')!.textContent!;
  assert.match(help(), /^Latest plan there/);
  page.unmount();
  broken.plugins.find((p) => p.id === 'simbrief')!.state = 'failed';
  const after = render(load('start-empty'), { setup: full(), plugins: async () => broken });
  await openPlugin(after, 'SimBrief');
  assert.equal(field(after, 'SimBrief Pilot ID or username').querySelector('.wp-field__help')!.textContent, broken.plugins.find((p) => p.id === 'simbrief')!.settings.find((s) => s.key !== 'signIn' && s.help)!.help);
  after.unmount();
});

test('the current page is brought into sight on a phone', async () => {
  media.phone = true;
  const proto = window.HTMLElement.prototype as unknown as Record<string, unknown>;
  const box = window.Element.prototype.getBoundingClientRect;
  Object.defineProperty(proto, 'scrollWidth', { value: 700, configurable: true });
  Object.defineProperty(proto, 'clientWidth', { value: 300, configurable: true });
  window.Element.prototype.getBoundingClientRect = function at(this: Element) {
    return (this.tagName === 'A' ? { left: 400, right: 480, width: 80 } : { left: 0, right: 300, width: 300 }) as DOMRect;
  };
  try {
    const page = render(load('start-empty'), { setup: full() });
    await openPlugins(page);
    assert.ok(page.find('.wp-settings__nav').scrollLeft > 0);
    page.unmount();
  } finally {
    window.Element.prototype.getBoundingClientRect = box;
    delete proto.scrollWidth;
    delete proto.clientWidth;
    media.phone = false;
  }
});
