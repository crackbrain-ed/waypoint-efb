// The apps on the page: one press starts what is missing and goes out once, the way on names what is lost, and the list is one press away.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { openLine, openMore, pressThere, tick } from '../../testing/aroundViews.ts';
import { close, document, media } from '../../testing/dom.ts';
import { startingViews } from '../../testing/startingViews.ts';

after(close);
afterEach(() => { media.phone = false; });
const view = (name: keyof typeof startingViews) => startingViews[name]() as [Snapshot, boolean];
const all = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)];
const words = () => document.querySelector('.wl-app-shell')!.textContent!;

test('risk 2: "Start it again" goes to the core once, and a second press while it is on its way sends nothing', async () => {
  const [s] = view('failed'), { page, sent, end } = await openLine(s), button = page.button('Start it again');
  page.click(button);
  await tick();
  assert.equal(sent.length, 1);
  assert.equal(sent[0].url, `/api/flights/${s.flight!.id}/starting/rest`);
  for (const b of all('[data-press="dis.startRest"]')) page.click(b);
  await tick();
  assert.equal(sent.length, 1);
  // The core's answer: the run goes on, and nothing is left to press.
  const next = structuredClone(s), run = next.flight!.starting!;
  Object.assign(run, { live: true, missing: [] });
  Object.assign(run.tools.find((t) => t.id === 'pegasus')!, { state: 'starting', why: null });
  next.flight!.asks = [];
  await sent[0].answer(next);
  page.update(next);
  await tick();
  assert.equal(all('[data-press="dis.startRest"], [data-press="dis.skip"]').length, 0);
  assert.match(words(), /Pegasus is starting\./);
  end();
});

test('risk 1: what is lost without the app stands on the page before the press, on the PC and on a phone', async () => {
  for (const phone of [false, true]) for (const [name, says] of [['failed', 'Without Pegasus, no report will be sent.'], ['admin', "Without vPilot, wayPoint can't connect you to VATSIM."]] as const) {
    media.phone = phone;
    const { sent, end } = await openLine(view(name)[0]);
    assert.ok(words().includes(says), `${name} ${phone}`);
    assert.equal(sent.length, 0);
    end();
  }
});

test('the skipped plan: one press lets the apps start, on today\'s route', async () => {
  const [s] = view('held'), { page, sent, end } = await openLine(s);
  page.click(page.button('Start the apps anyway'));
  await tick();
  assert.deepEqual(sent.map((x) => x.url), [`/api/flights/${s.flight!.id}/starting/anyway`]);
  end();
});

test('risk 3: a name with markup is text everywhere: the sentence, the steps, the list and the signs', async () => {
  const name = '<img src=x onerror=alert(1)>';
  for (const which of ['start', 'asked'] as const) {
    const [s] = view(which);
    s.flight!.starting!.tools.find((t) => t.id === 'vpilot')!.name = name;
    const { page, end } = await openLine(s);
    openMore(page);
    pressThere('more.apps');
    await tick();
    assert.ok(document.body.textContent!.includes(name), which);
    assert.equal(all('img[src="x"], [onerror]').length, 0, which);
    end();
  }
});

test('every app is one press away, in the list behind the count and in More, with its sign and its state', async () => {
  const [s] = view('failed'), { page, sent, end } = await openLine(s);
  openMore(page);
  pressThere('more.apps');
  await tick();
  const rows = all('[data-v^="dis.apps"]').map((r) => r.parentElement!.textContent!);
  for (const text of ['Active Sky', 'MSFS 2024', 'vPilot', 'Pegasus', 'GSX', 'Any2GSX']) assert.ok(rows.some((r) => r.includes(text)), text);
  assert.ok(rows.some((r) => /Pegasus.*Didn't start: it was not seen running/.test(r)));
  assert.equal(sent.length, 0);
  end();
});

test('the signs stand under Launch while something else is asked, and never beside the small steps', async () => {
  for (const [name, signs] of [['asked', 1], ['start', 0], ['failed', 0]] as const) {
    const { end } = await openLine(view(name)[0]);
    assert.equal(all('.wl-app-strip').length, signs, name);
    // What is asked over the line is not said again under it.
    assert.equal(all('.wl-steps-under').length > 0, name !== 'asked', name);
    end();
  }
});

test('on a phone several apps with a press by name have no rows, on the PC they do, and only the report, which is in Settings too, is left out', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { end } = await openLine(view('many')[0]), steps = document.querySelector('.wl-steps-under')?.textContent ?? '';
    assert.equal(/vPilot, closed/.test(steps), !phone);
    if (phone) for (const name of ['MSFS 2024', 'vPilot', 'Pegasus']) assert.ok(all('.wl-sentence').some((x) => x.textContent!.includes(name)), name);
    assert.equal(all('.wl-app-shell__stage [data-press="more.bring"]').length, 3);
    end();
    const failed = await openLine(view('failed')[0]);
    assert.equal(all('.wl-app-shell__stage [data-press="report.open"]').length, phone ? 0 : 1);
    failed.end();
  }
});

