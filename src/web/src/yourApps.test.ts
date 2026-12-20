import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import type { AppNotice, SetupView, Snapshot } from './state.ts';
import { act, close, render, window, type Options, type Page } from './testing/dom.ts';
import { type } from './testing/airports.ts';
import { openApps } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const changed: AppNotice = { key: 'n1', id: 'volanta', name: 'Volanta', kind: 'changed' };
const words = (page: Page) => page.text('.wp-app__banner');
const titles = (page: Page) => page.all('.wp-app__banner .wp-banner__title').map((t) => t.textContent!);
const card = 'section[aria-label="Your apps"]';

async function apps(view: SetupView = loadSetup('apps'), options: Options = {}): Promise<Page> {
  const page = render(load('start-empty'), { setup: view, ...options });
  await openApps(page);
  return page;
}
const row = (page: Page, name: string) => {
  const found = page.all(`${card} .wp-list-row`).find((r) => r.querySelector('.wp-list-row__title')?.textContent === name);
  assert.ok(found, `no row ${name}`);
  return found;
};
const state = (page: Page, name: string) => row(page, name).querySelector('.wp-list-row__meta')!.textContent!;

test('the groups the core sends are shown, each app with its state', async () => {
  const page = await apps();
  const view = loadSetup('apps');
  assert.deepEqual(page.all(`${card} h3`).map((h) => h.textContent), view.apps!.groups.map((g) => g.title));
  assert.equal(state(page, 'Little Navmap'), 'Started by the sim');
  assert.equal(state(page, 'Volanta'), 'Not running');
  assert.equal(state(page, 'Discord'), 'Running');
  page.unmount();
});

test('the other states have words, and an unreadable sim list is said', async () => {
  const view = loadSetup('apps');
  const [discord, volanta] = ['discord', 'volanta'].map((id) => view.apps!.groups.flatMap((g) => g.apps).find((a) => a.id === id)!);
  discord.state = 'cantTell';
  volanta.state = 'missing';
  view.apps!.simListReadable = false;
  const page = await apps(view);
  assert.equal(state(page, 'Discord'), "Can't tell if it runs");
  assert.equal(state(page, 'Volanta'), "wayPoint can't find its file");
  assert.match(page.text(card), /wayPoint can't tell which apps the sim starts itself: the sim's start list could not be read\./);
  page.unmount();
});

test('each control posts its own change', async () => {
  const page = await apps();
  page.click(page.find(`${card} [role="switch"][aria-label="Discord"]`));
  await tick();
  page.click(page.find(`${card} [role="switch"][aria-label="Volanta"]`));
  await tick();
  page.click(page.find('#moment-volanta'));
  page.click(page.all('#moment-volanta-pop [role="option"]').find((o) => o.textContent === 'After MSFS is ready')!);
  await tick();
  page.click(page.find('[aria-label="Close Volanta after the flight"]'));
  await tick();
  assert.deepEqual(page.setupPosts, [
    ['apps/app', { id: 'discord', on: true }],
    ['apps/app', { id: 'volanta', on: false }],
    ['apps/app', { id: 'volanta', moment: 'simRuns' }],
    ['apps/app', { id: 'volanta', close: false }],
  ]);
  // An app that is off has no choice of when.
  assert.equal(page.all('#moment-discord').length, 0);
  page.unmount();
});

test('an added app that is on has its start options, kept on Enter and on leaving the field', async () => {
  const view = loadSetup('apps');
  const own = view.apps!.groups.find((g) => g.id === 'own')!.apps[0];
  const page = await apps(view);
  assert.equal(page.all(`${card} input`).length, 1);
  const field = page.find<HTMLInputElement>(`#options-${own.id}`);
  assert.equal(page.text(`label[for="options-${own.id}"]`), 'Start options (optional)');
  assert.equal(page.text(`#options-${own.id}-help`), "Words this program needs after its name. Most apps need none. Example: ReShade's inject64.exe needs FlightSimulator2024.exe here, and starts Before MSFS.");
  const leave = () => act(() => { field.focus(); field.blur(); });
  leave();
  assert.deepEqual(page.setupPosts, []);
  type(page, `#options-${own.id}`, 'FlightSimulator2024.exe');
  act(() => field.focus());
  page.key('Enter');
  await tick();
  type(page, `#options-${own.id}`, '-other');
  leave();
  await tick();
  assert.deepEqual(page.setupPosts, ['FlightSimulator2024.exe', '-other'].map((options) => ['apps/app', { id: own.id, options }]));
  page.unmount();
  own.on = false;
  const off = await apps(view);
  assert.equal(off.all(`${card} input`).length, 0);
  off.unmount();
});

