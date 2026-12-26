// What lies over every page: the question before the flight is dropped or ended, the message, the report. The tablet: aroundTablet.test.ts.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { ReportFact } from '../../report.ts';
import type { Snapshot } from '../../state.ts';
import { focused, hold, key, load, openLine, openMore, pressThere, refusedKey, shownNow, reportPress, tick, type Shown } from '../../testing/aroundViews.ts';
import { dispatchViews } from '../../testing/dispatchViews.ts';
import { moreViews, REPORTED, TOO_LATE } from '../../testing/moreViews.ts';
import { act, clipboard, close, document, media, window, type Page } from '../../testing/dom.ts';

after(close);
const facts: ReportFact[] = JSON.parse(readFileSync(new URL('../../../../../tests/fixtures/report/facts.json', import.meta.url), 'utf8'));
// jsdom follows no link; it would only say so on every press.
window.addEventListener('click', (e: Event) => { if ((e.target as Element).closest('a')) e.preventDefault(); });

const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
const said = () => dialog()!.textContent!;
const answer = (press: string, n = 0) => [...dialog()!.querySelectorAll<HTMLButtonElement>(`[data-press="${press}"]`)][n];
const press = (e: HTMLElement) => act(() => e.click());
const toast = () => document.querySelector('.wl-toast__text')?.textContent ?? null;
function type(field: HTMLElement, value: string) {
  const proto = field.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement.prototype : window.HTMLInputElement.prototype;
  act(() => { Object.getOwnPropertyDescriptor(proto, 'value')!.set!.call(field, value); field.dispatchEvent(new window.Event('input', { bubbles: true })); });
}
async function asked(s: Snapshot, id: 'more.cancel' | 'more.end', options = {}) {
  const opened = await openLine(s, options);
  openMore(opened.page);
  pressThere(id);
  return opened;
}

/** The facts are read with a plain request, which the test's core leaves open; here it answers. */
const reads: { url: string; answer: (body: unknown, status?: number) => Promise<void> }[] = [];
const answersReads = () => {
  reads.length = 0;
  const was = globalThis.fetch;
  globalThis.fetch = ((url: string, init?: RequestInit) => (url.startsWith('/api/report')
    ? new Promise<Response>((ok) => { reads.push({ url, answer: async (body, status = 200) => { ok(Response.json(body, { status })); await tick(); } }); })
    : was(url, init))) as typeof fetch;
};
/** The report of the page: its button is in Settings. */
async function reportRead(name?: string, read: ReportFact[] | null = facts, s?: Snapshot) {
  const opened = await openLine(s ?? load('start-empty'));
  answersReads();
  opened.page.click(opened.page.all('.wl-nav-rail__place').find((e) => e.textContent === 'Settings')!);
  await tick();
  const opener = await reportPress(opened.page, name);
  opener.focus();
  opened.page.click(opener);
  await tick();
  if (read) await reads.at(-1)!.answer(read);
  return { ...opened, opener };
}
const fill = () => {
  type(dialog()!.querySelector('input')!, REPORTED.title);
  type(dialog()!.querySelector('textarea')!, REPORTED.text);
};

test('risk 1: one press never ends or drops a flight, and the press in the dialog is never the filled one', async () => {
  for (const [name, id, title, url] of [['vatsim-cruise', 'more.end', 'End this flight?', '/end-now'], ['starting-tools', 'more.cancel', 'Cancel this flight?', '/cancel']] as const) {
    const { page, sent, end } = await asked(load(name), id);
    assert.equal(dialog()!.querySelector('h2')!.textContent, title);
    assert.deepEqual(sent, [], 'nothing is sent yet');
    assert.ok(focused() === dialog()!.querySelector('h2'), 'the focus is on the question, on no answer');
    assert.ok(answer(id).classList.contains('wl-button--quiet'));
    assert.deepEqual([...dialog()!.querySelectorAll('.wl-button:not(.wl-button--quiet)')].map((e) => e.textContent), ['Keep the flight']);
    // An Enter meant for the page reaches no answer.
    key('Enter');
    assert.deepEqual(sent, []);
    press(answer(id));
    press(answer(id));
    assert.equal(sent.length, 1, 'once');
    assert.ok(sent[0].url.includes(load(name).flight!.id) && sent[0].url.endsWith(url), sent[0].url);
    await sent[0].answer({});
    assert.ok(!dialog());
    assert.ok(page.all('.wl-app-shell__top .wl-button:not(.wl-button--quiet)').every((e) => !/End|Cancel/.test(e.textContent!)), 'and never a filled one on the page');
    end();
  }
});

