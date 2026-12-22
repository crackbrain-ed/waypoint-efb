import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import type { ClosingView, SetupView, Snapshot } from './state.ts';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { lineOf, mains, openFlows } from './testing/flows.ts';
import { load, loadDebrief, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});

const countdown: ClosingView = load('closing-countdown').closing!;
const leftOpen: ClosingView = load('closing-left-open').closing!;
const held: ClosingView = { ...countdown, state: 'held' };
const told = (snapshot: Snapshot, closing: ClosingView): Snapshot => ({ ...snapshot, closing });

const banners = (page: Page) => page.all('.wp-app__banner .wp-banner__title, .wp-app__banner.wp-banner .wp-banner__title').map((t) => t.textContent!);
const bannerWords = (page: Page) => page.text('.wp-app__banner');
const nav = (page: Page, name: string) => page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === name)!);

for (const name of ['Fly', 'Flight', 'Flows', 'Settings', 'Debrief']) {
  test(`${name}: the countdown is said with its button, and the number is not read out`, async () => {
    const keeps: number[] = [];
    const only = await onPage(name, countdown, { keepOpen: async (round) => { keeps.push(round); } });
    assert.match(bannerWords(only), /MSFS closed\. Closing your apps in 30 s/);
    const hidden = only.find('.wp-app__banner [aria-hidden="true"]:not(svg):not(.wp-banner__icon)');
    assert.equal(hidden.textContent, ' in 30 s');
    assert.equal(only.find('.wp-banner[role="status"] .wp-banner__title').textContent, 'MSFS closed. Closing your apps in 30 s');
    only.click(only.button('Keep them open'));
    assert.deepEqual(keeps, [1]);
    only.unmount();
  });
}

async function onPage(name: string, closing: ClosingView, options: Options = {}): Promise<Page> {
  const landed = name === 'Flight' || name === 'Debrief';
  const page = render(told(load(landed ? 'on-stand' : 'start-empty'), closing), { debrief: async () => loadDebrief('example'), ...options });
  if (name === 'Flows' || name === 'Settings') nav(page, name);
  if (name === 'Debrief') {
    page.click(page.all('button').find((b) => /debrief/i.test(b.textContent!))!);
    await tick();
    assert.equal(page.text('h1'), 'Debrief');
  }
  await tick();
  return page;
}

test('the words of every state', () => {
  const words = (closing: ClosingView) => {
    const page = render(told(load('start-empty'), closing));
    const found = bannerWords(page);
    const buttons = page.all('.wp-banner__action button').length;
    page.unmount();
    return [found, buttons];
  };
  assert.deepEqual(words(held), ["MSFS closed. wayPoint can't tell if it is back, so your apps stay open.Keep them open", 1]);
  assert.deepEqual(words({ state: 'closing', round: 1, secondsLeft: null, tools: [{ id: 'vpilot', state: 'closing', why: null }] }),
    ['MSFS closed. Closing your apps.', 0]);
  assert.deepEqual(words({ state: 'flightCantTell', round: 1, secondsLeft: null, tools: [] }),
    ["MSFS closed. Your apps stay open: wayPoint can't tell if a flight is under way.", 0]);
  assert.deepEqual(words(leftOpen), [
    "Still open: vAMSYS Pegasus, Active SkyvAMSYS Pegasus: its flight isn't reported yet. Active Sky: didn't close.", 0]);
});

test('every reason has words of its own', () => {
  const reasons = ['notReported', 'reportUnproven', 'pegasusCantTell', 'stillOpen', 'noWindow', 'asking', 'otherPlace', 'noPath', 'cantRead', 'refused', 'cantTell', 'declined'] as const;
  const seen = reasons.map((why) => {
    const page = render(told(load('start-empty'), { state: 'left', round: 1, secondsLeft: null, tools: [{ id: 'gsx', state: 'leftOpen', why }] }));
    const body = page.text('.wp-banner__body');
    page.unmount();
    assert.match(body, /^GSX: .+\.$/);
    return body;
  });
  assert.equal(new Set(seen).size, reasons.length);
});

/** Two other lines: a store that fails and a sim without data, on the flight page. */
const troubled = (closing: ClosingView): Snapshot => {
  const s = told(load('sim-silent'), closing);
  return { ...s, recorder: { ...s.recorder, state: 'failed', problem: null } };
};

test('a closing line is never cut by two other lines: the countdown is first, what stayed open last', () => {
  let page = render(troubled(countdown));
  assert.deepEqual(banners(page), ['MSFS closed. Closing your apps in 30 s', "wayPoint can't save the flight"]);
  page.unmount();
  page = render(troubled(leftOpen));
  assert.deepEqual(banners(page), ["wayPoint can't save the flight", 'Still open: vAMSYS Pegasus, Active Sky']);
  page.unmount();
});

