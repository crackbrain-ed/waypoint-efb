import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { findHelp, findHosts, findLink } from './findHelp.ts';
import type { Plugin, PluginCatalogue, PluginSetting, SetupView } from './state.ts';
import { act, close, document, media, render, window, type Page } from './testing/dom.ts';
import { accountOf, field, input, lineOf, link, openAccount, openFlows, openPlugin, openPlugins, rowOf, type } from './testing/flows.ts';
import { catalogue, catalogueFor, pcOnly } from './testing/plugins.ts';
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
  assert.deepEqual(page.all('.wp-conn-group__title').map((t) => t.textContent), ['Networks', 'Apps on this PC']);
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
  for (const [id, help] of Object.entries(findHelp)) assert.equal(findLink(help), help.link, id);
  const to = (url: string) => findLink({ steps: [], cant: '', link: { url, words: 'x' } });
  for (const url of ['http://my.vatsim.net', 'https://my.vatsim.net.example', 'https://example.com/my.vatsim.net', 'javascript:alert(1)', 'nothing', 'https://my.vatsim.net@example.com']) {
    assert.equal(to(url), null, url);
  }
  assert.ok(findHosts.every((h) => to(`https://${h}/`)));
});

test('no plugin is named in the components of the section', () => {
  for (const f of ['PluginsPage', 'PluginRow', 'PluginField', 'AirlineLines']) {
    const source = readFileSync(new URL(`components/${f}.tsx`, import.meta.url), 'utf8');
    for (const { id } of catalogue().plugins) assert.ok(!new RegExp(`['"\`]${id}['"\`]`).test(source), `${f}: ${id}`);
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
  assert.deepEqual(page.setupPosts, [['simbrief', { from: 'connections', value: 'other-pilot' }], ['fr24-ceiling', { ceiling: 500 }]]);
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

test('Back after another place was chosen changes nothing, and Alt with the left arrow goes back where the browser\'s keys are out', async () => {
  const page = render(load('start-empty'), { setup: full() });
  await openAccount(page, 'vAMSYS');
  page.click(link(page, 'Logbook'));
  await tick();
  await goBack(() => window.history.back());
  assert.equal(page.text('.wp-nav-rail__item[aria-current="page"]'), 'Logbook');
  await openAccount(page, 'VATSIM');
  await goBack(() => page.key('ArrowLeft', { altKey: true }));
  assert.equal(focused(), accountOf(page, 'VATSIM'));
  page.unmount();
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

test('X31: opening and closing the section and every row posts nothing', async () => {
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
  assert.equal(rows, 7, 'each opened once');
  page.click(link(page, 'Appearance'));
  await tick();
  assert.deepEqual([page.setupPosts, page.signIns, page.planned, page.listed, page.started, page.checks], [[], [], [], [], [], 0]);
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
  assert.match(failed.text('.wp-flow-step__panel'), /VATSIM sign-in: Can't tell/);
  assert.throws(() => failed.button('Sign in to VATSIM'));
  failed.unmount();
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
