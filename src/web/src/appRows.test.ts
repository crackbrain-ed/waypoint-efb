// Flows: an app's controls on its own line, and "Add an app", which only adds (1.0.12, V7). Example data only.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import type { AppRow, SetupView } from './state.ts';
import { act, close, document, render, window, type Options, type Page } from './testing/dom.ts';
import { type } from './testing/airports.ts';
import { lineOf, openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const OWN = 'x-7727543b0025a5de';

async function flows(view: SetupView = loadSetup('apps'), options: Options = {}): Promise<Page> {
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view, ...options });
  await openFlows(page);
  return page;
}
const appOf = (view: SetupView, id: string): AppRow => view.apps!.groups.flatMap((g) => g.apps).find((a) => a.id === id)!;
const spoken = (el: Element) => el.getAttribute('aria-label') ?? el.textContent!;
/** The controls of the open line, by their spoken names; a field by its label. */
const controls = (page: Page) => page.all('.wp-flow-step__panel :is(button, input):not([role="option"])')
  .map((c) => (c.id.startsWith('moment-') ? 'When' : c.tagName === 'INPUT' ? page.text(`label[for="${c.id}"]`) : spoken(c)));
const dialog = '[role="dialog"]';
const inDialog = (page: Page, name: string) => page.all(`${dialog} button`).find((b) => b.textContent === name || b.querySelector('.wp-list-row__title')?.textContent === name)!;

test('a line opens in place on its own controls alone, one line at a time', async () => {
  const page = await flows();
  assert.equal(page.all('.wp-flow-step__panel').length, 0);
  const wanted: [string, string, string[]][] = [
    ['volanta', 'Volanta', ['Start Volanta', 'When', 'Close Volanta after the flight']],
    [OWN, 'Example Tool', ['Start Example Tool', 'When', 'Close Example Tool after the flight', 'Start options (optional)', 'Take off every flow: Example Tool', 'Forget this app: Example Tool']],
    ['activeSky', 'Active Sky', ['Start Active Sky', 'Close Active Sky after the flight']],
    ['msfs2024', 'MSFS 2024', ['Start MSFS 2024']],
    ['gsx', 'GSX', ['Close GSX after the flight']],
  ];
  for (const [id, name, has] of wanted) {
    const press = page.button(`Change ${name}`);
    page.click(press);
    assert.equal(press.getAttribute('aria-expanded'), 'true');
    assert.deepEqual(page.all('.wp-flow-step__panel').map((p) => [p.id, p.closest('li') === lineOf(page, name)]), [[`line-${id}`, true]], name);
    assert.deepEqual(controls(page), has, name);
  }
  // The accounts, the report and the programs with nothing to change have none. vPilot's opens on what connects it.
  assert.equal(page.all('.wp-flow-step__toggle').length, 8);
  for (const name of ['vAMSYS', 'SimBrief', 'VATSIM', 'Flight report', 'Flightradar24']) assert.equal(lineOf(page, name).querySelectorAll('.wp-flow-step__toggle').length, 0, name);
  page.unmount();
});

test("the times are the three there are, and an open line says what the app does now", async () => {
  const page = await flows();
  page.click(page.button('Change Volanta'));
  page.click(page.find('#moment-volanta'));
  assert.deepEqual(page.all('#moment-volanta-pop [role="option"]').map((o) => o.textContent), ['With wayPoint', 'Before MSFS', 'After MSFS is ready']);
  assert.equal(page.text('.wp-flow-step__about p'), 'Not running');
  // A list left open goes with its line.
  page.click(page.button('Change Volanta'));
  page.click(page.button('Change Volanta'));
  assert.equal(page.find('#moment-volanta').getAttribute('aria-expanded'), 'false');
  page.unmount();
});