test('Escape, a press beside it and Keep the flight are the quiet answer', async () => {
  for (const away of [() => key('Escape'), () => press(document.querySelector('.wl-scrim')!), () => press(answer('more.keep'))]) {
    const { sent, end } = await asked(load('vatsim-cruise'), 'more.end');
    away();
    assert.ok(!dialog());
    assert.deepEqual(sent, []);
    assert.equal(focused().dataset.press, 'more.open', 'the focus goes back to More');
    end();
  }
});

test('the core refuses: its words stand in the dialog, which stays', async () => {
  const { sent, end } = await asked(load('vatsim-cruise'), 'more.end');
  press(answer('more.end'));
  await sent[0].answer({ error: { code: 'x', message: 'The flight could not be ended.' }, fix: 'Try again.' }, 409);
  assert.match(dialog()!.querySelector('[role="alert"]')!.textContent!, /could not be ended/);
  assert.equal(answer('more.end').disabled, false);
  end();
});

test('a refused cancel is told, also when the flight has left the blocks meanwhile', async () => {
  const no = [TOO_LATE, 409] as const;
  const s = load('starting-tools'), left = { ...s, flight: { ...s.flight!, canCancel: false } } as Snapshot;
  for (const first of ['answer', 'snapshot']) {
    const { page, sent, end } = await asked(s, 'more.cancel');
    press(answer('more.cancel'));
    if (first === 'snapshot') page.update(left);
    await sent[0].answer(...no);
    if (first === 'answer') page.update(left);
    assert.match(dialog()!.querySelector('[role="alert"]')!.textContent!, /This flight can't be cancelled: it has left the blocks/, first);
    assert.equal(answer('more.cancel'), undefined, 'the press that can only be refused is gone');
    assert.ok(focused() === dialog()!.querySelector('h2'), 'the focus is not lost with it');
    press(answer('more.keep'));
    assert.ok(!dialog());
    end();
  }
  // The flight itself is gone: the message has the words, whichever came first.
  for (const first of ['answer', 'snapshot']) {
    const { page, sent, end } = await asked(s, 'more.cancel');
    press(answer('more.cancel'));
    if (first === 'answer') await sent[0].answer(...no);
    page.update({ ...s, flight: null } as Snapshot);
    assert.ok(!dialog());
    if (first === 'snapshot') await sent[0].answer(...no);
    assert.match(toast()!, /This flight can't be cancelled/, first);
    end();
  }
  // Read in the dialog and closed there, they are not told again.
  const { page, sent, end } = await asked(s, 'more.cancel');
  press(answer('more.cancel'));
  await sent[0].answer(...no);
  press(answer('more.keep'));
  page.update({ ...s, flight: null } as Snapshot);
  assert.ok(!toast());
  end();
});

test('V1-R1: a cancel that is refused for good leads to the question about ending; another refusal can be tried again', async (t) => {
  const s = load('starting-tools'), id = s.flight!.id, { page, sent, end } = await asked(s, 'more.cancel');
  press(answer('more.cancel'));
  await sent[0].answer(TOO_LATE, 409);
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-dialog__actions .wl-button')].map((e) => e.textContent), ['End this flight', 'Keep the flight']);
  press(answer('more.end'));
  // It only asks: nothing is ended by that press, nor by the second tap of two.
  assert.equal(sent.length, 1);
  assert.equal(dialog()!.querySelector('h2')!.textContent, 'End this flight?');
  assert.ok(!dialog()!.querySelector('[role="alert"]'));
  act(() => { answer('more.end').dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true, detail: 2 })); });
  assert.equal(sent.length, 1);
  const now = performance.now();
  t.mock.method(performance, 'now', () => now + 600);
  press(answer('more.end'));
  assert.equal(sent.length, 2);
  assert.ok(sent[1].url.includes(id) && sent[1].url.endsWith('/end-now'));
  await sent[1].answer({});
  assert.ok(!dialog());
  // The refusal was read: it does not come back as a message once the flight is gone.
  page.update({ ...s, flight: null } as Snapshot);
  assert.ok(!toast());
  end();

  const busy = await asked(s, 'more.cancel');
  press(answer('more.cancel'));
  await busy.sent[0].answer({ error: { code: 'store-unavailable', message: "wayPoint can't save this. Nothing was changed." } }, 503);
  assert.equal(answer('more.cancel').disabled, false);
  assert.ok(!answer('more.end'));
  busy.end();

  // A flight that is over by now can't be ended either: only the way back is left.
  const over = await asked(s, 'more.cancel');
  press(answer('more.cancel'));
  await over.sent[0].answer(TOO_LATE, 409);
  over.page.update({ ...s, flight: { ...s.flight!, canCancel: false, status: 'completed' } } as Snapshot);
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-dialog__actions .wl-button')].map((e) => e.textContent), ['Keep the flight']);
  over.end();
});