test('a second line does not take the countdown and its button away', () => {
  const page = render(told(load('start-empty'), countdown));
  const button = page.button('Keep them open');
  const s = told(load('start-empty'), countdown);
  page.update({ ...s, recorder: { ...s.recorder, state: 'failed', problem: null } });
  assert.equal(banners(page).length, 2);
  assert.equal(page.button('Keep them open'), button);
  page.update(s);
  assert.equal(page.button('Keep them open'), button);
  page.unmount();
});

test('with the socket lost no closing line shows, and nothing of it on the lock screen', () => {
  for (const closing of [countdown, held, leftOpen]) {
    const page = render(told(load('start-empty'), closing), { lost: true });
    assert.doesNotMatch(page.text(), /MSFS closed|Still open|Keep them open/);
    page.unmount();
    const locked = render(told(load('start-empty'), closing), { lock: { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0 } });
    assert.doesNotMatch(locked.text(), /MSFS closed|Still open|Keep them open/);
    locked.unmount();
  }
});

test('in a question the countdown is in the dialog, in both of them', () => {
  const keeps: number[] = [];
  const asked = load('interrupted-sim-closed');
  const page = render(told(asked, countdown), { keepOpen: async (round) => { keeps.push(round); } });
  const inside = () => page.all('.wp-dialog__body > .wp-banner .wp-banner__title').map((t) => t.textContent);
  assert.deepEqual(inside(), ['MSFS closed. Closing your apps in 30 s']);
  page.click(page.find('.wp-dialog__body > .wp-banner button'));
  assert.deepEqual(keeps, [1]);
  page.click(page.button('End as incomplete…'));
  assert.deepEqual(inside(), ['MSFS closed. Closing your apps in 30 s']);
  // What stayed open is no countdown: the page's line says it once the question is answered.
  page.update(told(asked, leftOpen));
  assert.deepEqual(inside(), []);
  page.update(told(asked, countdown), true);
  assert.deepEqual(inside(), []);
  page.unmount();
});

/** A flight that can be cancelled, on the flight page. */
const cancellable = (closing?: ClosingView): Snapshot => {
  const snapshot = load('plan-make');
  snapshot.flight!.canCancel = true;
  return closing ? told(snapshot, closing) : snapshot;
};
const openCancel = (page: Page) => {
  page.click(page.button('More'));
  page.click(page.button('Cancel this flight'));
};
const inDialog = (page: Page) => page.find('.wp-dialog__body > .wp-banner button') as HTMLButtonElement;
const actions = (page: Page) => page.all('.wp-dialog__actions button') as HTMLButtonElement[];

test('a countdown that begins over the cancel dialog is in it, and Keep them open works there', async () => {
  const { sent, keepOpen } = answers();
  const page = render(cancellable(), { keepOpen });
  openCancel(page);
  page.update(cancellable(countdown));
  assert.equal(page.text('.wp-dialog__title'), 'Cancel this flight?');
  assert.equal(page.text('.wp-dialog__body > .wp-banner .wp-banner__title'), 'MSFS closed. Closing your apps in 30 s');
  assert.equal(inDialog(page).closest('[inert]'), null);
  page.click(inDialog(page));
  assert.deepEqual(sent.map((s) => s.round), [1]);
  assert.deepEqual(page.cancelled, []);
  // A Keep under way takes neither answer to the question away.
  assert.ok(actions(page).every((b) => !b.disabled));
  await act(async () => sent[0].answer());
  assert.equal(page.all('.wp-dialog').length, 1);
  page.click(actions(page)[1]);
  assert.deepEqual(page.cancelled, [cancellable().flight!.id]);
  assert.equal(sent.length, 1);
  await tick();
  page.unmount();
});

test('the cancel dialog opened during a countdown has its button, and the menu is closed', async () => {
  const keeps: number[] = [];
  const page = render(cancellable(countdown), { keepOpen: async (round) => { keeps.push(round); }, cancel: () => new Promise(() => {}) });
  openCancel(page);
  assert.ok(page.find('#more').hasAttribute('hidden'));
  page.click(inDialog(page));
  await tick();
  assert.deepEqual(keeps, [1]);
  page.click(page.button('Keep the flight'));
  assert.equal(page.all('.wp-dialog').length, 0);
  assert.equal(page.button('Keep them open').closest('[inert]'), null);
  // While the cancel is being sent, the tools can still be kept.
  openCancel(page);
  page.click(actions(page)[1]);
  assert.equal(inDialog(page).disabled, false);
  page.click(inDialog(page));
  await tick();
  assert.deepEqual(keeps, [1, 1]);
  page.unmount();
});

