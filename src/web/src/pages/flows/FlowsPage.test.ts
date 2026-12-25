// The Flows page of the new look, with the numbered risks of task F1. The second half goes through what flows, yourApps, startOrder and
// appRows hold for today's page, press by press.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { SetupView } from '../../state.ts';
import { close, document, type Page } from '../../testing/dom.ts';
import { twoWeathers } from '../../testing/covered/flows.ts';
import { type } from '../../testing/flows.ts';
import { dialog, openFlowsPage, row, step, tick } from '../../testing/flowsLine.ts';
import { change, flowsSetup, flowsViews, plugOff, type FlowsView } from '../../testing/flowsViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const refuse = (message: string) => ({ error: { code: 'refused', message } });
type Opened = Awaited<ReturnType<typeof openFlowsPage>>;
const names = (page: Page) => page.all('.wl-app-rows__app .wl-app-rows__name').map((n) => (n.tagName === 'BUTTON' ? n.firstElementChild! : n).firstChild!.textContent!);
const parts = (page: Page) => page.all('.wl-app-rows__part').map((p) => p.textContent);
/** The figure rolls over the ten digits; what is read out is the number. */
const figure = (page: Page) => page.find('[data-v="flows.count"]').textContent!.replace('0123456789', '').replace(/does (\d) of/, 'does$1of');
const control = (page: Page, id: string) => step(page, id).querySelector<HTMLButtonElement>('.wl-step-list__control');
const does = (page: Page) => page.all('.wl-step-list__step').map((s) => `${s.dataset.step} ${s.dataset.on}`);
/** The core answers what was sent last with the setup as it is then. */
async function saved({ sent, holds }: Opened, to: (view: SetupView) => void = () => {}) {
  const view = structuredClone(holds.view);
  to(view);
  view.version = `${view.version}+`;
  holds.view = view;
  await sent.at(-1)!.answer(view);
  await tick();
}
async function pick(page: Page, box: string, option: string) {
  page.click(page.find(`${box} .wl-select-box`));
  await tick();
  const at = [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.startsWith(option));
  assert.ok(at, `no option ${option}`);
  page.click(at);
  await tick();
}
const said = ({ sent }: Opened) => { const { url, body } = sent.at(-1)!, { version, ...more } = body as Record<string, unknown>; assert.ok(version, 'every change names the setup it was made on'); return [url.replace('/api/setup/', ''), more]; };

test('the head says how many steps wayPoint does, and the two choices change which steps show', async () => {
  const told = await openFlowsPage(), { page, sent, press } = told;
  assert.deepEqual([figure(page), page.find('[data-v="flows.yours"] .wl-said').textContent], ['wayPoint does5of 6 steps', 'Yours: send the report. Last flown 20 Dec.']);
  assert.deepEqual(does(page), ['book true', 'plan true', 'file true', 'start true', 'connect true', 'report false']);
  await press('[data-press="flows.network"][value="offline"]');
  assert.deepEqual(does(page).map((s) => s.split(' ')[0]), ['book', 'plan', 'start', 'report']);
  await pick(page, '.wl-page-flows__pick', 'Example Plans');
  assert.deepEqual(does(page).map((s) => s.split(' ')[0]), ['plan', 'start']);
  assert.match(page.find('[data-v="flows.yours"]').textContent!, /^You only press Dispatch\./);
  await pick(page, '.wl-page-flows__pick', 'Free flight');
  assert.deepEqual([does(page).map((s) => s.split(' ')[0]), page.all('[data-press="flows.network"]').length], [['start'], 0]);
  assert.equal(figure(page), 'wayPoint does1of 1 step');
  assert.deepEqual(sent.map((s) => s.url), [], 'to look at a flow changes nothing');
  told.end();
});

