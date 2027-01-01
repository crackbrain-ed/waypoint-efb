// The Flows page, with the numbered risks of task F1. The second half goes through what flows, yourApps, startOrder and
// appRows hold for today's page, press by press.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { SetupView, Snapshot } from '../../state.ts';
import { close, document, shownSection, type Page } from '../../testing/dom.ts';
import { twoWeathers } from '../../testing/covered/flows.ts';
import { type } from '../../testing/flows.ts';
import { until } from '../../testing/line.ts';
import { dialog, openFlowsPage, row, step, tick } from '../../testing/flowsLine.ts';
import { change, flowsSetup, flowsViews, plugOff, versions, type FlowsView } from '../../testing/flowsViews.ts';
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

test('"Disconnect after parking" is saved with the setup it was chosen on', async () => {
  const told = await openFlowsPage(flowsViews.connect()), { page } = told;
  page.click(page.find('[data-press="flows.disconnectAfter"]'));
  await tick();
  page.click([...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.startsWith('10 min'))!);
  await tick();
  assert.deepEqual(said(told), ['chat/disconnect-after', { value: 'after10' }]);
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

test('risk S0.2-R1: a phone has no way to choose a program on the PC, with the step of the apps shut and open, in every flow', async () => {
  for (const make of Object.values(flowsViews)) {
    const told = make();
    Object.assign(told, { device: true, step: undefined, app: undefined, found: undefined });
    // Also where the core's word is missing: the place alone keeps it away.
    for (const canChange of [false, true]) {
      told.view.apps!.canChange = canChange;
      const { page, press, end } = await openFlowsPage(told);
      for (const open of ['false', 'true']) {
        assert.equal(page.find('[data-step="start"] > [aria-expanded]').getAttribute('aria-expanded'), open);
        assert.equal(page.all('[data-press^="flows.add"], [data-press="flows.scan"]').length, 0);
        if (open === 'false') await press('[data-step="start"] > [aria-expanded]');
      }
      end();
    }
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

test('"Add an app" stands once at the step of the apps, shut and open, and "Look again" only in the opened step', async () => {
  for (const [name, make] of Object.entries(flowsViews)) {
    const view = make();
    if (view.device) continue;
    const told = await openFlowsPage({ ...view, step: undefined, app: undefined, found: undefined }), { page, press } = told, line = '[data-step="start"] > [aria-expanded]';
    const now = () => [page.all('[data-press="flows.add.open"]:not([aria-label])').map((b) => [b.textContent, b.closest('.wl-step-list__step')!.getAttribute('data-step')]), page.all('[data-press="flows.scan"]').length];
    assert.deepEqual(now(), [[['Add an app', 'start']], 0], name);
    await press(line);
    assert.deepEqual(now(), [[['Add an app', 'start']], 1], name);
    // After the list, before what is said of the order.
    const add = page.find('[data-press="flows.add.open"]:not([aria-label])');
    assert.ok(page.find('[data-v="flows.apps"]').compareDocumentPosition(add) & 4, name);
    await press('[data-step="plan"] > [aria-expanded], [data-step="start"] > [aria-expanded]');
    assert.deepEqual(now(), [[['Add an app', 'start']], 0], name);
    assert.deepEqual(told.sent, []);
    told.end();
  }
});

test('with the step shut "Add an app" opens the same dialog: Cancel leaves the step shut with the focus at the button, and an added app is opened', async () => {
  const told = await openFlowsPage(flowsViews.line(), { gets: choices }), { page, press } = told, opened = () => page.find('[data-step="start"] > [aria-expanded]').getAttribute('aria-expanded');
  page.find('[data-press="flows.add.open"]').focus();
  await press('[data-press="flows.add.open"]');
  assert.deepEqual([...dialog()!.querySelectorAll('[role="tab"]')].map((t) => t.textContent), ['Installed', 'Running now', 'Browse']);
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.add.close"]')!);
  await tick();
  assert.deepEqual([dialog(), opened(), told.sent.length], [null, 'false', 0]);
  assert.ok(document.activeElement === page.find('[data-press="flows.add.open"]'));
  await press('[data-press="flows.add.open"]');
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.on"]')!);
  await tick();
  assert.deepEqual([dialog(), opened(), said(told)], [null, 'true', ['apps/app', { id: 'inst-1', on: true }]]);
  await saved(told, (v) => { v.apps!.groups.at(-1)!.apps.push({ id: 'inst-1', name: 'Example Radar', tool: false, on: true, moment: 'beforeSim', close: false, state: 'running' }); v.flows!.vamsysVatsim!.push({ ...v.flows!.vamsysVatsim!.find((l) => l.id === 'x-1')!, id: 'inst-1', name: 'Example Radar' }); });
  assert.equal(page.find('[data-opens="inst-1"]').getAttribute('aria-expanded'), 'true');
  assert.ok(document.activeElement === page.find('[data-opens="inst-1"]'), 'the button went with the shut step: the focus is at the app');
  told.end();
});

test('an app that could not be added is told beside the button, with the step open and shut; a look that failed stays in the step', async () => {
  const told = await openFlowsPage(flowsViews.line(), { gets: choices }), { page, press } = told, name = '[data-step="start"] > [aria-expanded]', beside = () => [...page.all('.wl-page-flows__adds > button, .wl-page-flows__adds .wl-sentence__words')].map((e) => e.textContent).join(' ');
  await press('[data-press="flows.add.open"]');
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.on"]')!);
  await tick();
  await told.sent[0].answer(refuse('It was not saved.'), 409);
  await tick();
  assert.match(beside(), /It was not saved\./);
  assert.ok(document.activeElement === page.find('[data-press="flows.add.open"]'));
  await press(name);
  assert.equal(beside(), 'Add an app It was not saved.');
  await press(name);
  await press('[data-press="flows.scan"]');
  await press(name);
  assert.equal(beside(), 'Add an app');
  await told.sent[1].answer(refuse('It could not look.'), 409);
  await tick();
  assert.equal(beside(), 'Add an app');
  await press(name);
  assert.match(beside(), /It could not look\./);
  told.end();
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
    await press('[aria-label="Close Example Tracker when MSFS closes"]');
    assert.deepEqual(said(told), ['closing/tool', { id: 'track', close: false }]);
    await saved(told, (v) => { v.closing.tools.at(-1)!.close = false; });
    assert.equal(page.find('[aria-label="Close Example Tracker when MSFS closes"]').getAttribute('aria-checked'), 'false');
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
    await until(() => document.activeElement?.id === row);
    assert.equal(document.activeElement!.id, row, page.all('.wl-page-settings .wl-row__name').map((n) => n.id).join());
    assert.equal(shownSection(page), row.startsWith('plugin') ? 'Plugins' : 'Accounts');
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
  await press('[aria-label="Close Example Moving Map when MSFS closes"]');
  await next();
  type(page.find<HTMLInputElement>('.wl-app-rows__more input'), ' -a <b> ');
  await press('[data-press="flows.app.options"]:not(input)');
  await next();
  await press('[aria-label="Start Example Moving Map"]');
  await next();
  await press('[aria-label="Start Example Charts"]');
  await next();
  await press('[data-opens="chat"]');
  await press('[aria-label="Close Example Client when MSFS closes"]');
  await next();
  await press('[aria-label="Start Example Client"]');
  await next();
  await press('[aria-label="Close my apps when MSFS closes"]');
  await next();
  await press('[aria-label="Also close apps that run as administrator"]');
  await next();
  await press('[data-press="flows.scan"]');
  await next();
  assert.deepEqual(sent, [
    ['apps/app', { id: 'x-1', moment: 'simRuns' }], ['apps/app', { id: 'x-1', close: false }], ['apps/app', { id: 'x-1', options: '-a <b>' }], ['apps/app', { id: 'x-1', on: false }], ['apps/app', { id: 'charts', on: true }],
    ['closing/tool', { id: 'chat', close: false }], ['starting/tool', { id: 'chat', start: false }], ['closing', { on: false }], ['closing/administrator', { on: true }], ['apps/scan', {}],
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
  assert.match(dialog()!.textContent!, /^Forget <img src=x onerror=alert\(1\)>\?.*wayPoint forgets its start options, where its file is and your approval of it\. The app itself stays on this PC and is not closed\. Flights you have flown keep its name\. A copy you saved with Reset still holds its options\./);
  assert.equal(document.querySelector('img'), null);
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.keep"]')!);
  await tick();
  assert.deepEqual([dialog(), sent.length], [null, 0]);
  await press('[data-press="flows.app.forget"]');
  page.click(dialog()!.querySelector<HTMLElement>('[data-press="flows.app.forget"]')!);
  await tick();
  assert.deepEqual([dialog(), sent.length, said(told)], [null, 1, ['apps/app', { id: 'x-1', forget: true }]]);
  await saved(told, (v) => { v.apps!.groups.pop(); v.apps!.groups.flatMap((g) => g.apps).find((a) => a.id === 'talk')!.state = 'running'; for (const all of Object.values(v.flows!)) all.splice(all.findIndex((l) => l.id === 'x-1'), 1); });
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
  assert.match(page.find('.wl-page-flows__problem').textContent!, /Your flows were not read\./);
  holds.fails = undefined;
  await press('.wl-page-flows__problem [data-press="set.read"]');
  await tick();
  assert.equal(page.all('.wl-step-list__step').length, 6);
  told.end();
});

// ---- Newer versions of the apps (P2)

test('risk P2-R1, P2-R3: the opened row has the maker\'s page as a link the browser follows, and the word on the row has no sign', async () => {
  const told = await openFlowsPage(flowsViews.version()), { page, sent } = told, chat = row(page, 'Example Client');
  const link = chat.querySelector<HTMLAnchorElement>('[data-press="flows.app.page"]')!;
  assert.deepEqual([link.tagName, link.textContent, link.getAttribute('href'), link.target, link.rel], ['A', "Open Example Client's page", 'https://example.com/client', '_blank', 'noreferrer']);
  assert.equal(chat.querySelectorAll('a').length, 1);
  const word = chat.querySelector('.wl-app-rows__name .wl-app-rows__state')!;
  assert.deepEqual([word.textContent, word.hasAttribute('data-tone'), word.querySelectorAll('svg').length], ['3.12.2 is out', false, 0]);
  assert.deepEqual(sent, []);
  told.end();
});

test('a name and a version are text', async () => {
  const view = flowsViews.versionOn(), bad = '<img src=x onerror=alert(1)>';
  versions(view.view, { charts: { name: bad, newest: '<b>2</b>', version: '<i>1</i>' } });
  const told = await openFlowsPage(view), { page } = told;
  assert.match(step(page, 'start').textContent!, /<b>2<\/b> is out\. wayPoint does not install it\./);
  assert.equal(step(page, 'start').querySelectorAll('img, b, i').length, 0);
  told.end();
});

test('risk P2-R2: a phone has the word on the row, and no link and no "Not this version", opened or not', async () => {
  // Also where the core's answer held a page, or said the apps can be changed.
  for (const canChange of [false, true]) {
    const view = { ...flowsViews.version(), device: true, app: undefined };
    view.view.apps!.canChange = canChange;
    const told = await openFlowsPage(view), { page, press } = told;
    for (const id of ['', ...page.all('[data-opens]').map((a) => a.dataset.opens!)]) {
      if (id) await press(`[data-opens="${id}"]`);
      assert.equal(page.all('[data-press="flows.app.skip"], [data-press="flows.app.page"]').length, 0, id);
    }
    assert.equal(row(page, 'Example Client').querySelector('.wl-app-rows__name .wl-app-rows__state')!.textContent, '3.12.2 is out');
    told.end();
  }
});

test('"Not this version" names the app alone; the word goes with the answer, and both versions and the page stay', async () => {
  const told = await openFlowsPage(flowsViews.version()), { page, sent, holds } = told, words = () => page.all('.wl-app-rows__name .wl-app-rows__state').map((e) => e.textContent);
  assert.deepEqual(words(), ['4.1.4 is out', '3.12.2 is out', '1.20.1 is out']);
  page.click(page.find('[aria-label="Not this version: Example Client 3.12.2"]'));
  await tick();
  assert.deepEqual([sent.at(-1)!.url, sent.at(-1)!.body], ['/api/apps/updates/skip', { id: 'chat' }]);
  assert.equal(words().length, 3, 'not before the core has it');
  const view = structuredClone(holds.view);
  versions(view, { chat: { verdict: 'leftOut' } });
  holds.view = view;
  await sent.at(-1)!.answer(view);
  await tick();
  assert.deepEqual(words(), ['4.1.4 is out', '1.20.1 is out']);
  const chat = row(page, 'Example Client');
  assert.match(chat.textContent!, /Version3\.12\.13\.12\.2 is out\. wayPoint does not install it\./);
  assert.deepEqual([chat.querySelectorAll('[data-press="flows.app.skip"]').length, chat.querySelectorAll('[data-press="flows.app.page"]').length], [0, 1]);
  assert.ok(document.activeElement === chat.querySelector('[data-opens="chat"]'), 'the focus is at its row');
  told.end();
});

test('a refused "Not this version" is told at its row, and the word stays', async () => {
  const told = await openFlowsPage(flowsViews.version()), { page, sent } = told;
  page.click(page.find('[data-press="flows.app.skip"]'));
  await tick();
  await sent.at(-1)!.answer(refuse('The core says no.'), 409);
  await tick();
  assert.match(row(page, 'Example Client').querySelector('.wl-app-rows__more')!.textContent!, /The core says no\./);
  assert.equal(page.all('[data-press="flows.app.skip"]').length, 1);
  told.end();
});

test('risk P2-R4: the rows are read again when what is out has changed and when a flight begins, and not with every snapshot', async () => {
  const view = flowsViews.line();
  view.snapshot.flight = null;
  const told = await openFlowsPage({ ...view, step: 'start' }), { page, holds } = told, reads = () => holds.reads.filter((r) => r === 'setup').length, before = reads();
  const words = () => page.all('.wl-app-rows__name .wl-app-rows__state').map((e) => e.textContent);
  const give = async (more: object) => { page.update({ ...view.snapshot, ...more } as Snapshot); await tick(); await tick(); };
  await give({ now: '2026-12-21T10:00:01Z' });
  assert.deepEqual([reads(), words()], [before, []]);
  holds.view = flowsViews.version().view;
  const appUpdates = { flows: { vamsysVatsim: ['chat'] }, apps: [{ id: 'chat', name: 'Example Client', installed: '3.12.1', newest: '3.12.2', told: false }] };
  await give({ appUpdates });
  assert.deepEqual([reads(), words()], [before + 1, ['4.1.4 is out', '3.12.2 is out', '1.20.1 is out']]);
  await give({ appUpdates: structuredClone(appUpdates) });
  assert.equal(reads(), before + 1);
  page.update({ ...load('cruise'), setup: view.snapshot.setup });
  assert.deepEqual(words(), [], 'at once, before the setup is read');
  await tick();
  assert.equal(reads(), before + 2);
  told.end();
});

// ---- The project on GitHub of an app added by hand (H2)

const projectOf = (page: Awaited<ReturnType<typeof openFlowsPage>>['page']) => page.find('#app-x-1-project').closest('li')!;
const typedIn = (page: Awaited<ReturnType<typeof openFlowsPage>>['page']) => page.find<HTMLInputElement>('input[data-press="flows.app.project"]');
const saveProject = '[data-press="flows.app.project"]:not(input)';

test('risk H2-R1: the field is drawn with its note, for a screen reader too', async () => {
  const told = await openFlowsPage(flowsViews.project()), { page } = told, note = projectOf(page).querySelector('.wl-row__note')!;
  assert.equal(typedIn(page).value, 'example/moving-map');
  assert.match(note.textContent!, /GitHub sees that this PC follows it/);
  assert.ok(typedIn(page).getAttribute('aria-describedby')!.split(' ').includes(note.id));
  const link = row(page, 'Example Moving Map').querySelector<HTMLAnchorElement>('[data-press="flows.app.page"]')!;
  assert.deepEqual([link.textContent, link.getAttribute('href')], ['Open its project on GitHub', 'https://github.com/example/moving-map/releases/latest']);
  told.end();
});

test('risk H2-R2: a phone has no field for the project, opened or not', async () => {
  for (const canChange of [false, true]) {
    const view = { ...flowsViews.project(), device: true, app: undefined };
    view.view.apps!.canChange = canChange;
    const told = await openFlowsPage(view), { page, press } = told;
    for (const id of ['', ...page.all('[data-opens]').map((a) => a.dataset.opens!)]) {
      if (id) await press(`[data-opens="${id}"]`);
      assert.equal(page.all('[data-press="flows.app.project"]').length, 0, id);
      assert.doesNotMatch(step(page, 'start').textContent!, /GitHub|example\/moving-map/);
    }
    told.end();
  }
});

test('a project is saved once, says that it is being saved, and the row tells at once what can\'t be compared', async () => {
  const told = await openFlowsPage(flowsViews.project()), { page, sent, press } = told;
  type(typedIn(page), ' https://github.com/example/other-map ');
  await press(saveProject);
  assert.deepEqual(said(told), ['apps/project', { id: 'x-1', project: 'https://github.com/example/other-map' }]);
  assert.match(projectOf(page).textContent!, /Saving$/);
  page.click(page.find(saveProject));
  typedIn(page).dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
  await tick();
  assert.equal(sent.length, 1, 'a second press does nothing');
  await saved(told, (v) => versions(v, { 'x-1': { project: 'example/other-map', verdict: 'cantTell', newest: undefined, page: undefined, unmatched: true } }));
  assert.equal(typedIn(page).value, 'example/other-map');
  assert.match(projectOf(page).textContent!, /Saved$/);
  assert.match(row(page, 'Example Moving Map').textContent!, /Version2\.3\.0wayPoint can't compare this project's versions with the app's\./);
  // Empty and saved: it is forgotten.
  type(typedIn(page), '');
  await press(saveProject);
  assert.deepEqual(said(told), ['apps/project', { id: 'x-1', project: '' }]);
  await saved(told, (v) => versions(v, { 'x-1': { project: '', unmatched: undefined } }));
  assert.deepEqual([typedIn(page).value, typedIn(page).placeholder], ['', 'owner/project']);
  told.end();
});

test('a refused project is told at its field, and what was typed stays', async () => {
  const told = await openFlowsPage(flowsViews.project()), { page, sent, press } = told;
  for (const [code, says, status] of [['bad-project', 'That is not a project on GitHub. Type it as owner/project.', 400], ['too-many-projects', 'wayPoint asks about 10 projects at most. Clear one first.', 409]] as const) {
    type(typedIn(page), `typed ${code}`);
    await press(saveProject);
    await sent.at(-1)!.answer({ error: { code, message: says } }, status);
    await tick();
    await tick();
    assert.equal(projectOf(page).querySelector('.wl-text-field__error')!.textContent, says);
    assert.deepEqual([typedIn(page).value, typedIn(page).getAttribute('aria-invalid')], [`typed ${code}`, 'true']);
  }
  told.end();
});

test('what is typed for the project stays while the rows are read again', async () => {
  const view = flowsViews.project(), told = await openFlowsPage(view), { page, holds } = told, reads = () => holds.reads.filter((r) => r === 'setup').length, before = reads();
  type(typedIn(page), 'example/half-ty');
  const next = structuredClone(holds.view);
  versions(next, { 'x-1': { newest: '2.5.0' } });
  holds.view = next;
  page.update({ ...view.snapshot, appUpdates: { flows: { vamsysVatsim: ['x-1'] }, apps: [{ id: 'x-1', name: 'Example Moving Map', installed: '2.3.0', newest: '2.5.0', told: false }] } } as unknown as Snapshot);
  await tick();
  await tick();
  assert.equal(reads(), before + 1);
  assert.match(row(page, 'Example Moving Map').textContent!, /2\.5\.0 is out/);
  assert.equal(typedIn(page).value, 'example/half-ty');
  told.end();
});