/** The apps page with one added app, and a core that answers each change only when told. */
async function slow() {
  let view = loadSetup('apps');
  const own = () => view.apps!.groups.find((g) => g.id === 'own')!.apps[0];
  const waiting: (() => void)[] = [];
  const page = await apps(view, {
    postSetup: ([step, body], version) => new Promise((ok, no) => {
      waiting.push(() => {
        if (version !== view.version) return no(new CoreError('Your setup has changed.', 409, 'setup-changed'));
        view = { ...structuredClone(view), version: `${view.version}+` };
        if (step === 'apps/app') {
          const { id, ...change } = body as { id: string; options?: string };
          Object.assign(view.apps!.groups.flatMap((g) => g.apps).find((a) => a.id === id)!, change, change.options === undefined ? {} : { options: change.options.trim() });
        }
        ok(view);
      });
    }),
  });
  const selector = `#options-${own().id}`;
  const field = page.find<HTMLInputElement>(selector);
  return {
    page, field, own, waiting, write: (text: string) => type(page, selector, text),
    answer: async () => { waiting.shift()!(); await tick(); await tick(); },
  };
}

test('what is typed while the options are saved is saved too, by the last word', async () => {
  const { page, field, own, waiting, write, answer } = await slow();
  act(() => field.focus());
  write('one');
  page.key('Enter');
  write('one two');
  act(() => field.blur());
  await tick();
  assert.equal(waiting.length, 1);
  await answer();
  assert.equal(field.value, 'one two');
  await answer();
  assert.deepEqual(page.setupPosts.map(([, body]) => (body as { options: string }).options), ['one', 'one two']);
  assert.deepEqual([own().options, field.value, waiting.length], ['one two', 'one two', 0]);
  page.unmount();
});

test('a press on another control counts, and the options left by it are saved after it', async () => {
  const { page, field, own, waiting, write, answer } = await slow();
  act(() => field.focus());
  write('-a');
  const other = page.find<HTMLButtonElement>(`[aria-label="Close ${own().name} after the flight"]`);
  const mouse = (name: string) => act(() => { other.dispatchEvent(new window.MouseEvent(name, { bubbles: true, cancelable: true })); });
  mouse('mousedown');
  act(() => other.focus());
  assert.deepEqual([other.disabled, waiting.length], [false, 0]);
  mouse('mouseup');
  page.click(other);
  await act(() => new Promise((ok) => setTimeout(ok, 5)));
  await answer();
  await answer();
  assert.deepEqual(page.setupPosts.map(([, body]) => body), [{ id: own().id, close: true }, { id: own().id, options: '-a' }]);
  assert.deepEqual([own().close, own().options, field.value], [true, '-a', '-a']);
  page.unmount();
});

test('Escape drops what was typed in the options', async () => {
  const { page, field, write } = await slow();
  act(() => field.focus());
  write('-a');
  page.key('Escape');
  // It closes the sheet as everywhere, and nothing is kept of what was typed.
  act(() => field.blur());
  await tick();
  page.click(page.button('Add an app'));
  await tick();
  assert.deepEqual([page.find<HTMLInputElement>(`#${field.id}`).value, page.setupPosts.length], ['', 0]);
  page.unmount();
});

test('SimAppPro and SimAppPro2 both on have one quiet line', async () => {
  const view = loadSetup('apps');
  const row = (id: string, name: string, on: boolean) => ({ id, name, tool: false, on, moment: 'withWayPoint' as const, close: false, state: 'notRunning' as const });
  const line = /SimAppPro and SimAppPro2 are both on\. They drive the same WINCTRL hardware, so one is usually enough\./;
  for (const [one, two] of [[true, true], [true, false], [false, true]]) {
    const page = await apps({ ...view, apps: { ...view.apps!, groups: [{ id: 'controls', title: 'Controls', apps: [row('simapppro2', 'SimAppPro2', two), row('simapppro', 'SimAppPro', one)] }] } });
    assert.equal(line.test(page.text(card)), one && two);
    page.unmount();
  }
  // Added by hand before wayPoint knew it.
  for (const on of [true, false]) {
    const page = await apps({ ...view, apps: { ...view.apps!, groups: [{ id: 'controls', title: 'Controls', apps: [row('simapppro', 'SimAppPro', true)] },
      { id: 'own', title: 'Added by you', apps: [{ ...row('x-1', 'SimAppPro2', on), options: '' }] }] } });
    assert.deepEqual(page.all(`${card} [role="group"]`).map((g) => line.test(g.textContent!)), [on, false]);
    page.unmount();
  }
});