test("each control posts its app's one change, by the routes there were", async () => {
  const page = await flows();
  page.click(page.button('Change Volanta'));
  page.click(page.button('Close Volanta after the flight'));
  await tick();
  page.click(page.find('#moment-volanta'));
  page.click(page.all('#moment-volanta-pop [role="option"]')[2]);
  await tick();
  page.click(page.button('Start Volanta'));
  await tick();
  page.click(page.button('Change Example Tool'));
  // What it says is what it does: off in every flow, and nothing of it forgotten.
  const off = page.button('Take off every flow: Example Tool');
  assert.equal(off.textContent, 'Take off every flow');
  assert.equal(page.text(`#${off.getAttribute('aria-describedby')}`), 'wayPoint keeps its options and the file you approved, and the app stays under Add an app.');
  assert.doesNotMatch(page.text('.wp-flow-step__panel'), /remove|delete/i);
  page.click(off);
  await tick();
  page.click(page.button('Change Any2GSX'));
  page.click(page.button('Close Any2GSX after the flight'));
  await tick();
  assert.deepEqual(page.setupPosts, [
    ['apps/app', { id: 'volanta', close: false }], ['apps/app', { id: 'volanta', moment: 'simRuns' }], ['apps/app', { id: 'volanta', on: false }],
    ['apps/app', { id: OWN, on: false }], ['closing/tool', { id: 'any2gsx', close: false }],
  ]);
  page.unmount();
});

test('the focus stays on the page when an app leaves the flow or changes its time', async () => {
  let view = loadSetup('apps');
  const page = await flows(view, { postSetup: async ([step, body]) => {
    if (step !== 'apps/app') return view;
    view = structuredClone(view);
    const lines = view.flows!.vamsysVatsim;
    const at = lines.findIndex((l) => l.id === body.id);
    const [line] = lines.splice(at, 1);
    if (body.moment) lines.splice(0, 0, { ...line, place: null });
    return view;
  } });
  page.click(page.button('Change Volanta'));
  page.click(page.find('#moment-volanta'));
  page.click(page.all('#moment-volanta-pop [role="option"]')[0]);
  await tick();
  assert.equal(document.activeElement!.id, 'moment-volanta');
  assert.equal(page.all('.wp-flow-step__name')[0].textContent, 'Volanta');
  page.click(page.button('Start Volanta'));
  await tick();
  assert.equal(page.all('#line-volanta').length, 0);
  assert.equal(document.activeElement!.id, 'flow-title');
  page.unmount();
});

test('an open line whose app left the flow is shut when the app is added again', async () => {
  const full = loadSetup('apps');
  const without = structuredClone(full);
  for (const lines of Object.values(without.flows!)) lines.splice(lines.findIndex((l) => l.id === OWN), 1);
  Object.assign(appOf(without, OWN), { on: false });
  const page = await flows(full, { postSetup: async ([, body]) => ((body as { on: boolean }).on ? full : without) });
  page.click(page.button('Change Example Tool'));
  page.click(page.button('Take off every flow: Example Tool'));
  await tick();
  assert.equal(page.all(`#change-${OWN}`).length, 0);
  page.click(page.button('Add an app'));
  await tick();
  page.click(inDialog(page, 'Example Tool'));
  await tick();
  assert.equal(page.button('Change Example Tool').getAttribute('aria-expanded'), 'false');
  assert.equal(page.all('.wp-flow-step__panel').length, 0);
  page.unmount();
});

// Risk 1.
test('away from the PC a line has no options field, nothing to press on an own app, and adding says where', async () => {
  const view = loadSetup('apps');
  view.apps!.canChange = false;
  // As the core sends it to a phone: without the options (AppsHostTests holds that).
  delete appOf(view, OWN).options;
  const page = await flows(view);
  for (const name of ['Volanta', 'Example Tool', 'REX Atmos Core']) {
    page.click(page.button(`Details ${name}`));
    assert.ok(page.button(name).disabled, `${name}: its switch is the PC's`);
    assert.deepEqual(controls(page), [], name);
    assert.match(page.text('.wp-flow-step__about'), /Changes are made on the PC/);
  }
  // A program's switch and ticks work there, as they did.
  assert.ok(!page.button('Active Sky').disabled);
  assert.equal(page.all('input').length, 0);
  // Even one that came with options shows none here.
  const slipped = structuredClone(view);
  appOf(slipped, OWN).options = 'secret-word';
  const other = await flows(slipped);
  other.click(other.button('Details Example Tool'));
  assert.ok(!other.app.innerHTML.includes('secret-word'));
  other.unmount();
  page.click(page.button('Add an app'));
  await tick();
  assert.equal(page.text(`${dialog} .wp-dialog__body`), 'Changes are made on the PC.');
  assert.equal(page.all(`${dialog} [role="tab"]`).length, 0);
  assert.deepEqual(page.setupPosts, []);
  page.unmount();
});