test('"Start it again" stands once, over the line, and what is left out of the steps is counted as more', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const one = await openLine(view('failed')[0]);
    assert.equal(all('[data-press="dis.startRest"]').length, 1);
    assert.equal(all('.wl-steps-under button:not([data-press="steps.all"])').length, 0);
    one.end();
    const { end } = await openLine(view('twelveRest')[0]);
    const rows = document.querySelectorAll('.wl-steps-under__step');
    assert.deepEqual([rows.length, document.querySelector('.wl-steps-under__count')!.textContent], phone ? [1, '13 more'] : [5, '9 more']);
    assert.match(document.querySelector('.wl-steps-under')!.textContent!, /Pegasus, did not start/);
    end();
  }
});

const rowsOf = () => all('.wl-steps-under li').map((x) => x.textContent!);
test('on a phone the app that is asked about has its row while the rest is counted, in three rows at most, and the count opens them all', async () => {
  media.phone = true;
  for (const [name, says] of [['failed', ['Pegasus, did not start', '5 more']], ['unknown', ['vPilot, not known', '5 more']], ['closed', ['MSFS 2024, closed', 'REX Atmos Core, not started', '3 more']], ['notReady', ['MSFS 2024, not ready yet', 'REX Atmos Core, not started', '3 more']], ['held', ['Active Sky', 'MSFS 2024', '2 more']]] as const) {
    const [s] = view(name), { page, end } = await openLine(s), rows = rowsOf();
    assert.deepEqual(rows.map((r, i) => r.startsWith(says[i])), says.map(() => true), `${name}: ${rows.join(' | ')}`);
    const last = name === 'closed' || name === 'notReady' ? 'BeyondATC' : 'Any2GSX', opened = () => all('.wl-popover, .wl-bottom-sheet').some((x) => x.textContent!.includes(last));
    assert.equal(opened(), false);
    page.click(all('[data-press="steps.all"]')[0]);
    await tick();
    assert.ok(opened(), name);
    end();
  }
  const { end } = await openLine(view('start')[0]);
  assert.equal(all('.wl-steps-under__step').length, 6, 'nothing is asked');
  end();
});

test('the client is left out under Connect only while its row is drawn', async () => {
  for (const [name, phone, there] of [['start', false, false], ['failed', false, false], ['failed', true, true], ['unknown', true, false]] as const) {
    media.phone = phone;
    const [s] = view(name), { end } = await openLine(s), said = [...all('.wl-line-node'), ...all('.wl-line__said li'), ...all('.wl-line__press')].map((x) => x.getAttribute('aria-label') ?? x.textContent!).filter((t) => t.startsWith('Connect')).join();
    assert.equal(/vPilot/.test(said), there, `${name} ${phone}: ${said}`);
    end();
  }
});

test('without the PC a row that failed says when it was read, drawn and aloud', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { end } = await openLine(view('failed')[0], { lost: true }), row = all('.wl-steps-under__step').find((x) => x.textContent!.startsWith('Pegasus'))!;
    assert.match(row.textContent!, /^Pegasus, did not start, last read \d\d:\d\dZ/);
    assert.equal(row.querySelector('.wl-said'), null);
    assert.match(document.querySelector('.wl-steps-under__whole [role="status"]')!.textContent!, /last read \d\d:\d\dZ$/);
    end();
  }
});
