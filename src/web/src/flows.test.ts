import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { FlowLine, SetupView } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { field, input, link, openAccount, openFlows, openPlugin, rowOf, type } from './testing/flows.ts';
import { catalogue } from './testing/plugins.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const steps = (page: Page) => page.all('.wp-flow-step__name').map((e) => e.textContent);

test('the two switches pick the flow that is listed, with a flight open too', async () => {
  for (const name of ['start-empty', 'plan-picked'] as const) {
    const page = render(load(name), { setup: loadSetup('connections') });
    await openFlows(page, 'Free flight');
    assert.deepEqual(steps(page), ['Active Sky', 'MSFS 2024', 'Flightradar24'], name);
    await openFlows(page, 'vAMSYS');
    assert.deepEqual(steps(page).slice(0, 3), ['vAMSYS', 'SimBrief', 'VATSIM'], name);
    page.click(page.button('Offline'));
    assert.ok(!steps(page).includes('VATSIM'), name);
    page.unmount();
  }
});

test('a step\'s switch posts the press that step stands for', async () => {
  const view: SetupView = loadSetup('connections');
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFlows(page);
  for (const line of view.flows!.vamsysVatsim.filter((l) => l.control?.kind === 'switch' && l.control.enabled)) {
    page.click(page.find(`.wp-switch[aria-label="${line.name}"]`));
    await tick();
    const on = !line.control!.on;
    assert.deepEqual(page.setupPosts.at(-1), line.id === 'pegasus' ? ['pegasus', { on }] : line.id === 'report' ? ['pegasus/submit', { on }]
      : ['starting/tool', { id: line.id, start: on }], line.id);
  }
  page.unmount();
});

test('every line that has a switch posts to its own plugin, whichever flow it stands in', async () => {
  const own: Record<string, [string, string?]> = {
    vatsim: ['vatsim/window'], simbrief: ['simbrief/make'], pegasus: ['pegasus'], report: ['pegasus/submit'],
    activeSky: ['starting/tool', 'activeSky'], msfs2024: ['starting/tool', 'msfs2024'], vpilot: ['starting/tool', 'vpilot'],
  };
  const flows = [['SimBrief', 'simbriefVatsim'], ['vAMSYS', 'vamsysVatsim']] as const;
  const seen = new Set<string>();
  for (const [name, scenario] of flows) {
    const view: SetupView = { ...loadSetup('connections'), vatsim: 'saved', simbrief: 'saved', fileForMe: true, makePlan: true, simBriefInBrowser: false };
    // The report's switch can be pressed only while wayPoint handles the tracker.
    for (const line of view.flows![scenario]) if (line.id === 'report') line.control = { ...line.control!, enabled: true };
    const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
    await openFlows(page, name);
    for (const line of view.flows![scenario]) {
      const [button] = page.all<HTMLButtonElement>(`.wp-switch[aria-label="${line.name}"]`);
      if (!button || button.disabled) continue;
      const on = button.getAttribute('aria-checked') !== 'true';
      page.click(button);
      await tick();
      const [step, id] = own[line.id] ?? ['apps/app', line.id];
      assert.deepEqual(page.setupPosts.at(-1), [step, id ? { id, [step === 'starting/tool' ? 'start' : 'on']: on } : { on }], `${scenario} ${line.id}`);
      seen.add(line.id);
    }
    page.unmount();
  }
  for (const id of Object.keys(own)) assert.ok(seen.has(id), `${id} was never pressed`);
});

test('a line whose plugin is not in use has no switch, whatever is saved', async () => {
  const view: SetupView = { ...loadSetup('connections'), vatsim: 'saved', simbrief: 'saved', fileForMe: true, makePlan: true, simBriefInBrowser: false };
  const names: string[] = [];
  for (const line of view.flows!.simbriefVatsim) if (['vatsim', 'simbrief', 'vpilot'].includes(line.id)) {
    Object.assign(line, { control: null, state: 'missing', does: 'Its plugin is missing' });
    names.push(line.name);
  }
  const page = render(load('start-empty'), { setup: view });
  await openFlows(page, 'SimBrief');
  assert.equal(names.length, 3);
  for (const name of names) assert.equal(page.all(`.wp-switch[aria-label="${name}"]`).length, 0, name);
  page.unmount();
});