// Risk 2.
test('options that look like markup show as typed, and nothing here writes markup', async () => {
  const markup = '<img src=x onerror=alert(1)>';
  const view = loadSetup('apps');
  appOf(view, OWN).options = markup;
  appOf(view, OWN).name = markup;
  for (const lines of Object.values(view.flows!)) lines.find((l) => l.id === OWN)!.name = markup;
  const page = await flows(view);
  page.click(page.find(`#change-${OWN}`));
  assert.equal(page.find<HTMLInputElement>(`#options-${OWN}`).value, markup);
  assert.equal(lineOf(page, markup).querySelector('.wp-flow-step__name')!.textContent, markup);
  assert.equal(page.all('img').length, 0);
  page.unmount();
  for (const file of ['AppControls', 'AddApp', 'FlowsPage', 'YourApps']) {
    assert.doesNotMatch(readFileSync(new URL(`./components/${file}.tsx`, import.meta.url), 'utf8'), /innerHTML|insertAdjacentHTML|outerHTML/, file);
  }
});

// Risk 3.
test("after a line has moved, every control still changes that line's app", async () => {
  let view = loadSetup('apps');
  const page = await flows(view, { postSetup: async ([step]) => {
    if (step === 'flows/move') {
      view = structuredClone(view);
      const lines = view.flows!.vamsysVatsim;
      const at = lines.findIndex((l) => l.id === 'volanta');
      [lines[at], lines[at + 1]] = [lines[at + 1], lines[at]];
    }
    return view;
  } });
  const order = () => page.all('.wp-flow-step__name').map((n) => n.textContent).filter((n) => n === 'Volanta' || n === 'Example Tool');
  page.click(page.button('Change Volanta'));
  assert.deepEqual(order(), ['Volanta', 'Example Tool']);
  page.click(page.button('Move Volanta down'));
  await tick();
  assert.deepEqual(order(), ['Example Tool', 'Volanta']);
  assert.equal(page.find('#line-volanta').closest('li'), lineOf(page, 'Volanta'), 'the open line went with its app');
  // By where it stands, not by its name: the line now below, and the one that took its place.
  page.click(lineOf(page, 'Volanta').querySelector('.wp-switch')!);
  await tick();
  page.click(lineOf(page, 'Volanta').querySelector('.wp-flow-step__panel [role="checkbox"]')!);
  await tick();
  page.click(lineOf(page, 'Example Tool').querySelector('.wp-flow-step__toggle')!);
  page.click(lineOf(page, 'Example Tool').querySelectorAll('.wp-flow-step__panel [role="checkbox"]')[1]);
  await tick();
  assert.deepEqual(page.setupPosts.slice(1), [
    ['apps/app', { id: 'volanta', on: false }], ['apps/app', { id: 'volanta', on: false }], ['apps/app', { id: OWN, close: true }],
  ]);
  page.unmount();
});

