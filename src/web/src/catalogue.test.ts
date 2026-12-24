// The page draws every tool from what the core says of it: as text, with a link only to the plugin's own hosts, and with plain tiles
// while the core has said nothing.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import type { PluginCatalogue, SetupView } from './state.ts';
import { act, close, createElement, createRoot, document, pageTools, render, source, type Page } from './testing/dom.ts';
import { openFlows, openPlugins } from './testing/flows.ts';
import { catalogue, catalogueFor, cataloguePage, wholeCatalogue } from './testing/plugins.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import * as tools from './tools.ts';
import { hasPlan, isAirline, isOnline, networkOf, scenarioName, scenarioTable } from './viewModel.ts';

const { useCatalogue } = await source('/src/useCatalogue.ts') as typeof import('./useCatalogue.ts');
const { usePlugins } = await source('/src/usePlugins.ts') as typeof import('./usePlugins.ts');
after(close);
afterEach(() => pageTools.learn(wholeCatalogue()));
const tick = () => act(async () => {});
const TAG = '<img src=x onerror=alert(1)>';

/** The whole catalogue with markup in every text a plugin declares. */
function tagged(): PluginCatalogue {
  const said = wholeCatalogue();
  const page = said.page!;
  return {
    plugins: said.plugins.map((p) => ({ ...p, name: `${TAG} ${p.name}`, benefit: `${TAG} benefit`, icon: `route"${TAG}`, tint: `olive"${TAG}` })),
    page: {
      ...page, tiles: page.tiles.map((t) => ({ ...t, name: `${TAG} ${t.name}` })),
      about: page.about.map((a) => ({ ...a, called: `${TAG} called`, help: a.help && { ...a.help, steps: [`${TAG} step`], cant: `${TAG} cant`, words: a.help.link && `${TAG} words` } })),
    },
  };
}

test('risk 1: what a plugin says of itself is text on every page that draws it', async () => {
  pageTools.learn(tagged());
  const view = loadSetup('connections');
  Object.assign(view.flows!.vamsysVatsim.find((l) => l.id === 'pegasus')!, { state: 'missing' });
  for (const line of view.flows!.vamsysVatsim) Object.assign(line, { name: `${TAG} ${line.name}`, does: `${TAG} does` });
  let page = render(load('start-empty'), { setup: view, plugins: async () => tagged() });
  await openFlows(page, `${TAG} vAMSYS`, `${TAG} VATSIM`);
  const help = page.find('.wp-find-help[data-help="pegasus"]').textContent!;
  assert.ok(help.includes(`${TAG} step`) && help.includes(`${TAG} cant`), help);
  assert.ok(page.app.textContent!.includes(`${TAG} does`));
  assert.equal(page.all('img, [onerror]').length, 0);
  await openPlugins(page);
  assert.ok(page.app.textContent!.includes(`${TAG} benefit`));
  assert.equal(page.all('.wp-conn-group img, [onerror]').length, 0);
  page.unmount();
  // A flight's own tiles and weather, and the first run.
  page = render(load('vatsim-connect'), { setup: view });
  assert.equal(page.all('[onerror]').length, 0);
  page.unmount();
  const first = load('start-empty');
  first.setup = { ...first.setup, stored: false };
  page = render(first, { setup: { ...loadSetup('connections'), stored: false } as SetupView });
  await tick();
  assert.equal(page.all('[onerror]').length, 0);
  page.unmount();
});

test('risk 1: markup is set in one place, from the drawings the page is built with', () => {
  const files = ['', 'components/'].flatMap((folder) => readdirSync(new URL(folder || '.', import.meta.url)).filter((f) => /\.tsx?$/.test(f) && !f.includes('.test.')).map((f) => folder + f));
  assert.ok(files.length > 100);
  const sets = files.filter((f) => /dangerouslySetInnerHTML|innerHTML\s*=|insertAdjacentHTML|srcDoc/.test(readFileSync(new URL(f, import.meta.url), 'utf8')));
  assert.deepEqual(sets, ['components/AppIcon.tsx']);
});

test('risk 1: a help whose link leads elsewhere is drawn without it, and the address is nowhere', async () => {
  const { FindHelp } = await source('/src/components/FindHelp.tsx');
  for (const link of ['http://vamsys.io/select', 'https://example.com/select', 'https://vamsys.io.example/select', 'javascript:alert(1)', 'https://vamsys.io@example.com/']) {
    const said = wholeCatalogue();
    said.page!.about.find((a) => a.id === 'vamsys')!.help!.link = link;
    pageTools.learn(said);
    const host = document.body.appendChild(document.createElement('div'));
    const root = createRoot(host);
    act(() => root.render(createElement(FindHelp, { id: 'vamsys' })));
    assert.equal(host.querySelectorAll('.wp-find-help__steps li').length, 2, link);
    assert.equal(host.querySelectorAll('a').length, 0, link);
    assert.ok(!host.innerHTML.includes(link), link);
    act(() => root.unmount());
    host.remove();
  }
});