test('the line of a failed plugin says what the Plugins section says of it', async () => {
  const reason = 'vPilot stopped answering. It is off until wayPoint restarts.';
  const view = loadSetup('connections');
  const said = catalogue();
  Object.assign(said.plugins.find((p) => p.id === 'vpilot')!, { state: 'failed', reason });
  const page = render(load('start-empty'), { setup: view, plugins: async () => said });
  await openPlugin(page, 'vPilot');
  assert.ok(rowOf(page, 'vPilot').textContent!.includes(reason));
  page.unmount();
  const line = view.flows!.vamsysVatsim.find((l) => l.id === 'vpilot')!;
  for (const trouble of [undefined, reason]) {
    Object.assign(line, { trouble });
    const flows = render(load('start-empty'), { setup: view });
    await openFlows(flows, 'vAMSYS');
    assert.deepEqual(flows.all('.wp-flow-step__left').map((e) => e.textContent), trouble ? [reason] : []);
    assert.ok(flows.app.textContent!.includes(line.does));
    flows.unmount();
  }
});

test('the opened line of a plugin that is out has no switch of the plugin, only the ticks of the program itself', async () => {
  for (const out of [true, false]) {
    const view: SetupView = { ...loadSetup('connections'), airline: 'saved', bookForMe: true };
    view.closing = { ...view.closing, on: true, tools: [{ id: 'vpilot', close: true }] };
    for (const line of view.flows!.vamsysVatsim) if (['vamsys', 'vpilot'].includes(line.id)) Object.assign(line, { control: null, state: 'missing', ...(out && { pluginOut: true }) });
    const page = render(load('start-empty'), { setup: view });
    await openFlows(page, 'vAMSYS');
    assert.equal(page.all('#change-vamsys').length, out ? 0 : 1);
    if (!out) {
      page.click(page.find('#change-vamsys'));
      assert.equal(page.all('#line-vamsys [role="switch"]').length, 1);
    }
    page.click(page.button('Change vPilot'));
    assert.equal(page.all('#line-vpilot [role="switch"]').length, out ? 0 : 1);
    assert.equal(page.text('#line-vpilot').includes('Connect vPilot for me'), !out);
    assert.ok(page.text('#line-vpilot').includes('Close after the flight'));
    page.unmount();
  }
  // With nothing to start or close there is nothing to open.
  const bare: SetupView = { ...loadSetup('connections') };
  bare.starting = { ...bare.starting, on: false };
  bare.closing = { ...bare.closing, on: false };
  Object.assign(bare.flows!.vamsysVatsim.find((l) => l.id === 'vpilot')!, { control: null, pluginOut: true });
  const page = render(load('start-empty'), { setup: bare });
  await openFlows(page, 'vAMSYS');
  assert.equal(page.all('#change-vpilot').length, 0);
  page.unmount();
});

test('a line whose plugin is out has no Locate, and one that is only not found keeps it', async () => {
  for (const out of [true, false]) {
    const view = loadSetup('connections');
    const lines = view.flows!.vamsysVatsim.filter((l) => ['gsx', 'vpilot', 'activeSky'].includes(l.id));
    assert.equal(lines.length, 3);
    for (const line of lines) Object.assign(line, { control: null, state: 'missing', ...(out && { pluginOut: true }) });
    const page = render(load('start-empty'), { setup: view });
    await openFlows(page, 'vAMSYS');
    for (const { name } of lines) {
      assert.ok(steps(page).includes(name), name);
      assert.equal(page.all(`[aria-label="Locate ${name}"]`).length, out ? 0 : 1, `${name}, out: ${out}`);
    }
    page.unmount();
  }
});

