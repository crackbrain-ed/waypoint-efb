import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import type { ClosingView, PegasusCountdown, SetupView, Snapshot } from './state.ts';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { load, loadDebrief, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});

const complete = load('pegasus-complete-countdown').pegasus!;
const submit = load('pegasus-submit-countdown').pegasus!;
const told = (snapshot: Snapshot, pegasus: PegasusCountdown | undefined): Snapshot => ({ ...snapshot, pegasus });

const banners = (page: Page) => page.all('.wp-app__banner .wp-banner__title, .wp-app__banner.wp-banner .wp-banner__title').map((t) => t.textContent!);
const nav = (page: Page, name: string) => page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === name)!);
const over = /That countdown is over/;

/** "Leave it to me" whose answers the test gives one by one. */
function answers() {
  const sent: { flightId: string; round: number; answer: () => void; refuse: () => void }[] = [];
  const leave = (flightId: string, round: number) => new Promise<void>((answer, reject) => {
    sent.push({ flightId, round, answer, refuse: () => reject(new CoreError('That countdown is over. Look in Pegasus.', 409, 'pegasus-over')) });
  });
  return { sent, leave };
}

/** The flight page at the stand, where the countdowns run. */
const stand = (pegasus?: PegasusCountdown): Snapshot => told(load('pegasus-complete-countdown'), pegasus);

async function onPage(name: string, pegasus: PegasusCountdown, options: Options = {}): Promise<Page> {
  const landed = name === 'Flight' || name === 'Debrief';
  const page = render(told(load(landed ? 'on-stand' : 'start-empty'), pegasus), { debrief: async () => loadDebrief('example'), ...options });
  if (name === 'Flows' || name === 'Settings') nav(page, name);
  if (name === 'Debrief') {
    page.click(page.all('button').find((b) => /debrief/i.test(b.textContent!))!);
    await tick();
    assert.equal(page.text('h1'), 'Debrief');
  }
  await tick();
  return page;
}

const titles: [PegasusCountdown['step'], string][] = [
  ['continue', "Passing Pegasus's notice"], ['refresh', 'Refreshing your bookings in Pegasus'],
  ['next', 'Opening your booking in Pegasus'], ['start', 'Starting your flight in Pegasus'],
  ['complete', 'Completing your flight in Pegasus'], ['submit', 'Sending your report in Pegasus'],
];
for (const [step, words] of titles) {
  test(`${step}: the banner says "${words}" with its button`, async () => {
    const page = await onPage('Fly', { ...complete, step });
    assert.equal(banners(page)[0], `${words} in 10 s`);
    page.click(page.button('Leave it to me'));
    assert.deepEqual(page.leaves, [[complete.flightId, complete.round]]);
    page.unmount();
  });
}

test('a step the page does not know gets a neutral title, never the report one', async () => {
  const page = await onPage('Fly', { ...complete, step: 'other' as PegasusCountdown['step'] });
  assert.equal(banners(page)[0], 'Pressing a button in Pegasus in 10 s');
  page.unmount();
});

for (const [view, words] of [[complete, 'Completing your flight in Pegasus'], [submit, 'Sending your report in Pegasus']] as const) {
  for (const name of ['Fly', 'Flight', 'Flows', 'Settings', 'Debrief']) {
    test(`${name}: "${words}" is said with its button, and the press names the flight and the round`, async () => {
      const page = await onPage(name, view);
      assert.equal(banners(page)[0], `${words} in 10 s`);
      assert.equal(page.find('.wp-app__banner [aria-hidden="true"]:not(svg):not(.wp-banner__icon)').textContent, ' in 10 s');
      page.click(page.button('Leave it to me'));
      assert.deepEqual(page.leaves, [[view.flightId, view.round]]);
      page.unmount();
    });
  }
}