test('risk 2: an answer of an earlier wayPoint, without the part for the page, takes nothing away', () => {
  pageTools.learn(catalogue());
  assert.equal(pageTools.toolOf('vamsys').name, 'vAMSYS');
  assert.equal(pageTools.roleOf('vpilot'), 'client');
  // One of the pilot's own files is no tool, and a plugin takes neither the sim's place nor the start's.
  const said = wholeCatalogue();
  said.plugins.push({ ...said.plugins[0], id: 'msfs2024', name: 'Other' }, { ...said.plugins[0], id: 'example-own', name: 'Own', yours: true });
  pageTools.learn(said);
  assert.equal(pageTools.toolOf('msfs2024').name, 'MSFS 2024');
  assert.equal(pageTools.knownTool('example-own'), null);
});

test('risk 4: without the catalogue every line of a flow stands, with a plain tile, and no switch posts a guess', async () => {
  pageTools.learn(null);
  const view = loadSetup('connections');
  const page = render(load('start-empty'), { setup: view, plugins: async () => { throw new Error("wayPoint isn't answering"); } });
  await openFlows(page);
  assert.deepEqual(page.all('.wp-flow-step__name').map((n) => n.textContent), view.flows!.vamsysVatsim.map((l) => l.name));
  assert.equal(page.all('.wp-flow-step .wp-icon-tile').length, view.flows!.vamsysVatsim.length);
  assert.equal(page.find<HTMLButtonElement>('.wp-switch[aria-label="vPilot"]').disabled, true);
  for (const press of page.all('.wp-flow-step .wp-switch')) page.click(press);
  await tick();
  const guessed = page.setupPosts.filter(([step, body]) => step === 'apps/app' && ['vpilot', 'pegasus', 'activeSky'].includes((body as { id: string }).id));
  assert.deepEqual(guessed, []);
  assert.equal(pageTools.toolOf('vamsys').name, 'vamsys');
  assert.equal(pageTools.toolOf('msfs2024').name, 'MSFS 2024');
  // It comes: the page draws itself anew.
  act(() => pageTools.learn(wholeCatalogue()));
  assert.equal(page.find<HTMLButtonElement>('.wp-switch[aria-label="vPilot"]').disabled, false);
  page.unmount();
  // The core is lost: the page says so, and is not blank.
  pageTools.learn(null);
  const lost = render(load('start-empty'), { setup: view, lost: true });
  assert.ok(lost.text().length > 50);
  lost.unmount();
});

test('risk 3 and 4: it is read when the page is open to the pilot, again after a lock and a loss, and again when it failed', async () => {
  pageTools.learn(null);
  let reads = 0, fails = true;
  const get = async () => { reads++; if (fails) throw new Error('no'); return wholeCatalogue(); };
  const waits: (() => void)[] = [];
  const real = window.setTimeout;
  window.setTimeout = ((fn: () => void, ms: number) => (ms === 5000 ? waits.push(fn) : real(fn, ms))) as typeof window.setTimeout;
  try {
    const Reads = ({ lost, locked }: { lost: boolean; locked: boolean }) => { useCatalogue(get, lost, locked); return null; };
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    const show = (lost: boolean, locked: boolean) => act(async () => root.render(createElement(Reads, { lost, locked })));
    await show(false, true);
    assert.equal(reads, 0, 'locked');
    await show(true, false);
    assert.equal(reads, 0, 'lost');
    await show(false, false);
    assert.deepEqual([reads, waits.length, pageTools.knownTool('vamsys')], [1, 1, null]);
    fails = false;
    await act(async () => waits.pop()!());
    assert.deepEqual([reads, pageTools.toolOf('vamsys').name], [2, 'vAMSYS']);
    await show(false, true);
    await show(false, false);
    assert.equal(reads, 3);
    act(() => root.unmount());
  } finally { window.setTimeout = real; }
});

test('until the core has said it an ask is at a plain tile, not at one of wayPoint\'s own', () => {
  tools.learn(null);
  for (const scenario of ['vamsysVatsim', null]) {
    const tile = tools.toolOf(tools.toolOfAsk('startPegasus', scenario));
    assert.deepEqual([tile.name, tile.icon], ['An app', 'unknown']);
  }
  tools.learn(wholeCatalogue());
  assert.deepEqual(['startPegasus', 'startRest', 'example'].map((ask) => tools.toolOf(tools.toolOfAsk(ask, 'vamsysVatsim')).name), ['vAMSYS Pegasus', 'wayPoint', 'An app']);
});