// Risk 4.
test('opening and shutting every line and the dialog posts nothing, looked for apps before or not', async () => {
  for (const scanned of [true, false]) {
    const view = loadSetup('apps');
    view.apps!.scanned = scanned;
    const looked: string[] = [];
    const page = await flows(view, { appChoices: async (from) => { looked.push(from); return { apps: [] }; } });
    for (const press of page.all('.wp-flow-step__toggle')) { page.click(press); await tick(); page.click(press); await tick(); }
    page.click(page.button('Change Example Tool'));
    const field = page.find<HTMLInputElement>(`#options-${OWN}`);
    act(() => field.focus());
    act(() => field.blur());
    page.click(page.button('Change Example Tool'));
    for (const name of ['Add an app']) {
      page.click(page.button(name));
      await tick();
      for (const tab of page.all(`${dialog} [role="tab"]`)) { page.click(tab); await tick(); }
      page.click(page.button('Cancel'));
      await tick();
    }
    assert.deepEqual(page.setupPosts, [], `scanned ${scanned}`);
    assert.deepEqual(page.setupVersions, []);
    assert.equal(looked[0], 'installed');
    page.unmount();
  }
});

test('"Add an app" lists what was found and is not on, with what it does now, and one press adds it', async () => {
  const page = await flows();
  const add = page.button('Add an app');
  page.click(add);
  await tick();
  assert.equal(page.text(`${dialog} h2`), 'Add an app');
  assert.deepEqual(page.all('[role="tab"]').map((t) => t.textContent), ['Found', 'Installed', 'Running now', 'Browse']);
  assert.deepEqual(page.all(`${dialog} .wp-list-row`).map((r) => [r.querySelector('.wp-list-row__title')!.textContent, r.querySelector('.wp-list-row__meta')!.textContent]),
    [['Discord', 'Running'], ['Little Navmap', 'Started by the sim']]);
  // It holds no other setting: no switch, no tick, no field.
  assert.equal(page.all(`${dialog} :is([role="switch"], [role="checkbox"], input, .wp-select)`).length, 0);
  page.click(inDialog(page, 'Discord'));
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/app', { id: 'discord', on: true }]]);
  assert.equal(page.all(dialog).length, 0);
  assert.equal(document.activeElement, add, 'the focus is back where it was opened from');
  page.unmount();
});

test('the first look needs no press: the list comes once the core has looked', async () => {
  const known = loadSetup('apps');
  const fresh: SetupView = { ...known, apps: { ...known.apps!, scanned: false, groups: [] } };
  let now = fresh;
  let looked!: (v: { apps: never[] }) => void;
  const page = render(load('start-empty'), { setup: () => now, appChoices: () => new Promise((ok) => { looked = ok; }) });
  await openFlows(page);
  page.click(page.button('Add an app'));
  await tick();
  assert.match(page.text(dialog), /Looking for your apps…/);
  now = known;
  await act(async () => looked({ apps: [] }));
  assert.ok(inDialog(page, 'Discord'));
  assert.doesNotMatch(page.text(dialog), /Looking for/);
  assert.deepEqual(page.setupPosts, []);
  page.unmount();
});