test('a refused Keep is told in the cancel dialog', async () => {
  const { sent, keepOpen } = answers();
  const page = render(cancellable(countdown), { keepOpen });
  openCancel(page);
  page.click(inDialog(page));
  await act(async () => sent[0].refuse());
  assert.match(page.text('.wp-dialog__body [role="alert"]'), over);
  page.unmount();
});

test('an open sheet closes when the countdown begins', () => {
  const landed = load('climb');
  const page = render(landed);
  page.click('.wp-tool-strip');
  assert.equal(page.all('.wp-app > [data-open]').length, 1);
  page.update(told(landed, countdown));
  assert.equal(page.all('.wp-app > [data-open]').length, 0);
  page.unmount();
});

test('a refused Keep is told on the page and in a dialog, until the next press or another page', async () => {
  const refused = () => Promise.reject(new CoreError('That countdown is over. Nothing was changed.', 409, 'closing-over'));
  const page = render(told(load('start-empty'), countdown), { keepOpen: refused });
  page.click(page.button('Keep them open'));
  await tick();
  assert.deepEqual(banners(page), ['MSFS closed. Closing your apps in 30 s', 'That countdown is over. Nothing was changed.']);
  nav(page, 'Flows');
  assert.deepEqual(banners(page), ['MSFS closed. Closing your apps in 30 s']);
  page.click(page.button('Keep them open'));
  await tick();
  assert.equal(banners(page).length, 2);
  page.unmount();

  const asked = render(told(load('interrupted-sim-closed'), countdown), { keepOpen: refused });
  asked.click(asked.find('.wp-dialog__body > .wp-banner button'));
  await tick();
  assert.match(asked.text('.wp-dialog__body [role="alert"]'), /That countdown is over/);
  asked.unmount();
});

/** "Keep them open" whose answers the test gives one by one. */
function answers() {
  const sent: { round: number; answer: () => void; refuse: () => void }[] = [];
  const keepOpen = (round: number) => new Promise<void>((answer, reject) => {
    sent.push({ round, answer, refuse: () => reject(new CoreError('That countdown is over. Nothing was changed.', 409, 'closing-over')) });
  });
  return { sent, keepOpen };
}

const over = /That countdown is over/;

test('a double press sends one Keep, so the press that worked is not told as refused', async () => {
  const { sent, keepOpen } = answers();
  const page = render(told(load('start-empty'), countdown), { keepOpen });
  page.click(page.button('Keep them open'));
  page.click(page.button('Keep them open'));
  assert.equal(sent.length, 1);
  await act(async () => sent[0].answer());
  assert.doesNotMatch(page.text(), over);
  // Answered: the button, if it is still there, works again.
  page.click(page.button('Keep them open'));
  assert.equal(sent.length, 2);
  page.unmount();
});

test('a late refusal of an older press does not replace the answer to the newest', async () => {
  const { sent, keepOpen } = answers();
  const page = render(told(load('start-empty'), countdown), { keepOpen });
  page.click(page.button('Keep them open'));
  page.update(told(load('start-empty'), { ...countdown, round: 2 }));
  page.click(page.button('Keep them open'));
  assert.deepEqual(sent.map((s) => s.round), [1, 2]);
  await act(async () => sent[1].answer());
  await act(async () => sent[0].refuse());
  assert.doesNotMatch(page.text(), over);
  page.unmount();
});

test('a refusal goes with its countdown: not to the left-open line, a later round or a later flight', async () => {
  const later: (ClosingView | undefined)[] = [undefined, leftOpen, { ...countdown, round: 2 }];
  for (const next of later) {
    const { sent, keepOpen } = answers();
    const page = render(told(load('start-empty'), countdown), { keepOpen });
    page.click(page.button('Keep them open'));
    await act(async () => sent[0].refuse());
    assert.match(page.text(), over);
    // It can still be read while the tools are being asked.
    page.update(told(load('start-empty'), { state: 'closing', round: 1, secondsLeft: null, tools: [] }));
    assert.match(page.text(), over);
    page.update({ ...load('start-empty'), closing: next });
    assert.doesNotMatch(page.text(), over);
    // Nor does it come back.
    page.update(told(load('start-empty'), countdown));
    assert.doesNotMatch(page.text(), over);
    page.unmount();
  }
});