test("the tools' rows tick what wayPoint's own rules allow, and have no switch and no moment", async () => {
  const view = loadSetup('apps');
  const page = await apps(view);
  for (const name of ['GSX', 'Any2GSX', 'Active Sky FS', 'vPilot']) assert.equal(row(page, name).querySelectorAll('[role="switch"], .wp-select').length, 0, name);
  for (const name of ['GSX', 'Any2GSX']) assert.equal(row(page, name).querySelectorAll(`[aria-label="Start ${name}"]`).length, 0, name);
  const start = view.starting.tools.find((t) => t.id === 'activeSky')!;
  page.click(row(page, 'Active Sky FS').querySelector('[aria-label="Start Active Sky FS"]')!);
  await tick();
  const close_ = view.closing.tools.find((t) => t.id === 'any2gsx')!;
  page.click(row(page, 'Any2GSX').querySelector('[aria-label="Close Any2GSX"]')!);
  await tick();
  assert.deepEqual(page.setupPosts, [['starting/tool', { id: 'activeSky', start: !start.start }], ['closing/tool', { id: 'any2gsx', close: !close_.close }]]);
  page.unmount();
});

test("a tool's ticks show only while their main switch is on", async () => {
  const view = loadSetup('apps');
  view.closing.on = false;
  const page = await apps(view);
  assert.equal(page.all(`${card} [aria-label="Close GSX"]`).length, 0);
  assert.equal(page.all(`${card} [aria-label="Start Active Sky FS"]`).length, 1);
  page.unmount();
  const off = await apps({ ...view, starting: { ...view.starting, on: false } });
  assert.equal(off.all(`${card} [aria-label="Start Active Sky FS"]`).length, 0);
  assert.equal(row(off, 'Active Sky FS').querySelectorAll('.wp-conn__edit').length, 0);
  off.unmount();
});

test('away from the PC the rows are read only', async () => {
  const view = loadSetup('apps');
  view.apps!.canChange = false;
  view.apps!.scanned = false;
  const page = await apps(view);
  assert.match(page.text(card), /Changes are made on the PC\./);
  assert.equal(page.all(`${card} button`).length, 0);
  assert.equal(state(page, 'Volanta'), 'On · Not running');
  assert.deepEqual(page.setupPosts, []);
  page.unmount();
});

test('the first look is asked for once, and again with Scan again', async () => {
  const view = loadSetup('apps');
  const unscanned = { ...view, apps: { ...view.apps!, scanned: false, groups: [] } };
  const page = await apps(unscanned, { postSetup: async () => view });
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/scan']]);
  assert.ok(row(page, 'Volanta'));
  page.click(page.button('Scan again'));
  await tick();
  assert.deepEqual(page.setupPosts, [['apps/scan'], ['apps/scan']]);
  page.unmount();
});

test('an app is added from the installed list, the running list or the file window', async () => {
  const asked: string[] = [];
  const page = await apps(loadSetup('apps'), {
    appChoices: async (from) => {
      asked.push(from);
      return { apps: [{ id: `x-${from}`, name: `Example ${from}` }] };
    },
    browseApp: async () => ({ app: { id: 'x-picked', name: 'Example picked' } }),
    postSetup: async () => loadSetup('apps'),
  });
  const add = async () => {
    page.click(page.button('Add your own'));
    await tick();
    assert.equal(page.text('[role="dialog"] h2'), 'Add your own');
  };
  const tab = async (name: string) => {
    page.click(page.all('[role="tab"]').find((t) => t.textContent === name)!);
    await tick();
  };
  await add();
  page.click(page.all('[role="dialog"] button').find((b) => b.textContent === 'Example installed')!);
  await tick();
  // Back on the apps sheet it was opened from.
  assert.deepEqual(page.all('[role="dialog"]').map((d) => d.getAttribute('aria-labelledby')), ['apps-title']);
  await add();
  await tab('Running now');
  page.click(page.all('[role="dialog"] button').find((b) => b.textContent === 'Example running')!);
  await tick();
  await add();
  await tab('Browse');
  page.click(page.button('Open the file window'));
  await tick();
  assert.deepEqual(asked, ['installed', 'installed', 'running', 'installed']);
  assert.deepEqual(page.setupPosts, ['x-installed', 'x-running', 'x-picked'].map((id) => ['apps/app', { id, on: true }]));
  page.unmount();
});