test('the flight report is off limits while Pegasus is left to the pilot', async () => {
  const view: SetupView = loadSetup('connections');
  view.flows!.vamsysVatsim.find((l) => l.id === 'report')!.control!.enabled = false;
  const page = render(load('start-empty'), { setup: view });
  await openFlows(page);
  assert.equal(page.find<HTMLButtonElement>('.wp-switch[aria-label="Flight report"]').disabled, true);
  page.unmount();
});

test('with a flight open the bar leads back to it', async () => {
  const page = render(load('plan-picked'), { setup: loadSetup('connections') });
  page.click(link(page, 'Flows'));
  await tick();
  page.click(page.button('Open Fly'));
  assert.match(page.text('h1'), /^Load the XTWN at XEXA/);
  page.unmount();
});

const KEY = 'Flightradar24 API token', CEILING = 'Monthly credit ceiling';
const under = (kind: string) => (page: Page, label: string) => field(page, label).querySelector(`.wp-field__${kind}`)!.textContent!;
const help = under('help'), wrong = under('error');

const account = (over: Partial<NonNullable<SetupView['realWorld']>> = {}): NonNullable<SetupView['realWorld']> => ({
  hasKey: false, last4: null, ceiling: 2000, monthUsed: null, left: null, fr24Last30Days: null, usageReadAt: null, source: 'adsblol', ...over,
});

const withAccount = (real?: NonNullable<SetupView['realWorld']>): SetupView => ({ ...loadSetup('connections'), realWorld: real });

const openFr24 = (page: Page) => openAccount(page, 'Flightradar24');

test('the Flightradar24 line is the last of every flow and reads Not added while there is no key', async () => {
  const view = loadSetup('connections');
  for (const lines of Object.values(view.flows!)) assert.equal(lines.at(-1)!.id, 'fr24');
  const page = render(load('start-empty'), { setup: view });
  await openFlows(page, 'Free flight');
  assert.deepEqual(steps(page).slice(-1), ['Flightradar24']);
  assert.equal(page.all('.wp-flow-step__state').at(-1)!.textContent, 'Not added · adsb.lol used');
  page.unmount();
});

test('with a key the line reads the last four and the row shows the credits left and the 30-day count', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ', monthUsed: 60, left: 1940, fr24Last30Days: 60 }));
  view.flows!.justFly.find((l) => l.id === 'fr24')!.state = 'account';
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFlows(page, 'Free flight');
  assert.equal(page.all('.wp-flow-step__state').at(-1)!.textContent, 'Key …WXYZ');
  await openAccount(page, 'Flightradar24');
  assert.match(help(page, CEILING), /Credits left this month: 1,940 of your 2,000/);
  assert.match(page.text('.wp-flow-step__panel'), /Flightradar24 counts 60 credits used in the last 30 days/);
  assert.equal(input(page, KEY).value, '');
  assert.match(help(page, KEY), /^Saved, ends in WXYZ\. Without a key/);
  page.unmount();
});

test('an unread usage count says so', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ' }));
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  assert.match(page.text('.wp-flow-step__panel'), /Credits used in the last 30 days: not read from Flightradar24$/);
  page.unmount();
});

test('the press on the line reads the usage once, and adding a key posts the token once and clears the field', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['fr24/usage']);
  assert.equal(input(page, KEY).type, 'password');
  type(input(page, KEY), 'tok-abcdefghijklmnop-WXYZ');
  page.click(page.button(`Save: ${KEY}`));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24', { token: 'tok-abcdefghijklmnop-WXYZ' }]);
  assert.equal(input(page, KEY).value, '');
  page.unmount();
});

test('a refused key shows the core\'s sentence and the field is clear', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), {
    setup: view,
    postSetup: async (post) => {
      if (post[0] === 'fr24') throw new Error('Flightradar24 did not accept this token. Nothing was saved.');
      return view;
    },
  });
  await openFr24(page);
  type(input(page, KEY), 'tok-abcdefghijklmnop-BAD1');
  page.click(page.button(`Save: ${KEY}`));
  await tick();
  assert.match(wrong(page, KEY), /did not accept this token\. Nothing was saved\./);
  assert.equal(input(page, KEY).value, '');
  page.unmount();
});