test('a refused Keep has the second place, before what the page was already told', async () => {
  const { sent, keepOpen } = answers();
  const page = await apps(setup(false), told(load('start-empty'), countdown), {
    keepOpen,
    postSetup: async () => { throw new CoreError("wayPoint can't save your setup. Nothing was changed.", 503, 'settings-unavailable'); },
  });
  page.click(page.find(main));
  await tick();
  await tick();
  assert.match(bannerWords(page), /can't save your setup/);
  page.click(page.button('Keep them open'));
  await act(async () => sent[0].refuse());
  assert.deepEqual(banners(page), ['MSFS closed. Closing your apps in 30 s', 'That countdown is over. Nothing was changed.']);
  page.unmount();
});

const setup = (on: boolean): SetupView => {
  const view = loadSetup('vatsim-connections');
  return { ...view, closing: { on, tools: view.closing.tools } };
};

async function apps(view: SetupView, snapshot: Snapshot = load('start-empty'), options: Options = {}): Promise<Page> {
  const page = render(snapshot, { setup: view, ...options });
  await openFlows(page);
  return page;
}

const main = `${mains} [aria-label="Close my apps when MSFS closes"]`;

test('the setting is a switch at the foot of the flow, off, with no ticks until it is on', async () => {
  const page = await apps(setup(false));
  const row = page.find(main).closest('.wp-list-row')!;
  assert.equal(row.querySelector('.wp-list-row__meta')!.textContent, 'Off');
  for (const press of page.all('.wp-flow-step__toggle')) page.click(press);
  assert.equal(page.all('[aria-label^="Close "][role="checkbox"]').length, 0);
  const toggle = page.find(main);
  assert.equal(toggle.getAttribute('aria-checked'), 'false');
  page.click(toggle);
  await tick();
  assert.deepEqual(page.setupPosts, [['closing', { on: true }]]);
  assert.deepEqual(page.setupVersions, ['example-version']);
  page.unmount();
});

test('on, every tool has its tick on its own line and each posts one change', async () => {
  const view = setup(true);
  const page = await apps(view);
  assert.ok(view.closing.tools.length >= 4);
  for (const { id, close } of view.closing.tools) {
    page.click(page.find(`#change-${id}`));
    const ticks = page.all(`#line-${id} [aria-label^="Close "][role="checkbox"]`);
    assert.equal(ticks.length, 1, id);
    assert.equal(ticks[0].getAttribute('aria-checked'), String(close), id);
    page.click(ticks[0]);
    await tick();
  }
  assert.deepEqual(page.setupPosts, view.closing.tools.map(({ id, close }) => ['closing/tool', { id, close: !close }]));
  page.unmount();
});

test('no tool to tick is said, and a tool left open shows its reason on its line, opened or not', async () => {
  const none = await apps({ ...setup(true), closing: { on: true, tools: [] } });
  assert.match(none.text(mains), /None of your apps was found and ticked at first run\./);
  none.unmount();
  const page = await apps(setup(true), told(load('start-empty'), leftOpen));
  assert.equal(lineOf(page, 'Active Sky').querySelector('.wp-flow-step__left')!.textContent, "Still open: didn't close");
  assert.equal(lineOf(page, 'Pegasus').querySelector('.wp-flow-step__left')!.textContent, "Still open: its flight isn't reported yet");
  assert.equal(page.all('.wp-flow-step__left').length, 2);
  assert.match(bannerWords(page), /Still open: vAMSYS Pegasus, Active Sky/);
  // A page that no longer hears the core says neither.
  page.update(told(load('start-empty'), leftOpen), true);
  assert.equal(page.all('.wp-flow-step__left').length, 0);
  page.unmount();
});

test("one of the pilot's own apps left open says why on its line too", async () => {
  const closing: ClosingView = { state: 'left', round: 1, secondsLeft: null, tools: [{ id: 'volanta', name: 'Volanta', state: 'leftOpen', why: 'declined' }, { id: 'gsx', state: 'closing', why: null }] };
  const page = await apps(loadSetup('apps'), told(load('start-empty'), closing));
  assert.match(lineOf(page, 'Volanta').textContent!, /Still open: runs as administrator, and Windows' question wasn't answered with yes/);
  assert.equal(page.all('.wp-flow-step__left').length, 1);
  page.unmount();
});

test('a refused switch is told as the core says it', async () => {
  const page = await apps(setup(false), load('start-empty'), {
    postSetup: async () => { throw new CoreError("wayPoint can't save your setup. Nothing was changed.", 503, 'settings-unavailable'); },
  });
  page.click(page.find(main));
  await tick();
  await tick();
  assert.match(bannerWords(page), /can't save your setup/);
  page.unmount();
});