test('Scan again looks once more and changes the list alone; a refusal is told in the dialog', async () => {
  const view = loadSetup('apps');
  const less = structuredClone(view);
  less.apps!.groups.forEach((g) => { g.apps = g.apps.filter((a) => a.tool || a.on); });
  less.apps!.simListReadable = false;
  let refuse = false;
  const page = await flows(view, { postSetup: async () => { if (refuse) throw new CoreError("wayPoint can't look now.", 503, 'no'); return less; } });
  page.click(page.button('Add an app'));
  await tick();
  page.click(page.button('Scan again'));
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/scan']]);
  assert.match(page.text(dialog), /No other app was found\. Look under Installed, Running now or Browse\./);
  assert.match(page.text(dialog), /the sim's start list could not be read/);
  refuse = true;
  page.click(page.button('Scan again'));
  await tick();
  await tick();
  assert.match(page.text(`${dialog} [role="alert"]`), /can't look now/);
  assert.ok(!page.button('Scan again').disabled);
  page.unmount();
});

// Risk 5.
test('the dialog sends only the id the core gave, from every list', async () => {
  const asked: string[] = [];
  const page = await flows(loadSetup('apps'), {
    appChoices: async (from) => {
      asked.push(from);
      // Were a path ever in the answer, it would not be sent back.
      return { apps: [{ id: `x-${from}`, name: 'C:\\Example\\tool.exe', path: 'C:\\Example\\tool.exe' } as never] };
    },
    browseApp: async () => ({ app: { id: 'x-picked', name: 'Example picked', path: 'C:\\Example\\picked.exe' } as never }),
  });
  for (const from of ['Installed', 'Running now', 'Browse']) {
    page.click(page.button('Add an app'));
    await tick();
    page.click(page.all('[role="tab"]').find((t) => t.textContent === from)!);
    await tick();
    assert.equal(page.all(`${dialog} input`).length, 0, 'no field to type a file in');
    page.click(from === 'Browse' ? page.button('Open the file window') : page.find(`${dialog} .wp-list-row`));
    await tick();
  }
  assert.deepEqual(asked, ['installed', 'running']);
  assert.deepEqual(page.setupPosts, ['x-installed', 'x-running', 'x-picked'].map((id) => ['apps/app', { id, on: true }]));
  page.unmount();
});

test('Locate opens the same dialog, and a refused change of a line is told on the page', async () => {
  const view = loadSetup('apps');
  for (const lines of Object.values(view.flows!)) Object.assign(lines.find((l) => l.id === 'volanta')!, { state: 'missing', control: null });
  appOf(view, 'volanta').state = 'missing';
  const page = await flows(view, {
    postSetup: async () => { throw new CoreError("wayPoint can't read that file.", 409, 'file-unreadable'); },
    browseApp: async () => { throw new CoreError("wayPoint can't open the file window.", 503, 'no-dialog'); },
  });
  const locate = page.button('Locate Volanta');
  page.click(locate);
  await tick();
  assert.equal(page.text(`${dialog} h2`), 'Add an app');
  page.click(page.all('[role="tab"]').find((t) => t.textContent === 'Browse')!);
  page.click(page.button('Open the file window'));
  await tick();
  assert.match(page.text(dialog), /can't open the file window/);
  page.click(page.button('Cancel'));
  await tick();
  assert.equal(document.activeElement, locate);
  // A missing app keeps its own controls: it can be taken off the flow, and "Not found" is not said twice.
  page.click(page.button('Change Volanta'));
  assert.equal(page.all('.wp-flow-step__about').length, 0);
  page.click(page.button('Start Volanta'));
  await tick();
  await tick();
  assert.match(page.text('.wp-app__banner'), /can't read that file/);
  page.unmount();
});

test('the foot has the note on two apps for the same hardware', async () => {
  const view = loadSetup('apps');
  const own = appOf(view, OWN);
  view.apps!.groups.push({ id: 'controls', title: 'Controls', apps: [{ ...own, id: 'simapppro', name: 'SimAppPro' }, { ...own, id: 'simapppro2', name: 'SimAppPro2' }] });
  const page = await flows(view);
  assert.match(page.text('.wp-flow-mains'), /SimAppPro and SimAppPro2 are both on/);
  page.unmount();
});

test('what was typed in the options is saved when the line is shut, once', async () => {
  const page = await flows();
  page.click(page.button('Change Example Tool'));
  const field = page.find<HTMLInputElement>(`#options-${OWN}`);
  act(() => field.focus());
  type(page, `#options-${OWN}`, '-quiet');
  act(() => field.blur());
  page.click(page.button('Change Example Tool'));
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/app', { id: OWN, options: '-quiet' }]]);
  page.unmount();
});

// Forget this app (1.0.13, K2e). The words are the content guide's.
const guide = readFileSync(new URL('../../../design-system/content-guide.md', import.meta.url), 'utf8').split('\n').find((l) => l.startsWith('| flows.line.forget |'))!;
const askForget = (page: Page, name = 'Example Tool') => page.click(page.button(`Forget this app: ${name}`));
const question = (page: Page) => page.all('.wp-flow-step__about[role="group"]');
const answer = (page: Page, words: string) => question(page)[0].querySelectorAll('button')[words === 'Keep it' ? 0 : 1];

test('Forget this app asks once in the line, in the words of the content guide, and says what stays', async () => {
  const page = await flows();
  page.click(page.button('Change Example Tool'));
  const press = page.button('Forget this app: Example Tool');
  assert.equal(press.textContent, 'Forget this app');
  const line = page.text(`#${press.getAttribute('aria-describedby')}`);
  page.click(press);
  assert.equal(question(page).length, 1);
  assert.deepEqual([...question(page)[0].querySelectorAll('button')].map((b) => b.textContent), ['Keep it', 'Forget it']);
  assert.equal(document.activeElement, answer(page, 'Keep it'), 'the focus is on the press that changes nothing');
  const words = question(page)[0].querySelector('p')!.textContent!;
  for (const said of [line, words.replace('Example Tool', '{Example Tool}'), 'Forget this app', 'Keep it', 'Forget it']) assert.ok(guide.includes(said), said);
  for (const stays of ['The app itself is not removed or closed', 'Flights you have flown keep its name', 'a copy you saved earlier with Reset still holds its options']) assert.ok(words.includes(stays), stays);
  assert.deepEqual(page.setupPosts, []);
  page.unmount();
});

test('Keep it, Esc and shutting the line send nothing, and the next opening asks nothing', async () => {
  const page = await flows();
  page.click(page.button('Change Example Tool'));
  askForget(page);
  page.click(answer(page, 'Keep it'));
  assert.equal(document.activeElement, page.button('Forget this app: Example Tool'));
  askForget(page);
  act(() => { answer(page, 'Keep it').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  assert.equal(question(page).length, 0);
  askForget(page);
  page.click(page.button('Change Example Tool'));
  page.click(page.button('Change Example Tool'));
  await tick();
  assert.equal(question(page).length, 0);
  assert.deepEqual(page.setupPosts, []);
  page.unmount();
});

test('Forget it sends one post, also pressed twice, and the row is gone with the focus on the flow', async () => {
  const full = loadSetup('apps');
  const without = structuredClone(full);
  for (const lines of Object.values(without.flows!)) lines.splice(lines.findIndex((l) => l.id === OWN), 1);
  without.apps!.groups = without.apps!.groups.filter((g) => g.id !== 'own');
  let done!: () => void;
  const page = await flows(full, { postSetup: () => new Promise((ok) => { done = () => ok(without); }) });
  page.click(page.button('Change Example Tool'));
  askForget(page);
  const forget = answer(page, 'Forget it');
  // Twice before the page is drawn anew.
  act(() => { forget.click(); forget.click(); });
  await tick();
  assert.ok(page.button('Forget this app: Example Tool').disabled);
  await act(async () => done());
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/app', { id: OWN, forget: true }]]);
  assert.equal(page.all(`#change-${OWN}`).length, 0);
  assert.equal(document.activeElement!.id, 'flow-title');
  page.unmount();
});

test('options typed and not saved yet are not sent after Forget it', async () => {
  const page = await flows();
  page.click(page.button('Change Example Tool'));
  askForget(page);
  const field = page.find<HTMLInputElement>(`#options-${OWN}`);
  const forget = answer(page, 'Forget it');
  act(() => field.focus());
  type(page, `#options-${OWN}`, 'secret-word');
  // As a mouse does it: down, the field is left, up, and the click; the field's save comes behind it.
  act(() => { forget.dispatchEvent(new window.MouseEvent('mousedown', { bubbles: true })); field.blur(); forget.dispatchEvent(new window.MouseEvent('mouseup', { bubbles: true })); forget.click(); });
  await act(() => new Promise((ok) => { setTimeout(ok, 20); }));
  assert.deepEqual(page.setupPosts, [['apps/app', { id: OWN, forget: true }]]);
  page.unmount();
});

test('a refused forget is told on the page and the line stays', async () => {
  const page = await flows(loadSetup('apps'), { postSetup: async () => { throw new CoreError('Your setup has changed since this page showed it.', 409, 'setup-changed'); } });
  page.click(page.button('Change Example Tool'));
  askForget(page);
  page.click(answer(page, 'Forget it'));
  await tick();
  await tick();
  assert.match(page.text('.wp-app__banner'), /Your setup has changed/);
  assert.ok(lineOf(page, 'Example Tool'));
  assert.equal(question(page).length, 0);
  page.unmount();
});

test('only an app the pilot added can be forgotten, and only on the PC; its name is never markup', async () => {
  const page = await flows();
  for (const press of page.all('.wp-flow-step__toggle')) {
    page.click(press);
    const own = press.id === `change-${OWN}`;
    assert.equal(/Forget this app/.test(page.text('.wp-flow-step__panel')), own, press.id);
  }
  page.unmount();
  const view = loadSetup('apps');
  const markup = '<img src=x onerror=alert(1)>';
  appOf(view, OWN).name = markup;
  for (const lines of Object.values(view.flows!)) lines.find((l) => l.id === OWN)!.name = markup;
  const typed = await flows(view);
  typed.click(typed.find(`#change-${OWN}`));
  askForget(typed, markup);
  assert.ok(question(typed)[0].textContent!.startsWith(`Forget ${markup}? `));
  assert.equal(typed.all('img').length, 0);
  typed.unmount();
  const device = loadSetup('apps');
  device.apps!.canChange = false;
  const away = await flows(device);
  away.click(away.button('Details Example Tool'));
  assert.doesNotMatch(away.text('.wp-flow-step__panel'), /Forget|Take off every flow/);
  away.unmount();
});

test('Add an app forgets one added before and taken off every flow: asked once, sent once, and told there when refused', async () => {
  const off = loadSetup('apps');
  Object.assign(appOf(off, OWN), { on: false });
  for (const lines of Object.values(off.flows!)) lines.splice(lines.findIndex((l) => l.id === OWN), 1);
  const without = structuredClone(off);
  without.apps!.groups = without.apps!.groups.filter((g) => g.id !== 'own');
  let refuse = true;
  const page = await flows(off, { postSetup: async () => { if (refuse) throw new CoreError('Your setup has changed since this page showed it.', 409, 'setup-changed'); return without; } });
  page.click(page.button('Add an app'));
  await tick();
  // The found apps that were never added have no such press.
  assert.ok(inDialog(page, 'Discord') && inDialog(page, 'Little Navmap'));
  assert.deepEqual(page.all(`${dialog} button`).filter((b) => b.textContent === 'Forget this app').map(spoken), ['Forget this app: Example Tool']);
  askForget(page);
  assert.ok(guide.includes(question(page)[0].querySelector('p')!.textContent!.replace('Example Tool', '{Example Tool}')));
  page.click(answer(page, 'Keep it'));
  askForget(page);
  act(() => { answer(page, 'Keep it').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  assert.equal(question(page).length, 0);
  assert.equal(page.all(dialog).length, 1);
  assert.deepEqual(page.setupPosts, []);
  askForget(page);
  page.click(answer(page, 'Forget it'));
  await tick();
  await tick();
  assert.match(page.text(`${dialog} [role="alert"]`), /Your setup has changed/);
  assert.equal(document.activeElement, page.button('Forget this app: Example Tool'));
  refuse = false;
  askForget(page);
  const forget = answer(page, 'Forget it');
  act(() => { forget.click(); forget.click(); });
  await tick();
  await tick();
  assert.deepEqual(page.setupPosts, [1, 2].map(() => ['apps/app', { id: OWN, forget: true }]), 'the refused one, and one more');
  assert.equal(page.all(`${dialog} [role="alert"]`).length, 0);
  assert.equal(inDialog(page, 'Example Tool'), undefined);
  assert.equal(document.activeElement!.id, 'dialog-title');
  page.unmount();
});