test('the countdown comes first of two lines, and a second line does not take its button away', () => {
  const page = render(stand(complete));
  const button = page.button('Leave it to me');
  const s = stand(complete);
  page.update({ ...s, recorder: { ...s.recorder, state: 'failed', problem: null } });
  assert.deepEqual(banners(page), ['Completing your flight in Pegasus in 10 s', "wayPoint can't save the flight"]);
  assert.equal(page.button('Leave it to me'), button);
  page.update(s);
  assert.equal(page.button('Leave it to me'), button);
  page.unmount();
});

test('in a question the countdown is in the dialog', () => {
  const page = render(told(load('interrupted-sim-closed'), complete));
  assert.deepEqual(page.all('.wp-dialog__body > .wp-banner .wp-banner__title').map((t) => t.textContent), ['Completing your flight in Pegasus in 10 s']);
  page.click(page.find('.wp-dialog__body > .wp-banner button'));
  assert.deepEqual(page.leaves, [[complete.flightId, complete.round]]);
  page.update(told(load('interrupted-sim-closed'), undefined));
  assert.equal(page.all('.wp-dialog__body > .wp-banner').length, 0);
  page.unmount();
});

test('an open sheet closes when the countdown begins', () => {
  const landed = load('climb');
  const page = render(landed);
  page.click('.wp-tool-strip');
  assert.equal(page.all('.wp-app > [data-open]').length, 1);
  page.update(told(landed, complete));
  assert.equal(page.all('.wp-app > [data-open]').length, 0);
  page.unmount();
});

test('nothing of it with the socket lost or while locked', () => {
  const lost = render(stand(complete), { lost: true });
  assert.doesNotMatch(lost.text(), /Completing your flight in Pegasus|Leave it to me/);
  lost.unmount();
  const locked = render(stand(complete), { lock: { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0 } });
  assert.doesNotMatch(locked.text(), /Completing your flight in Pegasus|Leave it to me/);
  locked.unmount();
});

test('a double press sends one Leave', async () => {
  const { sent, leave } = answers();
  const page = render(stand(complete), { leave });
  page.click(page.button('Leave it to me'));
  page.click(page.button('Leave it to me'));
  assert.equal(sent.length, 1);
  await act(async () => sent[0].answer());
  page.click(page.button('Leave it to me'));
  assert.equal(sent.length, 2);
  page.unmount();
});

test('a late refusal of an older press is not told', async () => {
  const { sent, leave } = answers();
  const page = render(stand(complete), { leave });
  page.click(page.button('Leave it to me'));
  page.update(stand({ ...complete, step: 'submit', round: 2 }));
  page.click(page.button('Leave it to me'));
  await act(async () => sent[1].answer());
  await act(async () => sent[0].refuse());
  assert.doesNotMatch(page.text(), over);
  page.unmount();
});

test('a refusal is told after the countdown left, until another page, flight, countdown or press', async () => {
  const otherFlight = (): Snapshot => {
    const s = stand();
    return { ...s, flight: { ...s.flight!, id: 'another' } };
  };
  const goes: [string, (page: Page) => void][] = [
    ['another page', (page) => nav(page, 'Flows')],
    ['another flight', (page) => page.update(otherFlight())],
    ['another countdown', (page) => page.update(stand({ ...complete, step: 'submit', round: 2 }))],
  ];
  for (const [what, go] of goes) {
    const { sent, leave } = answers();
    const page = render(stand(complete), { leave });
    page.click(page.button('Leave it to me'));
    // The countdown is gone by the time the core refuses.
    page.update(stand());
    await act(async () => sent[0].refuse());
    assert.match(page.text(), over, what);
    page.update(stand());
    assert.match(page.text(), over, what);
    go(page);
    assert.doesNotMatch(page.text(), over, what);
    page.unmount();
  }

  const { sent, leave } = answers();
  const page = render(stand(complete), { leave });
  page.click(page.button('Leave it to me'));
  await act(async () => sent[0].refuse());
  assert.deepEqual(banners(page), ['Completing your flight in Pegasus in 10 s', 'That countdown is over. Look in Pegasus.']);
  page.click(page.button('Leave it to me'));
  assert.doesNotMatch(page.text(), over);
  page.unmount();
});