test('risk 1: for the report and the filing the switch, the words and the line are those of the saved setting, on and off', async () => {
  for (const on of [true, false]) {
    const view = flowsViews.line();
    view.view.fileForMe = on;
    view.view.pegasus.submit = on;
    // The core's own line may still say the other: the saved setting is what counts.
    const told = await openFlowsPage(view), { page } = told;
    for (const id of ['file', 'report']) {
      assert.deepEqual([control(page, id)!.getAttribute('aria-checked'), step(page, id).dataset.on], [`${on}`, `${on}`], id);
    }
    assert.equal(step(page, 'report').querySelector('.wl-step-list__by')!.textContent, on ? 'wayPoint submits it in Example Tracker' : 'You press Submit');
    told.end();
  }
  const css = readFileSync(new URL('../../../../../design-system/line/components/step-list.css', import.meta.url), 'utf8');
  assert.match(css, /::before \{[^}]*dotted/);
  assert.match(css, /\[data-on="true"\][^{]*::before \{[^}]*solid/);
});

test('risk 1: a switch waits for the core, a refusal is told at its step, and it shows nothing that was not saved', async () => {
  const told = await openFlowsPage(), { page, sent } = told;
  page.click(control(page, 'report')!);
  await tick();
  assert.deepEqual(said(told), ['track/submit', { on: true }]);
  assert.deepEqual([control(page, 'report')!.getAttribute('aria-checked'), control(page, 'report')!.getAttribute('aria-busy')], ['false', 'true']);
  page.click(control(page, 'report')!);
  assert.equal(sent.length, 1, 'no second press while the first is saved');
  await sent[0].answer(refuse('The core says no.'), 409);
  await tick();
  assert.equal(control(page, 'report')!.getAttribute('aria-checked'), 'false');
  assert.match(step(page, 'report').querySelector('.wl-step-list__notes')!.textContent!, /The core says no\./);
  page.click(control(page, 'report')!);
  await tick();
  await saved(told, (v) => { v.pegasus.submit = true; });
  assert.deepEqual([control(page, 'report')!.getAttribute('aria-checked'), step(page, 'report').dataset.on, figure(page)], ['true', 'true', 'wayPoint does6of 6 steps']);
  told.end();
});

test("each step's switch posts its own setting, and the report has none while the flight is not handled", async () => {
  const told = await openFlowsPage({ ...flowsViews.line(), scenario: 'simbriefVatsim' }), { page } = told, sent: unknown[] = [];
  for (const id of ['plan', 'file', 'start', 'connect']) { page.click(control(page, id)!); await tick(); sent.push(said(told)); await saved(told); }
  told.end();
  const view = flowsViews.report();
  view.view.pegasus.on = false;
  const other = await openFlowsPage(view);
  assert.equal(control(other.page, 'report')!.disabled, true);
  assert.match(step(other.page, 'report').textContent!, /only while it handles the flight there/);
  other.page.click(other.page.find('[data-step="report"] .wl-page-flows__open [role="switch"]'));
  await tick();
  sent.push(said(other));
  await saved(other);
  other.page.click(control(other.page, 'book')!);
  await tick();
  sent.push(said(other));
  assert.deepEqual(sent, [['simbrief/make', { on: false }], ['vatsim/window', { on: false }], ['starting', { on: false }], ['chat/connect', { on: false }], ['track', { on: true }], ['airline/window', { on: false }]]);
  other.end();
});

test('risk 1: drawing, opening and shutting everything posts nothing, and nothing here speaks of the check for humans', async () => {
  for (const make of Object.values(flowsViews)) {
    const told = await openFlowsPage(make()), { page, press } = told;
    for (const id of page.all('.wl-step-list__step').map((s) => s.dataset.step!)) {
      const open = `[data-step="${id}"] > [aria-expanded]`;
      if (page.find(open).getAttribute('aria-expanded') === 'false') await press(open);
      for (const app of page.all('[data-opens]').map((a) => a.dataset.opens!)) await press(`[data-opens="${app}"]`);
      assert.doesNotMatch(document.body.textContent!, /captcha|human|robot/i);
      await press(open);
    }
    assert.deepEqual(told.sent.map((s) => s.url), []);
    told.end();
  }
});

test('risk 3: on a device no app of the pilot can be changed, moved, added or forgotten, and the list says where', async () => {
  const told = await openFlowsPage(flowsViews.device()), { page, press } = told;
  for (const id of page.all('[data-opens]').map((a) => a.dataset.opens!)) {
    await press(`[data-opens="${id}"]`);
    for (const one of ['flows.app.on', 'flows.app.moment', 'flows.app.close', 'flows.app.options', 'flows.app.forget', 'flows.move', 'flows.swap', 'flows.suggested', 'flows.scan', 'flows.add.open']) assert.equal(page.all(`[data-press="${one}"]`).length, 0, `${one} at ${id}`);
  }
  assert.equal(row(page, 'Example Moving Map').querySelector('.wl-app-rows__end')!.textContent, 'On');
  assert.match(step(page, 'start').textContent!, /The start order can be changed only on the PC\./);
  assert.doesNotMatch(document.body.innerHTML, /\.exe|[A-Z]:\\/);
  // What a phone may switch today it may still: a tick of a tool, and the steps.
  page.click(row(page, 'Example Weather').querySelector('[role="switch"]')!);
  await tick();
  assert.deepEqual(said(told), ['starting/tool', { id: 'wx', start: false }]);
  told.end();
});

test('risk 4: "Not found", "Not set up" and "Not signed in" keep their sign and their words, at a step and at an app', async () => {
  const told = await openFlowsPage(flowsViews.marks()), { page, press } = told;
  const mark = (of: Element) => { const at = of.querySelector('[data-tone="caution"]')!; return [at.textContent, (at.closest('.wl-step-list__state') ?? at).querySelectorAll('svg').length]; };
  assert.deepEqual(['plan', 'file', 'connect'].map((id) => mark(step(page, id))), [['Not set up', 1], ['Not signed in', 1], ['Not found', 1]]);
  await press('[data-step="start"] > [aria-expanded]');
  assert.deepEqual([mark(row(page, 'Example Client')), mark(row(page, 'Example Moving Map'))], [['Not found', 1], ['Not found', 1]]);
  await press('[data-opens="x-1"]');
  await press('[aria-label="Locate Example Moving Map"]');
  assert.match(dialog()!.textContent!, /^Add an app/);
  told.end();
});

const choices = { '/api/apps/choices?from=installed': () => ({ apps: [{ id: 'inst-1', name: 'Example Radar' }] }), '/api/apps/choices?from=running': () => ({ apps: [{ id: 'run-1', name: '<img src=x onerror=alert(1)>' }] }) };
test('risk 5: from every list "Add an app" sends the id the core gave and nothing else, once, and opens the app', async () => {
  for (const [tab, id, name] of [[null, 'inst-1', 'Example Radar'], ['running', 'run-1', '<img src=x onerror=alert(1)>'], ['browse', 'file-1', 'Example File']] as const) {
    const told = await openFlowsPage(flowsViews.apps(), { gets: choices }), { page, sent, press } = told;
    await press('[data-press="flows.add.open"]');
    if (tab) page.click(dialog()!.querySelector<HTMLElement>(`[value="${tab}"]`)!);
    await tick();
    if (tab === 'browse') {
      page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.add.browse"]')!);
      await tick();
      assert.equal(sent[0].url, '/api/apps/browse');
      await sent[0].answer({ app: { id, name } });
    } else {
      assert.equal(dialog()!.querySelector('img'), null);
      assert.ok(dialog()!.textContent!.includes(name));
      page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.on"]')!);
    }
    await tick();
    assert.deepEqual([dialog(), said(told)], [null, ['apps/app', { id, on: true }]]);
    await saved(told, (v) => { v.apps!.groups.at(-1)!.apps.push({ id, name, tool: false, on: true, moment: 'beforeSim', close: false, state: 'running' }); v.flows!.vamsysVatsim!.push({ ...v.flows!.vamsysVatsim!.find((l) => l.id === 'x-1')!, id, name }); });
    assert.equal(page.find(`[data-opens="${id}"]`).getAttribute('aria-expanded'), 'true');
    told.end();
  }
});

test('risk 6: a step or an app whose plugin is off keeps its place, is dotted, says so, leads to Plugins and is not counted', async () => {
  const before = await openFlowsPage(flowsViews.apps()), order = names(before.page), all = does(before.page).map((s) => s.split(' ')[0]);
  before.end();
  for (const [plugin, off] of [['site', ['book']], ['plans', ['plan', 'book', 'file', 'connect', 'report']], ['live', ['file']], ['chat', ['connect']], ['track', ['report']], ['wx', []]] as const) {
    const view = flowsViews.apps();
    view.view.pegasus.submit = true;
    const kept = JSON.stringify([view.view.bookForMe, view.view.fileForMe, view.view.vPilot.on, view.view.pegasus]);
    plugOff(view, plugin);
    const told = await openFlowsPage(view), { page } = told;
    assert.deepEqual([names(page), does(page).map((s) => s.split(' ')[0])], [order, all], plugin);
    const mine = does(page).filter((s) => s.endsWith('false')).map((s) => s.split(' ')[0]);
    assert.deepEqual(new Set(mine), new Set(off), plugin);
    assert.equal(figure(page), `wayPoint does${6 - off.length}of 6 steps`);
    // What needs a planner keeps its switch: only the plugin's own step has none.
    for (const id of plugin === 'plans' ? ['plan'] : off) {
      assert.equal(control(page, id), null, `${plugin}: ${id} has no switch`);
      assert.equal(step(page, id).querySelector(':scope > [data-press="plg.toPlugins"]')!.textContent, 'Plugins');
    }
    if (off.length) assert.match(step(page, off[0]).textContent!, /plugin off/);
    if (['chat', 'track', 'wx'].includes(plugin)) assert.match(row(page, view.catalogue.plugins.find((p) => p.id === plugin)!.name).textContent!, /plugin off.*Plugins$/);
    assert.equal(JSON.stringify([view.view.bookForMe, view.view.fileForMe, view.view.vPilot.on, view.view.pegasus]), kept, 'what is saved stays');
    assert.deepEqual(told.sent.map((s) => s.url), []);
    told.end();
  }
});

test('risk 6: with the planner off a saved step can still be switched off and on, and its switch stays', async () => {
  const view = flowsViews.line();
  view.view.pegasus.submit = true;
  plugOff(view, 'plans');
  const told = await openFlowsPage(view), { page, press } = told;
  const set = { file: (v: SetupView, on: boolean) => { v.fileForMe = on; }, connect: (v: SetupView, on: boolean) => { v.vPilot.on = on; }, report: (v: SetupView, on: boolean) => { v.pegasus.submit = on; }, book: (v: SetupView, on: boolean) => { v.bookForMe = on; } };
  for (const id of ['file', 'connect', 'report', 'book'] as const) {
    const now = () => [control(page, id)!.getAttribute('aria-checked'), step(page, id).dataset.on, /It needs Example Plans, which is off\./.test(step(page, id).textContent!)];
    assert.deepEqual(now(), ['true', 'false', true], id);
    await press(`[data-step="${id}"] > [aria-expanded]`);
    assert.ok(step(page, id).querySelector('[data-press="plg.toPlugins"]'), id);
    await press(`[data-step="${id}"] > [aria-expanded]`);
    for (const on of [false, true]) {
      page.click(control(page, id)!);
      await tick();
      assert.equal((said(told)[1] as { on: boolean }).on, on);
      await saved(told, (v) => set[id](v, on));
      assert.equal(control(page, id)!.getAttribute('aria-checked'), `${on}`);
      assert.equal(step(page, id).dataset.on, 'false');
    }
    assert.deepEqual(now(), ['true', 'false', true], id);
  }
  told.end();
});

test('a step whose app is not found is the pilot\'s in the count, the sentence and the line, and its switch says what is saved', async () => {
  for (const [app, id] of [['chat', 'connect'], ['track', 'report']] as const) {
    const view = flowsViews.line();
    view.view.pegasus.submit = true;
    for (const one of id === 'report' ? [app, 'report'] : [app]) change(view.view, one, { state: 'missing', byWayPoint: false, control: null });
    const told = await openFlowsPage(view), { page } = told;
    assert.deepEqual([figure(page), control(page, id)!.getAttribute('aria-checked'), step(page, id).dataset.on], ['wayPoint does5of 6 steps', 'true', 'false'], id);
    assert.match(page.find('[data-v="flows.yours"]').textContent!, id === 'report' ? /^Yours: send the report\./ : /^Yours: connect to the network\./);
    if (id === 'report') assert.match(step(page, id).textContent!, /You press Submit/);
    told.end();
  }
});

test('a program whose plugin is out, or that is not found, keeps the ticks wayPoint goes by', async () => {
  for (const more of [{ pluginOut: true }, {}]) {
    const view = flowsViews.apps();
    change(view.view, 'track', { state: 'missing', byWayPoint: false, control: null, ...more });
    view.view.closing.tools.push({ id: 'track', close: true } as SetupView['closing']['tools'][number]);
    const told = await openFlowsPage(view), { page, press } = told;
    await press('[data-opens="track"]');
    await press('[aria-label="Close Example Tracker after the flight"]');
    assert.deepEqual(said(told), ['closing/tool', { id: 'track', close: false }]);
    await saved(told, (v) => { v.closing.tools.at(-1)!.close = false; });
    assert.equal(page.find('[aria-label="Close Example Tracker after the flight"]').getAttribute('aria-checked'), 'false');
    await press('[aria-label="Start Example Tracker"]');
    assert.deepEqual(said(told), ['starting/tool', { id: 'track', start: false }]);
    told.end();
  }
});

test('a second quick press on an arrow waits for the order to be saved: nothing moves twice or over MSFS', async () => {
  const told = await openFlowsPage(flowsViews.apps()), { page, sent } = told, later = page.find('[data-app="wx"][data-way="later"]');
  page.click(later);
  page.click(later);
  await tick();
  page.click(page.find('[data-app="x-1"][data-way="later"]'));
  await tick();
  assert.equal(sent.length, 1);
  await saved(told);
  await tick();
  assert.equal(sent.length, 1, 'nothing waited behind it');
  told.end();
});

test('risk 6: "Plugins" and the account lead to the row in Settings', async () => {
  // The network has an account too: its plugin is off, so the row in Plugins is the one.
  for (const [view, press, row] of [['off', '[data-step="file"] > [data-press="plg.toPlugins"]', 'plugin-live'], ['marks', '[data-step="plan"] > [data-press="plg.toAccount"]', 'account-plans']] as const) {
    const told = await openFlowsPage(flowsViews[view]()), { page } = told;
    await told.press(press);
    for (let i = 0; i < 200 && document.activeElement?.id !== row; i++) await tick();
    assert.equal(document.activeElement!.id, row, page.all('.wl-page-settings .wl-row__name').map((n) => n.id).join());
    told.end();
  }
});

test('the control of a step is never the switch of Plugins, and an app without a plugin has its switch here', async () => {
  const told = await openFlowsPage(flowsViews.apps()), { page } = told;
  for (const s of page.all('.wl-step-list__step')) assert.equal(s.querySelector(':scope > .wl-switch, :scope > * > .wl-switch'), null);
  assert.equal(page.all('.wl-step-list__control').length, 5);
  assert.ok(row(page, 'Example Charts').querySelector('.wl-switch'));
  assert.equal(page.all('footer, .wl-actions').length, 0, 'no bar at the foot');
  told.end();
});

// What today's page holds.
test('the apps stand in the order they start, under what starts before MSFS, the sim, and what starts after it', async () => {
  const told = await openFlowsPage(flowsViews.apps()), { page } = told;
  assert.deepEqual(parts(page), ['Before MSFS', 'The sim', 'After MSFS is ready', 'Not started by wayPoint']);
  assert.deepEqual(names(page), ['Example Weather', 'Example Moving Map', 'MSFS 2024', 'Example Loader', 'Example Client', 'Example Tracker', 'Example Voice Chat', 'Example Charts']);
  for (const name of ['MSFS 2024', 'Example Loader', 'Example Voice Chat']) assert.equal(row(page, name).querySelectorAll('[data-press="flows.move"]').length, 0, name);
  assert.match(step(page, 'start').textContent!, /This is the order wayPoint suggests/);
  assert.equal(page.all('[data-press="flows.suggested"]').length, 0);
  told.end();
});

test('a press moves an app one place, over MSFS it changes sides, and the focus goes with it; then the suggested order comes back', async () => {
  const told = await openFlowsPage(flowsViews.apps()), { page, press } = told, name = 'Example Moving Map', first = structuredClone(told.holds.view.flows);
  assert.equal((page.find('[aria-label="Example Weather earlier"], [data-app="wx"][data-way="earlier"]') as HTMLButtonElement).disabled, true);
  const over = page.find(`[aria-label="${name} after MSFS"]`);
  over.focus();
  page.click(over);
  await tick();
  assert.deepEqual(said(told), ['flows/move', { scenario: 'vamsysVatsim', id: 'x-1', up: false }]);
  await saved(told, (v) => {
    v.suggestedOrder = false;
    const lines = v.flows!.vamsysVatsim!, line = lines.splice(lines.findIndex((l) => l.id === 'x-1'), 1)[0];
    line.place = 'after';
    lines.splice(lines.findIndex((l) => l.place === 'sim') + 1, 0, line);
  });
  assert.ok(names(page).indexOf(name) > names(page).indexOf('MSFS 2024'));
  assert.equal(document.activeElement, page.find(`[aria-label="${name} later"]`));
  assert.match(step(page, 'start').textContent!, /This is your own order/);
  await press('[data-press="flows.suggested"]');
  assert.deepEqual(said(told), ['flows/suggested', {}]);
  await saved(told, (v) => { v.suggestedOrder = true; v.flows = first; });
  assert.match(step(page, 'start').textContent!, /This is the order wayPoint suggests/);
  assert.notEqual(document.activeElement, document.body);
  told.end();
});

test("each option of an app posts that app's one change", async () => {
  const told = await openFlowsPage({ ...flowsViews.app(), view: flowsSetup() }), { page, press } = told, sent: unknown[] = [];
  const next = async () => { sent.push(said(told)); await saved(told); };
  await pick(page, '.wl-app-rows__more', 'After MSFS is ready');
  await next();
  await press('[aria-label="Close Example Moving Map after the flight"]');
  await next();
  type(page.find<HTMLInputElement>('.wl-app-rows__more input'), ' -a <b> ');
  await press('[data-press="flows.app.options"]:not(input)');
  await next();
  await press('[aria-label="Start Example Moving Map"]');
  await next();
  await press('[aria-label="Start Example Charts"]');
  await next();
  await press('[data-opens="chat"]');
  await press('[aria-label="Close Example Client after the flight"]');
  await next();
  await press('[aria-label="Start Example Client"]');
  await next();
  await press('[aria-label="Close my apps when MSFS closes"]');
  await next();
  await press('[data-press="flows.scan"]');
  await next();
  assert.deepEqual(sent, [
    ['apps/app', { id: 'x-1', moment: 'simRuns' }], ['apps/app', { id: 'x-1', close: false }], ['apps/app', { id: 'x-1', options: '-a <b>' }], ['apps/app', { id: 'x-1', on: false }], ['apps/app', { id: 'charts', on: true }],
    ['closing/tool', { id: 'chat', close: false }], ['starting/tool', { id: 'chat', start: false }], ['closing', { on: false }], ['apps/scan', {}],
  ]);
  told.end();
});

test('one weather app at a time: the box swaps it, or starts none', async () => {
  const told = await openFlowsPage(twoWeathers()), { page, press } = told;
  await press('[data-opens="wx"]');
  await pick(page, '.wl-app-rows__more', 'Example Clouds');
  assert.deepEqual(said(told), ['flows/swap', { to: 'wx-2' }]);
  await saved(told);
  await pick(page, '.wl-app-rows__more', 'Start none');
  assert.deepEqual(said(told), ['flows/swap', { to: 'none' }]);
  told.end();
});

test('Look again says that it looks, once, and tells a refusal; the first look needs no press and saves nothing', async () => {
  const told = await openFlowsPage(flowsViews.apps()), { page, sent, press } = told;
  await press('[data-press="flows.scan"]');
  assert.match(page.find('[data-act="act.scan"]').textContent!, /^Looking on this PC\./);
  assert.equal((page.find('[data-press="flows.scan"]') as HTMLButtonElement).disabled, true);
  await sent[0].answer(refuse('It could not look.'), 409);
  await tick();
  assert.deepEqual([page.all('[data-act="act.scan"]').length, page.find('.wl-page-flows__adds').textContent!.includes('It could not look.')], [0, true]);
  told.end();
  const view = flowsViews.apps();
  view.view.apps!.scanned = false;
  let lists = 0;
  const first = await openFlowsPage(view, { gets: { '/api/apps/choices?from=installed': () => { lists++; return { apps: [] }; } } });
  await tick();
  assert.deepEqual([lists, first.sent.length], [1, 0]);
  assert.ok(first.holds.reads.filter((r) => r === 'setup').length > 1, 'what was found is read after it');
  first.end();
});

test('Forget this app asks first; Keep it sends nothing, Forget it sends one post, and a name is never markup', async () => {
  const view = flowsViews.app(), name = '<img src=x onerror=alert(1)>';
  view.view.apps!.groups.at(-1)!.apps[0].name = name;
  change(view.view, 'x-1', { name });
  const told = await openFlowsPage(view), { page, sent, press } = told;
  await press('[data-press="flows.app.forget"]');
  assert.match(dialog()!.textContent!, /^Forget <img src=x onerror=alert\(1\)>\?.*Flights you have flown keep its name/);
  assert.equal(document.querySelector('img'), null);
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.keep"]')!);
  await tick();
  assert.deepEqual([dialog(), sent.length], [null, 0]);
  await press('[data-press="flows.app.forget"]');
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.forget"]')!);
  await tick();
  assert.deepEqual([dialog(), sent.length, said(told)], [null, 1, ['apps/app', { id: 'x-1', forget: true }]]);
  await saved(told, (v) => { v.apps!.groups.pop(); for (const all of Object.values(v.flows!)) all.splice(all.findIndex((l) => l.id === 'x-1'), 1); });
  assert.deepEqual([page.all('[data-opens="x-1"]').length, document.activeElement!.getAttribute('data-press')], [0, 'flows.add.open']);
  // Only an app the pilot added has it.
  await press('[data-opens="talk"]');
  assert.equal(page.all('[data-press="flows.app.forget"]').length, 0);
  told.end();
});

test('with a flight open the page says so and leads back to it', async () => {
  const told = await openFlowsPage({ ...flowsViews.line(), snapshot: load('cruise') }), { page } = told;
  const open = page.all('.wl-page-flows__problem button').find((b) => b.textContent === 'Open Fly')!;
  page.click(open);
  await tick();
  assert.equal(page.all('.wl-page-flows').length, 0);
  told.end();
});

test('a setup that could not be read is told, and is read again; without the core nothing is drawn as known', async () => {
  const told = await openFlowsPage(flowsViews.line(), { fails: { setup: new Response('', { status: 500 }) } }), { page, holds, press } = told;
  assert.deepEqual([page.all('.wl-step-list__step').length, page.all('[data-v="flows.count"]').length], [0, 0]);
  assert.match(page.find('.wl-page-flows__problem').textContent!, /Your flows could not be read\./);
  holds.fails = undefined;
  await press('.wl-page-flows__problem [data-press="set.read"]');
  await tick();
  assert.equal(page.all('.wl-step-list__step').length, 6);
  told.end();
});