test('an older answer never takes the place of a newer one, whichever of the two readers asked', async () => {
  pageTools.learn(null);
  const named = (name: string) => { const said = wholeCatalogue(); said.plugins.find((p) => p.id === 'vamsys')!.name = name; return said; };
  const waits: ((said: PluginCatalogue) => void)[] = [];
  const get = () => new Promise<PluginCatalogue>((done) => waits.push(done));
  const Reads = () => { useCatalogue(get, false, false); return null; };
  const Section = () => { usePlugins(get, 'a', false); return null; };
  const root = createRoot(document.body.appendChild(document.createElement('div')));
  await act(async () => root.render(createElement(Reads)));
  await act(async () => root.render(createElement('div', null, createElement(Reads), createElement(Section))));
  // The page's own first question and its second were asked before the section's.
  assert.ok(waits.length >= 2);
  await act(async () => waits.at(-1)!(named('Newer')));
  assert.equal(pageTools.toolOf('vamsys').name, 'Newer');
  await act(async () => waits.slice(0, -1).forEach((done) => done(named('Older'))));
  assert.equal(pageTools.toolOf('vamsys').name, 'Newer');
  act(() => root.unmount());
});

const kept = (canChange: boolean) => ({ id: 'fr24', name: 'Flightradar24', label: 'API key', remove: { route: '/api/setup/fr24/remove' }, canChange });
const refused = (view: SetupView, canChange = true): PluginCatalogue => {
  const said = catalogueFor(view);
  return { plugins: said.plugins.filter((p) => p.id !== 'fr24'), page: { ...said.page!, kept: [kept(canChange)] } };
};

test('a key whose plugin is out has its one press, on the PC only, and nothing of the key is on the page', async () => {
  const view: SetupView = { ...loadSetup('vamsys-connections'), realWorld: { hasKey: true, last4: '9417', ceiling: 1234, monthUsed: 34, left: 1200, fr24Last30Days: 34, usageReadAt: null, source: 'fr24' } };
  let there = true;
  const page = render(load('start-empty'), {
    setup: view, plugins: async () => (there ? refused(view) : { ...refused(view), page: cataloguePage() }),
    postSetup: async () => { there = false; return view; },
  });
  await openPlugins(page);
  assert.ok(!page.app.innerHTML.includes('9417'));
  assert.match(page.text(), /Flightradar24: API key/);
  page.click(page.button('Remove: Flightradar24, API key'));
  await tick();
  assert.deepEqual(page.setupPosts, [['fr24/remove']]);
  await tick();
  assert.equal(page.all('[aria-label="Saved keys"]').length, 0, 'gone with the key');
  page.unmount();
  const phone = render(load('start-empty'), { setup: view, plugins: async () => refused(view, false) });
  await openPlugins(phone);
  assert.match(phone.text('[aria-label="Saved keys"]'), /Change this on the PC\.$/);
  assert.equal(phone.all('[aria-label="Saved keys"] button').length, 0);
  phone.unmount();
});