test('Remove key posts the removal', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ' }));
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  page.click(page.button(`Remove: ${KEY}`));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24/remove']);
  page.unmount();
});

test('the ceiling is saved as a whole number, and one outside the range is not even sent', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  type(input(page, CEILING), '2.5');
  page.click(page.button(`Save: ${CEILING}`));
  await tick();
  assert.match(wrong(page, CEILING), /Choose a whole number of credits from 0 to 100,000\./);
  type(input(page, CEILING), '100001');
  page.click(page.button(`Save: ${CEILING}`));
  await tick();
  assert.ok(!page.setupPosts.some((p) => p[0] === 'fr24-ceiling'));
  type(input(page, CEILING), '500');
  page.click(page.button(`Save: ${CEILING}`));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24-ceiling', { ceiling: 500 }]);
  page.unmount();
});

test('a refusal of the ceiling by the core is shown as it says it', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), {
    setup: view,
    postSetup: async (post) => {
      if (post[0] === 'fr24-ceiling') throw new Error('Your setup has changed since this page showed it. Nothing was saved: check it and try again.');
      return view;
    },
  });
  await openFr24(page);
  type(input(page, CEILING), '500');
  page.click(page.button(`Save: ${CEILING}`));
  await tick();
  assert.match(wrong(page, CEILING), /setup has changed/);
  page.unmount();
});

// 1.0.12, the aligned lines (V3). Example data only.
const withLines = (change: (line: FlowLine) => void, from = loadSetup('apps')): SetupView => {
  const view = structuredClone(from);
  for (const lines of Object.values(view.flows!)) lines.forEach(change);
  return view;
};
const rows = (page: Page) => page.all('.wp-flow-steps > li.wp-flow-step');
const nameOf = (row: Element) => row.querySelector('.wp-flow-step__name')!.textContent!;
const spoken = (el: Element) => el.getAttribute('aria-label') ?? el.textContent!;

test('every control of a line is inside its row and its spoken name holds the line\'s name; a row has one control place', async () => {
  // Every kind of line: switches, accounts, a swap, a missing program with a switch, and vPilot missing with what connects it.
  const view = withLines((l) => {
    if (l.id === 'volanta') l.control = { kind: 'swap', on: true, enabled: true };
    if (l.id === 'activeSky' || l.id === 'vpilot' || l.id === 'gsx') l.state = 'missing';
  });
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFlows(page);
  assert.ok(rows(page).length > 10);
  for (const row of rows(page)) {
    const name = nameOf(row);
    const controls = row.querySelectorAll('.wp-switch, .wp-button, .wp-flow-step__move button');
    for (const control of controls) {
      assert.equal(control.closest('li'), row, `${spoken(control)} stands in its own row`);
      assert.ok(spoken(control).includes(name), `${spoken(control)} names ${name}`);
    }
    // One control place: the switch, or one press; every other press stands beside the name.
    const place = row.querySelector('.wp-flow-step__control')!;
    assert.ok(place.children.length <= 1, name);
    if (row.querySelector('.wp-switch')) assert.ok(place.querySelector('.wp-switch'), `${name}: the switch keeps the control place`);
    for (const press of row.querySelectorAll('.wp-button')) {
      // "Change" stands beside the name on every line, never in the control place.
      if (press.classList.contains('wp-flow-step__toggle')) assert.ok(press.parentElement!.classList.contains('wp-flow-step__head'), spoken(press));
      assert.ok(press.parentElement === place || press.parentElement!.classList.contains('wp-flow-step__head'), `${spoken(press)} beside the name or in the control place`);
    }
  }
  const row = (name: string) => rows(page).find((r) => nameOf(r) === name)!;
  assert.deepEqual([...row('vPilot').querySelectorAll('.wp-flow-step__head .wp-button')].map(spoken), ['Locate vPilot', 'Change vPilot']);
  assert.equal(spoken(row('Active Sky').querySelector('.wp-flow-step__head .wp-button')!), 'Locate Active Sky');
  assert.equal(spoken(row('GSX').querySelector('.wp-flow-step__control .wp-button')!), 'Locate GSX');
  assert.equal(spoken(row('Volanta').querySelector('.wp-flow-step__control .wp-button')!), 'Swap Volanta');
  // Locate opens "Add an app", where a program is looked for again or picked by hand.
  page.click(page.button('Locate Active Sky'));
  await tick();
  assert.equal(page.text('[role="dialog"] h2'), 'Add an app');
  page.unmount();
});

