import assert from 'node:assert/strict';
import { after, mock, test } from 'node:test';
import { act, clipboard, close, document, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

after(close);

const settle = () => act(async () => {});

test('only an answer closes the dialog, and the bar behind it says when the flight stopped', () => {
  const page = render(load('interrupted-sim-closed'));
  page.key('Escape');
  page.click('.wp-dialog-backdrop');
  assert.ok(page.find('.wp-dialog'));
  assert.match(page.text('.wp-action-bar'), /^This flight was interrupted at \d\d:\d\dZ\.$/);
  assert.ok(page.find('.wp-action-bar').hasAttribute('inert'));
  page.unmount();
});

test('Resume sends one answer and can\'t be pressed again while it runs', async () => {
  let done = () => {};
  const page = render(load('interrupted-sim-closed'), { answer: () => new Promise((resolve) => { done = resolve; }) });
  page.click(page.button('Resume flight'));
  assert.ok(page.button('Resume flight').disabled && page.button('End as incomplete…').disabled);
  assert.deepEqual(page.answers, [[load('interrupted-sim-closed').flight!.id, 'resume']]);
  done();
  await settle();
  assert.ok(!page.button('Resume flight').disabled);
  page.unmount();
});

test('an answer carries the question as the latest snapshot asks it', async () => {
  const first = load('interrupted-sim-closed');
  const page = render(first);
  page.click(page.button('Resume flight'));
  await settle();
  const changed = load('interrupted-sim-closed');
  changed.flight!.interruption!.recordingSince = '2026-01-10T10:30:00+00:00';
  page.update(changed);
  page.click(page.button('End as incomplete…'));
  page.click(page.button('End as incomplete'));
  await settle();
  assert.deepEqual(page.questions, [first.flight!.interruption, changed.flight!.interruption]);
  page.unmount();
});

test('a refused answer is shown in the dialog, which stays', async () => {
  const page = render(load('interrupted-sim-closed'), { answer: () => Promise.reject(new Error('The flight file is busy.')) });
  page.click(page.button('Resume flight'));
  await settle();
  assert.equal(page.text('.wp-dialog [role="alert"]'), 'The flight file is busy.');
  page.click(page.button('End as incomplete…'));
  assert.equal(page.all('.wp-dialog [role="alert"]').length, 0, 'the refusal belongs to the answer given');
  page.unmount();
});

test('End asks once more, lists what goes and what stays, and Keep goes back', async () => {
  const page = render(load('interrupted-sim-closed'));
  page.click(page.button('End as incomplete…'));
  assert.equal(page.text('.wp-dialog__title'), 'End this flight as incomplete?');
  assert.equal(document.activeElement, page.find('.wp-dialog__title'));
  assert.match(page.text('.wp-limits'), /Kept:.*Not there: a landing, the rest of the flight\./);
  page.key('Escape');
  assert.ok(page.find('.wp-limits'));
  page.click(page.button('Keep the flight'));
  assert.ok(page.button('Resume flight'));
  assert.deepEqual(page.answers, []);
  page.click(page.button('End as incomplete…'));
  page.click(page.button('End as incomplete'));
  await settle();
  assert.deepEqual(page.answers, [[load('interrupted-sim-closed').flight!.id, 'end']]);
  page.unmount();
});

test('the confirm names a landing as missing unless it was recorded before the interruption', () => {
  const before = load('interrupted-sim-closed');
  before.flight!.interruption!.landedAt = before.flight!.interruption!.at;
  let page = render(before);
  page.click(page.button('End as incomplete…'));
  assert.match(page.text('.wp-limits'), /Not there: the rest of the flight\./);
  page.unmount();

  const after = load('interrupted-sim-closed');
  after.flight!.figures.landedAt = after.now;
  page = render(after);
  page.click(page.button('End as incomplete…'));
  assert.match(page.text('.wp-limits'), /Not there: a landing, the rest of the flight\./);
  page.unmount();
});

test('the dialog says nothing of what was recorded after the interruption', () => {
  const s = load('interrupted-sim-closed');
  s.flight!.interruption!.offBlocksAt = null;
  s.flight!.interruption!.firstStage = 'cruise';
  s.flight!.figures.offBlocksAt = s.now;
  const page = render(s);
  assert.doesNotMatch(page.text('[aria-labelledby="recorded"]'), /Off blocks|Taxi out/);
  page.unmount();
});

test('the confirm names what is dropped and what stays as new flights', () => {
  const dropped = load('interrupted-restart');
  let page = render(dropped);
  page.click(page.button('End as incomplete…'));
  assert.match(page.text('.wp-limits'), /What was recorded since \d\d:\d\dZ is dropped\./);
  page.unmount();

  const kept = load('interrupted-restart');
  Object.assign(kept.flight!.interruption!, { onEnd: 'newFlight', keptSince: kept.now, keptFlights: 2, droppedSince: kept.now });
  page = render(kept);
  page.click(page.button('End as incomplete…'));
  assert.match(page.text('.wp-limits'), /stays as 2 new flights\..*The rest recorded since \d\d:\d\dZ is dropped\./);
  page.unmount();
});

test('the note says what Resume does now, for every cause', () => {
  const note = (change: object) => {
    const s = load('interrupted-sim-closed');
    Object.assign(s.flight!.interruption!, change);
    const page = render(s);
    const text = page.text('.wp-dialog .wp-inline-note');
    page.unmount();
    return text;
  };
  const since = '2026-01-10T10:30:00+00:00';
  assert.match(note({ cause: 'simClosed', resumeWaits: true }), /^Resume waits for the sim and the aircraft\./);
  assert.match(note({ cause: 'flightReplaced', resumeWaits: true }), /^Resume waits for your aircraft\./);
  assert.equal(note({ cause: 'flightReplaced', resumeWaits: false, recordingSince: since }),
    'Resume takes effect at once. What has been recorded since 10:30Z becomes part of this flight. '
    + 'The time in between is marked on the strip as not recorded.');
  assert.match(note({ cause: 'coreRestart', resumeWaits: false, recordingSince: since, resumeSplits: true }),
    /^Resume takes effect at once\. The flights recorded after this one landed stay as new flights\./);
});

test('nothing can be answered while the core isn\'t heard', () => {
  const page = render(load('interrupted-sim-closed'), { lost: true });
  assert.ok(page.button('Resume flight').disabled && page.button('End as incomplete…').disabled);
  page.unmount();
  const waiting = render(load('resume-waiting'), { lost: true });
  assert.ok(waiting.button('End as incomplete…').disabled);
  waiting.unmount();
});

test('the next interruption starts from the first question', () => {
  const page = render(load('interrupted-sim-closed'));
  page.click(page.button('End as incomplete…'));
  page.update(load('interrupted-restart'));
  assert.ok(page.button('Resume flight'));
  page.unmount();
});

test('waiting to resume: the position is copied, said for 4 s, and End still asks first', async () => {
  mock.timers.enable({ apis: ['setTimeout'] });
  const page = render(load('resume-waiting'));
  assert.equal(page.all('.wp-dialog').length, 0);
  page.click(page.button('Copy position'));
  await settle();
  assert.match(clipboard.text!, /\d/);
  assert.equal(page.text('.wp-toast__body'), clipboard.text);
  act(() => { mock.timers.tick(4000); });
  assert.equal(page.all('.wp-toast').length, 0);
  page.click(page.button('End as incomplete…'));
  assert.equal(page.text('.wp-dialog__title'), 'End this flight as incomplete?');
  page.click(page.button('Keep the flight'));
  assert.equal(page.all('.wp-dialog').length, 0);
  mock.timers.reset();
  page.unmount();
});

test('a clipboard that refuses says nothing', async () => {
  clipboard.refuse = true;
  const page = render(load('resume-waiting'));
  page.click(page.button('Copy position'));
  await settle();
  assert.equal(page.all('.wp-toast').length, 0);
  clipboard.refuse = false;
  page.unmount();
});

test('without a last position there is nothing to copy, and the board says so', () => {
  const blind = load('resume-waiting');
  blind.flight!.interruption!.lastSeen = null;
  const page = render(blind);
  assert.throws(() => page.button('Copy position'));
  assert.match(page.text('.wp-now-band'), /Not recorded/);
  page.unmount();
});

const cancellable = () => {
  const snapshot = load('plan-make');
  snapshot.flight!.canCancel = true;
  return snapshot;
};
const openCancel = (page: ReturnType<typeof render>) => {
  page.click(page.button('More'));
  page.click(page.button('Cancel this flight'));
};

test('Cancel asks once, says what stays, and Keep puts the focus back on More', async () => {
  const page = render(cancellable());
  openCancel(page);
  assert.equal(page.text('.wp-dialog__title'), 'Cancel this flight?');
  assert.equal(page.text('.wp-dialog__body p'), "wayPoint discards this flight and what it recorded. It won't be in Recent flights.");
  assert.deepEqual(page.all('.wp-dialog .wp-limits li').map((li) => li.textContent), [
    'Kept: what you picked and typed on Fly.',
    'Starting stops: no app that still waits is started. What already runs is left alone.',
    'Stays as it is: a booking, plan or filing already made elsewhere. wayPoint cancels nothing in any other system.',
    "wayPoint won't use that plan or booking for another flight.",
  ]);
  assert.deepEqual(page.all('.wp-dialog__actions button').map((b) => b.textContent), ['Keep the flight', 'Cancel this flight']);
  assert.ok(page.all('.wp-dialog__actions button')[1].classList.contains('wp-button--danger'));
  assert.ok(page.find('.wp-action-bar').hasAttribute('inert'));
  page.key('Escape');
  assert.ok(page.find('.wp-dialog'));
  page.click(page.button('Keep the flight'));
  assert.equal(page.all('.wp-dialog').length, 0);
  assert.equal(document.activeElement, page.button('More'));
  assert.deepEqual(page.cancelled, []);
  page.unmount();
});

test('a cancel is sent once, and can\'t be pressed while it runs or while wayPoint is lost', async () => {
  let done = () => {};
  const page = render(cancellable(), { cancel: () => new Promise((resolve) => { done = resolve; }) });
  openCancel(page);
  const confirm = () => page.all('.wp-dialog__actions button') as HTMLButtonElement[];
  page.click(confirm()[1]);
  assert.ok(confirm().every((b) => b.disabled));
  assert.deepEqual(page.cancelled, [cancellable().flight!.id]);
  done();
  await settle();
  assert.equal(page.all('.wp-dialog').length, 0);
  openCancel(page);
  page.update(cancellable(), true);
  assert.ok(confirm().every((b) => b.disabled));
  page.unmount();
});

test('a refused cancel is told in the dialog, and on the page once the dialog has gone', async () => {
  let refuse = () => {};
  const page = render(cancellable(), { cancel: () => new Promise((_, reject) => { refuse = () => reject(new Error('The file is busy.')); }) });
  openCancel(page);
  page.click(page.all('.wp-dialog__actions button')[1]);
  refuse();
  await settle();
  assert.equal(page.text('.wp-dialog [role="alert"]'), 'The file is busy.');
  page.click(page.button('Keep the flight'));
  // The refusal was answered by keeping the flight: it doesn't stay on the page.
  assert.ok(!page.app.textContent!.includes('The file is busy.'));
  openCancel(page);
  assert.equal(page.all('.wp-dialog [role="alert"]').length, 0);
  page.click(page.all('.wp-dialog__actions button')[1]);
  const gone = load('plan-make');
  delete gone.flight!.canCancel;
  page.update(gone);
  refuse();
  await settle();
  assert.equal(page.all('.wp-dialog').length, 0);
  assert.match(page.text('.wp-banner'), /The file is busy\./);
  page.unmount();
});

test('MSFS that runs with no link yet is not said to be off, in the dialog or on the board', () => {
  for (const name of ['interrupted-sim-closed', 'resume-waiting']) {
    const snapshot = load(name);
    snapshot.sim.state = 'off';
    snapshot.tools = [{ ...snapshot.tools.find((t) => t.id === 'msfs2024')!, id: 'msfs2024', state: 'running' }];
    const page = render(snapshot);
    assert.match(page.text(), /isn't connected yet|Not connected yet/, name);
    assert.doesNotMatch(page.text(), /isn't running|Not running|Start MSFS/, name);
    page.unmount();
  }
});