test('a refused Leave is told in a dialog', async () => {
  const { sent, leave } = answers();
  const page = render(told(load('interrupted-sim-closed'), complete), { leave });
  page.click(page.find('.wp-dialog__body > .wp-banner button'));
  await act(async () => sent[0].refuse());
  assert.match(page.text('.wp-dialog__body [role="alert"]'), over);
  page.unmount();
});

test('Keep and Leave with the same round do not hold each other up', async () => {
  const closing: ClosingView = load('closing-countdown').closing!;
  const kept: number[] = [];
  const { sent, leave } = answers();
  const page = render(stand(complete), { leave, keepOpen: (round) => { kept.push(round); return new Promise(() => {}); } });
  page.click(page.button('Leave it to me'));
  page.update({ ...stand(), closing: { ...closing, round: complete.round } });
  page.click(page.button('Keep them open'));
  assert.deepEqual([sent.length, kept], [1, [complete.round]]);
  page.unmount();
});

/** What the ask bar says, without the line that says how wayPoint will know. */
const barLine = (page: Page) => page.find('.wp-ask__line').firstChild!.textContent!.trim();

test('a note is under the ask, calm and amber, in place of the closing words', () => {
  for (const [name, note] of [
    ['pegasus-unproven', "wayPoint doesn't know Pegasus's refresh button yet, so it pressed nothing."],
    ['pegasus-send', null],
    ['pegasus-cant-tell', "Can't tell if the report went through. Look in Pegasus."],
  ] as const) {
    const page = render(load(name));
    assert.equal(page.all('.wp-ask__remind').length, note ? 1 : 0, name);
    if (note) {
      assert.equal(page.text('.wp-ask__remind'), note);
      assert.equal(page.all('.wp-ask__close').length, 0, name);
      assert.ok(page.button('Done') && page.button('Not this time'));
    } else {
      assert.equal(page.all('.wp-ask__close').length, 1);
    }
    page.unmount();
  }

  const amber = load('vamsys-pegasus-amber');
  const ask = amber.flight!.asks!.find((a) => a.id === 'startPegasus')!;
  ask.note = 'wayPoint pressed start, but saw no tracking.';
  const page = render(amber);
  assert.equal(page.text('.wp-ask__remind'), ask.note);
  assert.equal(page.all('.wp-ask__close').length, 0);
  assert.equal(barLine(page), `Parking brake released. ${ask.line}`);
  assert.ok(page.button('Open Pegasus') && page.button('Not this time'));
  page.unmount();
});

test('the report ask says to send it', () => {
  const page = render(load('pegasus-send'));
  assert.equal(page.text('.wp-ask__title'), 'Send your report in Pegasus');
  assert.equal(barLine(page), 'The summary is open in Pegasus: press Submit there.');
  page.unmount();
});

test('the amber Start Pegasus ask leads with Open Pegasus, and Done is the one to press only after it is pressed', () => {
  const page = render(load('vamsys-pegasus-amber'));
  assert.deepEqual(page.all('.wp-ask__actions > button').map((b) => b.textContent), ['Not this time', 'Open Pegasus']);
  assert.ok(page.button('Open Pegasus').className.includes('wp-button--primary'));
  page.click(page.button('Open Pegasus'));
  assert.deepEqual(page.planned, [{ type: 'pegasusOpen' }]);
  const after = page.all('.wp-ask__actions > button');
  assert.deepEqual(after.map((b) => b.textContent), ['Not this time', 'Open Pegasus', 'Done']);
  assert.ok(!after[1].className.includes('wp-button--primary'));
  assert.ok(after[2].className.includes('wp-button--primary'));
  page.unmount();
});