test('risk 1: the second tap of two never gives the dangerous answer', async (t) => {
  const { sent, end } = await asked(load('starting-tools'), 'more.cancel');
  const tap = (detail: number) => act(() => { answer('more.cancel').dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true, detail })); });
  tap(1);
  tap(2);
  assert.deepEqual(sent, [], 'right after it opened');
  const now = performance.now();
  t.mock.method(performance, 'now', () => now + 600);
  tap(2);
  assert.deepEqual(sent, [], 'the second of two');
  tap(1);
  assert.equal(sent.length, 1);
  end();
});

test('what goes and what stays is said as today', async () => {
  const cancel = await asked(load('starting-tools'), 'more.cancel');
  assert.match(said(), /a booking, plan or filing already made elsewhere\. wayPoint cancels nothing in any other system\./);
  cancel.end();
  // The booking of this flight may exist: that it stays is said. Of an earlier flight's press, or once none is open, it is not.
  const stays = /wayPoint pressed Create Booking for this flight\. If vAMSYS booked it, the booking stays there: wayPoint never cancels one\./;
  for (const [view, says] of [['looked', true], ['refused', true], ['earlierLooked', false], ['locked', false], ['notPressed', false]] as const) {
    const pressed = await asked(dispatchViews[view]()[0], 'more.cancel');
    assert.equal(stays.test(said()), says, view);
    pressed.end();
  }
  const ends = await asked(load('vatsim-cruise'), 'more.end');
  assert.match(said(), /Kept: track, times and stages since \d\d:\d\dZ\./);
  assert.match(said(), /MSFS, vPilot and Pegasus\. wayPoint presses nothing there/);
  ends.end();
});

test('the question goes with its flight: over, or off the blocks, and it does not come back', async () => {
  const s = load('vatsim-cruise'), { page, end } = await asked(s, 'more.end');
  page.update({ ...s, flight: { ...s.flight!, status: 'completed' } } as Snapshot);
  assert.ok(!dialog());
  page.update(s);
  assert.ok(!dialog());
  end();
});

test('a lost core: the way out of the flight is not offered, and an open question can\'t be sent', async () => {
  const s = load('vatsim-cruise'), { page, end } = await asked(s, 'more.end');
  page.update(s, true);
  assert.equal(answer('more.end').disabled, true);
  press(answer('more.keep'));
  openMore(page);
  assert.ok(!document.querySelector('.wl-popover [data-press="more.end"]'));
  end();
});