test("the file window's refusal is told in the dialog, and a refused change on the page", async () => {
  const page = await apps(loadSetup('apps'), {
    appChoices: async () => ({ apps: [] }),
    browseApp: async () => { throw new CoreError("wayPoint can't open the file window.", 503, 'no-dialog'); },
    postSetup: async () => { throw new CoreError("wayPoint can't read that file.", 409, 'file-unreadable'); },
  });
  page.click(page.button('Add your own'));
  await tick();
  assert.match(page.text('[role="dialog"]'), /Nothing found here\./);
  page.click(page.all('[role="tab"]').find((t) => t.textContent === 'Browse')!);
  page.click(page.button('Open the file window'));
  await tick();
  assert.match(page.text('[role="dialog"]'), /can't open the file window/);
  page.click(page.button('Cancel'));
  page.click(page.find(`${card} [role="switch"][aria-label="Discord"]`));
  await tick();
  assert.match(words(page), /can't read that file/);
  page.unmount();
});

async function lastStep(): Promise<Page> {
  const done = { ...loadSetup('done'), apps: loadSetup('apps').apps };
  const page = render({ ...load('start-empty'), setup: { ...load('start-empty').setup, stored: false } }, { setup: done });
  await tick();
  page.click(page.button('Set up'));
  for (let i = 0; i < 4 && page.all(card).length === 0; i++) {
    page.click(page.find('.wp-wizard__actions button'));
    await tick();
  }
  return page;
}

test("the first run's last step has the card too", async () => {
  const page = await lastStep();
  assert.equal(page.all(card).length, 1);
  page.unmount();
});

test('in the first run "Starts" opens and picks a moment, and "Add your own" holds the page behind it', async () => {
  const page = await lastStep();
  const before = page.setupPosts.length;
  page.click(page.find('#moment-volanta'));
  page.click(page.all('#moment-volanta-pop [role="option"]').find((o) => o.textContent === 'After MSFS is ready')!);
  await tick();
  assert.deepEqual(page.setupPosts.slice(before), [['apps/app', { id: 'volanta', moment: 'simRuns' }]]);
  page.click(page.button('Add your own'));
  await tick();
  assert.ok(page.find('.wp-wizard__body').hasAttribute('inert'));
  assert.ok(!page.find('[role="dialog"]').hasAttribute('inert'));
  page.click(page.button('Cancel'));
  await tick();
  assert.ok(!page.find('.wp-wizard__body').hasAttribute('inert'));
  page.unmount();
});

for (const name of ['app-changed', 'app-changed-start'] as const) {
  test(`${name}: the changed app is asked about with both buttons`, async () => {
    const page = render(load(name));
    assert.match(words(page), /Volanta has changed since you added it.*An update does that too\. Start it\?/);
    page.click(page.button('Start'));
    await tick();
    page.click(page.button("Don't start"));
    await tick();
    assert.deepEqual(page.appAnswers, [['n1', true], ['n1', false]]);
    page.unmount();
  });
}

test('the notice keeps one of the two places beside other lines, a countdown and the closing line', () => {
  const start = load('app-changed-start');
  const two: Snapshot = { ...start, recorder: { ...start.recorder, state: 'failed', problem: 'The file could not be written.' } };
  const closing = load('closing-countdown').closing!;
  const lost = render(two, { lost: true });
  assert.ok(!words(lost).includes('Volanta'));
  lost.unmount();
  for (const [snapshot, first] of [
    [two, null],
    [{ ...two, closing }, 'MSFS closed. Closing your apps'],
    [{ ...two, closing: { ...closing, state: 'closing' as const } }, null],
  ] as const) {
    const page = render(snapshot);
    assert.equal(titles(page).length, 2);
    assert.ok(titles(page).some((t) => t.startsWith('Volanta has changed')), titles(page).join());
    if (first) assert.ok(titles(page)[0].startsWith(first));
    page.unmount();
  }
});

test('a failed start is told with its reason and one button', async () => {
  const start = load('start-empty');
  const reasons = {
    needsAdmin: /administrator/, missing: /can't find its file/, refused: /Windows didn't start it/, cantTell: /couldn't check it safely/,
    badOptions: /Start options can have up to 200 characters, on one line\./,
  } as const;
  for (const [why, said] of Object.entries(reasons)) {
    const page = render({ ...start, appNotices: [{ ...changed, kind: 'failed', why: why as keyof typeof reasons }] });
    assert.match(words(page), /Volanta didn't start/);
    assert.match(words(page), said);
    page.click(page.button('OK'));
    await tick();
    assert.deepEqual(page.appAnswers, [['n1', false]]);
    page.unmount();
  }
});

test('one notice at a time, a second press waits, and refusal words go with their notice', async () => {
  const start = load('start-empty');
  const two = { ...start, appNotices: [changed, { ...changed, key: 'n2', name: 'Discord' }] };
  let refuse!: (e: Error) => void;
  const page = render(two, { answerApp: () => new Promise<void>((_, no) => { refuse = no; }) });
  assert.ok(!words(page).includes('Discord'));
  page.click(page.button('Start'));
  page.click(page.button('Start'));
  assert.equal(page.appAnswers.length, 1);
  await act(async () => refuse(new CoreError('That question is over. Nothing was started.', 409, 'notice-over')));
  assert.match(words(page), /Volanta has changed.*That question is over/);
  page.update({ ...start, appNotices: [two.appNotices[1]] });
  assert.ok(!words(page).includes('That question is over'));
  assert.match(words(page), /Discord has changed/);
  page.unmount();
});