test('"Found" is said only to a screen reader; missing and not set up keep their mark and words on every kind of line', async () => {
  const found = render(load('start-empty'), { setup: loadSetup('apps') });
  await openFlows(found);
  for (const row of rows(found).filter((r) => nameOf(r) !== 'Flightradar24' && !/vAMSYS|SimBrief|VATSIM/.test(nameOf(r)))) {
    const state = row.querySelector('.wp-flow-step__state')!;
    assert.equal(state.textContent, 'Found', nameOf(row));
    assert.ok(state.classList.contains('wp-visually-hidden'), `${nameOf(row)}: not shown`);
    assert.equal(state.getAttribute('role'), null, `${nameOf(row)}: no empty status`);
    assert.ok(state.parentElement!.classList.contains('wp-flow-step__head'), `${nameOf(row)}: beside the name`);
    assert.equal(state.querySelector('svg'), null, `${nameOf(row)}: no mark`);
  }
  // A state the pilot must know keeps its words in sight.
  const shown = (r: Element) => r.querySelector('.wp-flow-step__state')!;
  assert.equal(shown(rows(found).find((r) => nameOf(r) === 'SimBrief')!).textContent, 'ID saved');
  assert.equal(shown(rows(found).find((r) => nameOf(r) === 'SimBrief')!).querySelector('.wp-visually-hidden'), null);
  found.unmount();
  for (const [state, words, mark] of [['missing', 'Not found', 'missing'], ['notSetUp', 'Not added', 'needs-you']] as const) {
    const view = withLines((l) => { l.state = state; });
    const page = render(load('start-empty'), { setup: view });
    await openFlows(page);
    for (const row of rows(page)) {
      const el = shown(row);
      assert.equal(row.getAttribute('data-state'), mark, `${nameOf(row)} ${state}`);
      assert.ok(el.querySelector('svg.wp-icon'), `${nameOf(row)} ${state}: its mark`);
      assert.ok(!el.classList.contains('wp-visually-hidden') && !el.querySelector('.wp-visually-hidden'), `${nameOf(row)} ${state}: in sight`);
      assert.ok(el.parentElement!.classList.contains('wp-flow-step__head'), `${nameOf(row)} ${state}: beside the name`);
      if (nameOf(row) === 'Flightradar24') assert.match(el.textContent!, /^Not added/);
      else assert.equal(el.textContent, words, `${nameOf(row)} ${state}`);
    }
    page.unmount();
  }
});

test('without canChange no line has arrows or their room, and the foot says the order is changed on the PC', async () => {
  const view = loadSetup('apps');
  const page = render(load('start-empty'), { setup: { ...view, apps: { ...view.apps!, canChange: false } } });
  await openFlows(page);
  assert.ok(rows(page).length > 10);
  assert.equal(page.all('.wp-flow-step__move').length, 0);
  assert.equal(page.all('.wp-flow-steps button').filter((b) => /^Move /.test(b.getAttribute('aria-label') ?? '')).length, 0);
  assert.equal(page.text('.wp-flow-foot'), 'The start order can be changed only on the PC.');
  assert.equal(page.all('button').some((b) => b.textContent === 'Use the suggested order'), false);
  page.unmount();
});

test('where the order can change every line has the arrows\' place, and one that can\'t move is there, disabled', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('apps') });
  await openFlows(page);
  for (const row of rows(page)) assert.equal(row.querySelectorAll(':scope > .wp-flow-step__move').length, 1, nameOf(row));
  const first = page.button('Move Active Sky up');
  assert.ok(first.disabled);
  page.unmount();
});