test('risk 5: the lock takes the dialog and the report away, and only its card is there', async () => {
  const s = load('vatsim-cruise'), { page, end } = await asked(s, 'more.end');
  page.update(s, false, { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' });
  assert.ok(!dialog());
  assert.ok(!document.querySelector('.wl-popover, .wl-toast'));
  end();
});

test('risk 5: every dialog lies under the lock', () => {
  const tokens = readFileSync(new URL('../../../../../design-system/line/tokens.css', import.meta.url), 'utf8');
  const depth = (name: string) => Number(new RegExp(`--wl-layer-${name}:\\s*(\\d+)`).exec(tokens)![1]);
  assert.ok(['popover', 'sheet', 'dialog', 'toast'].every((name) => depth(name) < depth('lock')));
  assert.match(readFileSync(new URL('./Dialogs.tsx', import.meta.url), 'utf8'), /import \{ Dialog \}/);
  assert.doesNotMatch(readFileSync(new URL('../../../../../design-system/line/pages/around.css', import.meta.url), 'utf8'), /z-index/);
});

test('risk 2: what is typed, what wayPoint adds, and one link that opens GitHub; wayPoint sends nothing', async () => {
  const { sent, end } = await reportRead();
  assert.equal(dialog()!.querySelector('h2')!.textContent, 'Report a problem');
  assert.equal(answer('report.site').tagName, 'BUTTON', 'without a title there is no link');
  assert.equal(answer('report.site').disabled, true);
  fill();
  const link = answer('report.site') as unknown as HTMLAnchorElement;
  assert.equal(link.tagName, 'A');
  assert.match(link.href, /^https:\/\/github\.com\//);
  assert.equal(link.target, '_blank');
  assert.equal(link.rel, 'noreferrer');
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-dialog__actions .wl-button:not(.wl-button--quiet)')].map((e) => e.textContent), ['Open on GitHub'], 'one filled button');
  press(link);
  assert.ok((answer('report.site') as unknown) === link, 'the browser follows the same element');
  assert.equal(link.textContent, 'Open again');
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-dialog__actions .wl-button:not(.wl-button--quiet)')].map((e) => e.textContent), ['Done']);
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-dialog__actions > *')].map((e) => e.textContent), ['Open again', 'Done'], 'one press closes it');
  assert.equal(focused().textContent, 'Done');
  assert.deepEqual(sent, [], 'wayPoint files nothing');
  press(focused());
  assert.ok(!dialog());
  end();
});

test('risk 2: a fact that is taken out is in no link and in no copy, and can be put back', async () => {
  const { end } = await reportRead();
  fill();
  const removes = () => [...dialog()!.querySelectorAll<HTMLButtonElement>('[data-press="report.remove"]')], first = facts[0];
  assert.equal(removes().length, facts.length);
  const without = () => !decodeURIComponent((answer('report.site') as unknown as HTMLAnchorElement).href.replaceAll('+', ' ')).includes(first.text);
  assert.equal(without(), false);
  press(removes()[0]);
  assert.equal(without(), true);
  assert.ok(focused() === removes()[0], 'the focus goes to the one in its place');
  press(answer('report.copy'));
  await tick();
  assert.ok(!clipboard.text!.includes(first.text) && clipboard.text!.includes('The line stops'));
  assert.equal(toast(), 'Copied');
  press(removes().at(-1)!);
  assert.equal(removes().length, facts.length);
  end();
});

test('E11a.4: Escape, a press beside the report and Close close it and keep what was typed; Done drops it', async () => {
  const { page, opener, end } = await reportRead();
  fill();
  for (const away of [() => key('Escape'), () => press(document.querySelector('.wl-scrim')!), () => press(answer('report.close'))]) {
    away();
    assert.ok(!dialog());
    assert.ok(focused() === opener, 'the focus goes back');
    page.click(opener);
    await tick();
    assert.equal(dialog()!.querySelector('input')!.value, 'The line stops');
    assert.equal(dialog()!.querySelector('textarea')!.value, 'After take-off the line did not move.');
  }
  await reads.at(-1)!.answer(facts);
  // V1-R1: Close is gone once GitHub is open, and what was typed can still be kept.
  for (const away of [() => key('Escape'), () => press(document.querySelector('.wl-scrim')!)]) {
    press(answer('report.site'));
    away();
    assert.ok(!dialog());
    page.click(opener);
    await tick();
    assert.equal(dialog()!.querySelector('input')!.value, 'The line stops');
  }
  press(answer('report.site'));
  press(answer('report.close'));
  page.click(opener);
  assert.equal(dialog()!.querySelector('input')!.value, '');
  end();
});

test('the details can\'t be read, or come after the press: said, and never sent unseen', async () => {
  const failed = await reportRead(undefined, null);
  assert.match(said(), /Reading the details/);
  await reads.at(-1)!.answer({ error: 'x' }, 500);
  assert.match(said(), /wayPoint can't read its details now\. You can still report\./);
  failed.end();
  const late = await reportRead(undefined, null);
  fill();
  press(answer('report.site'));
  await reads.at(-1)!.answer(facts);
  assert.ok(!decodeURIComponent((answer('report.site') as unknown as HTMLAnchorElement).href.replaceAll('+', ' ')).includes(facts[0].text));
  late.end();
});

test('the clipboard refuses: the text stands there to be copied by hand', async () => {
  const { end } = await reportRead();
  fill();
  clipboard.refuse = true;
  press(answer('report.copy'));
  await tick();
  clipboard.refuse = false;
  const box = focused() as HTMLTextAreaElement;
  assert.equal(box.tagName, 'TEXTAREA');
  assert.ok(box.readOnly && box.value.includes('The line stops'));
  end();
});

test('markup in what wayPoint adds is only text', async () => {
  const { end } = await reportRead(undefined, [{ id: 'x', name: '<img src=x onerror=alert(1)>', text: '<b id="planted">x</b>' } as ReportFact]);
  assert.ok(!document.querySelector('.wl-dialog img, #planted'));
  assert.match(said(), /<img src=x/);
  end();
});

test('a countdown that runs has its button in the dialog, as the page behind is out of reach', async () => {
  const s = load('closing-countdown'), { end } = await reportRead(undefined, facts, s);
  const buttons = [...dialog()!.querySelectorAll<HTMLButtonElement>('.wl-page-around__counting .wl-button')];
  assert.equal(buttons.length, 1);
  assert.equal(buttons[0].dataset.press, 'close.keep');
  end();
});

test('one message at a time; it goes by itself, not while a finger is on it', async (t) => {
  const { end } = await reportRead();
  fill();
  t.mock.timers.enable({ apis: ['setTimeout'] });
  press(answer('report.copy'));
  await act(async () => { await Promise.resolve(); await Promise.resolve(); });
  assert.equal(toast(), 'Copied');
  act(() => { t.mock.timers.tick(3900); });
  assert.equal(toast(), 'Copied');
  act(() => { t.mock.timers.tick(200); });
  assert.equal(toast(), null);
  t.mock.timers.reset();
  end();
});

test('on the PC and on a phone no press asks first', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'), { lock: { here: 'device' } });
  openMore(page);
  const charts = document.querySelector<HTMLAnchorElement>('[data-press="more.charts"]')!;
  assert.equal(charts.tagName, 'A');
  press(charts);
  await tick();
  assert.ok(!dialog());
  end();
});

test('the scenes of the gallery are what the page draws', async () => {
  const now: Record<string, Shown> = {};
  const view = (name: string) => { now[name] = shownNow(); };
  for (const [name, { told, pinSet = false, then = [], refusal }] of Object.entries(moreViews)) {
    const { page, sent, end } = await openLine(told(), { lock: { pinSet } });
    openMore(page);
    then.forEach(pressThere);
    if (refusal) await sent[0].answer(refusal, 409);
    view(name);
    end();
  }
  const open = await reportRead(); fill(); view('report');
  press(answer('report.site')); view('opened');
  press(answer('report.copy')); await tick(); press(answer('report.close')); view('toast'); open.end();
  hold('around', now);
  // V1b.3: in every dialog each press stands once, one at most is filled, and none can't be pressed.
  for (const [name, { kind, answers = [] }] of Object.entries(now)) {
    if (kind !== 'dialog') continue;
    assert.equal(new Set(answers.map((a) => a.press)).size, answers.length, `${name}: a press stands there twice`);
    assert.ok(answers.filter((a) => a.main).length <= 1, name);
    assert.deepEqual(answers.filter((a) => a.disabled), [], `${name}: a dead press`);
  }
  assert.equal(media.phone, false);
});