test('the airline\'s filing names the network the flight is on', () => {
  const said = wholeCatalogue();
  said.plugins.push({ ...said.plugins[0], id: 'example-net', name: 'Example Net' });
  said.page!.scenarios.find((s) => s.id === 'vamsysVatsim')!.network = 'example-net';
  pageTools.learn(said);
  const snapshot = load('vamsys-submit');
  snapshot.flight!.network!.filing.canOpen = false;
  const page: Page = render(snapshot);
  assert.match(page.text(), /Press Send to Example Net on your booking at your airline's site\./);
  page.unmount();
});

/** A way of another wayPoint: each of the shipped ones with a network, flown on Example Net. */
function invented(): PluginCatalogue {
  const said = wholeCatalogue();
  said.plugins.push({ ...said.plugins.find((p) => p.id === 'vatsim')!, id: 'example-net', name: 'Example Net' });
  said.page!.about.push({ id: 'example-net', role: 'network' });
  const ways = said.page!.scenarios.filter((s) => s.network).map((s) => ({ ...s, id: `${s.id}-example`, network: 'example-net' }));
  said.page!.scenarios.push(...ways);
  return said;
}

test('a flight of a way the page does not bring is drawn as any other, by its own network\'s name', async () => {
  const names = readdirSync(new URL('../../../tests/fixtures/snapshots/', import.meta.url)).filter((f) => f.endsWith('.json')).map((f) => f.slice(0, -5))
    .filter((n) => ['vamsysVatsim', 'simbriefVatsim'].includes(load(n).flight?.start?.scenario ?? ''));
  assert.ok(names.length > 20, String(names.length));
  const left = new Set<string>();
  let told = 0;
  for (const name of names) {
    pageTools.learn(invented());
    const snapshot = load(name);
    const words = async (scenario: string) => {
      const page = render({ ...snapshot, flight: { ...snapshot.flight!, start: { ...snapshot.flight!.start!, scenario } } });
      await tick();
      const text = page.app.textContent!;
      page.unmount();
      return text;
    };
    const own = snapshot.flight!.start!.scenario;
    const [before, now] = [await words(own), await words(`${own}-example`)];
    assert.equal(now.replaceAll('Example Net', 'VATSIM'), before, name);
    assert.ok(!before.includes('Example Net'), name);
    told += now.split('Example Net').length - 1;
    // What the core has said into the example, the product sentences of a screen, and the choice on Fly, keep its name.
    for (const [m] of now.matchAll(/.{0,16}VATSIM( Radar)?/g)) if (!/Connect to VATSIM|Disconnect from VATSIM|answer from VATSIM|myVATSIM|[Nn]etwork VATSIM|Send to VATSIM|VATSIM Radar|Filed on VATSIM|g your plan and VATSIM|and waits for VATSIM|ng your plan on VATSIM|XAMPLE2 on VATSIM|Your own routeVATSIM/.test(m)) left.add(m);
  }
  assert.ok(told > names.length, String(told));
  assert.deepEqual([...left], []);
});

test('a way is named by who flies it and on what', () => {
  tools.learn(invented());
  const said = invented();
  said.page!.scenarios.push(
    { id: 'planner-offline', tools: [], planner: 'simbrief', asks: {} }, { id: 'airline-offline', tools: [], airline: 'example-net', asks: {} }, { id: 'nothing', tools: [], asks: {} });
  tools.learn(said);
  assert.deepEqual(['vamsysVatsim-example', 'simbriefVatsim-example', 'planner-offline', 'airline-offline', 'nothing', 'gone'].map(scenarioName),
    ['vAMSYS online on Example Net', 'SimBrief and Example Net', 'SimBrief offline', 'Example Net offline', 'Free flight', 'A scenario this page does not know']);
  assert.deepEqual([isOnline('nothing'), hasPlan('nothing'), isAirline('airline-offline'), hasPlan('airline-offline')], [false, false, true, false]);
  // The five the page brings have the names they always had, and the same come out of the catalogue.
  for (const s of scenarioTable) {
    said.page!.scenarios.push({ ...said.page!.scenarios.find((w) => w.id === s.id)!, id: `as-${s.id}` });
    tools.learn(said);
    assert.deepEqual([scenarioName(`as-${s.id}`), isOnline(`as-${s.id}`), hasPlan(`as-${s.id}`), isAirline(`as-${s.id}`)], [scenarioName(s.id), s.online, s.hasPlan, s.airline]);
  }
  assert.deepEqual([networkOf('vamsysVatsim-example'), networkOf('vamsysVatsim'), networkOf('gone'), networkOf(null)], ['Example Net', 'VATSIM', 'the network', 'VATSIM']);
  // Before the catalogue is there, wayPoint's own flights are told as ever: nothing flickers.
  tools.learn(null);
  assert.deepEqual(scenarioTable.map((s) => scenarioName(s.id)), ['vAMSYS online on VATSIM', 'vAMSYS offline', 'SimBrief and VATSIM', 'SimBrief offline', 'Free flight']);
  assert.deepEqual([networkOf('simbriefVatsim'), networkOf(undefined), networkOf('vamsysVatsim-example')], ['VATSIM', 'VATSIM', 'the network']);
  tools.learn(wholeCatalogue());
});

test('no table of the page names a plugin any more', () => {
  const ids = catalogue().plugins.map((p) => p.id);
  assert.ok(ids.length > 8);
  for (const f of ['tools.ts', 'findHelp.ts', 'asks.ts', 'useCatalogue.ts', 'barModel.ts', 'components/FlowsPage.tsx', 'components/KeptKeys.tsx', 'components/FindHelp.tsx', 'components/ToolTile.tsx', 'components/StartingRun.tsx', 'components/SwapSheet.tsx']) {
    const code = readFileSync(new URL(f, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '');
    for (const id of ids) {
      const times = code.match(new RegExp(`['"]${id.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}['"]`, 'g'))?.length ?? 0;
      // The setup step /api/setup/pegasus, a public name an earlier page knows.
      assert.equal(times, f === 'components/FlowsPage.tsx' && id === 'pegasus' ? 1 : 0, `${f}: ${id}`);
    }
  }
});
