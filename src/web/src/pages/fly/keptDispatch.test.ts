// "Stop Dispatch" while Dispatch runs, and the press at the airline under the values to copy.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { load, openLine, openMore, pressThere, tick } from '../../testing/aroundViews.ts';
import { dispatchViews } from '../../testing/dispatchViews.ts';
import { stageModel } from '../../stage/model.ts';
import { activities } from '../../wire/activities.ts';
import type { Snapshot } from '../../state.ts';
import { answers } from '../../testing/wire.ts';
import { clipboard, close, document, media } from '../../testing/dom.ts';

after(close);
afterEach(() => { media.phone = false; });
const stop = () => [...document.querySelectorAll<HTMLButtonElement>('.wl-app-shell__stage [data-press="more.cancel"], .wl-app-shell__stage [data-press="more.end"]')];
const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
const words = () => dialog()!.textContent;

test('F14: "Stop Dispatch" stands beside the running step, asks what More asks, and sends nothing before the answer', async () => {
  for (const name of ['book', 'fill', 'failed', 'asks', 'three'] as const) for (const phone of [false, true]) {
    media.phone = phone;
    const { page, sent, end } = await openLine(dispatchViews[name]()[0]), all = stop();
    assert.deepEqual(all.map((b) => [b.textContent, b.classList.contains('wl-button--link')]), [['Stop Dispatch', true]], `${name}, ${phone}`);
    page.click(all[0]);
    const here = words();
    assert.match(here, /Cancel this flight\?.*wayPoint cancels nothing in any other system/);
    assert.equal(sent.length, 0);
    page.click(dialog()!.querySelector('[data-press="more.keep"]')!);
    await tick();
    assert.ok(!dialog());
    assert.equal(sent.length, 0);
    openMore(page);
    pressThere('more.cancel');
    await tick();
    assert.equal(words(), here, 'the question of More');
    end();
  }
});

test('"Stop for tonight" at the gate is one press at the step and in More: no question before it', async () => {
  for (const from of ['step', 'more'] as const) {
    const s = dispatchViews.book()[0];
    s.flight!.atGate = 'stands';
    const { page, sent, end } = await openLine(s);
    assert.equal(stop().length, 0);
    if (from === 'step') page.click(document.querySelector('.wl-app-shell__stage [data-press="more.tonight"]')!);
    else { openMore(page); pressThere('more.tonight'); }
    await tick();
    assert.deepEqual([sent.map((x) => x.url), dialog()], [[`/api/flights/${s.flight!.id}/tonight`], null], from);
    end();
  }
});

test('F14: it is the last way out of what is asked, and with several questions it stands under them in a row of its own', async () => {
  /** What stands before it with the same sentence; null in a row of its own. */
  const before = () => { const outs = stop()[0].closest('.wl-step-note__outs'); return outs && [...outs.querySelectorAll('button')].slice(0, -1).map((b) => b.textContent!.trim()); };
  for (const [phone, low] of [[false, false], [true, false], [true, true]]) for (const name of ['failed', 'notPressed', 'fill', 'three', 'count', 'failedTalks'] as const) {
    Object.assign(media, { phone, low });
    const { end } = await openLine(dispatchViews[name]()[0]), // A countdown beside the one question moves none of its presses.
      several = document.querySelectorAll('.wl-app-shell__ask').length > 1 && name !== 'count', of = `${name}, ${phone}, ${low}`;
    assert.equal(stop().length, 1, of);
    // A low phone has no room for a row more.
    assert.equal(before() === null, several && !low, of);
    if (before()) assert.equal(stop()[0].closest('.wl-step-note__outs')!.textContent!.endsWith('Stop Dispatch'), true, of);
    if (name === 'fill') assert.deepEqual(before(), ['Skip filing'], of);
    if (several && !low) assert.ok(stop()[0].closest('.wl-app-shell__side'), of);
    end();
  }
  Object.assign(media, { phone: false, low: false });
});

test('F3: on a phone with little room the line that says only how it ends stands in the list of its stop, and else under the sentence', async () => {
  for (const [name, stop] of [['talks', 'connect'], ['alreadyConnected', 'connect']] as const) for (const phone of [false, true]) {
    media.phone = phone;
    const s = dispatchViews[name]()[0], { end } = await openLine(s);
    assert.equal(/wayPoint will see it\./.test(document.querySelector('.wl-app-shell__said')!.textContent!), !phone, `${name}, ${phone}`);
    const m = stageModel(s, { lost: false, acts: activities });
    assert.ok(m.built && m.stops[stop].rows.some((r) => r.label === 'How it ends' && r.text === 'wayPoint will see it.'), name);
    end();
  }
  media.phone = true;
  const { end } = await openLine(dispatchViews.failed()[0]);
  assert.match(document.querySelector('.wl-app-shell__said')!.textContent!, /wayPoint will see it\./, 'with room it stays');
  end();
});

test('risk 3: pressed twice, the flight is stopped once, by the route of today', async () => {
  const s = dispatchViews.book()[0], { page, sent, end } = await openLine(s);
  page.click(stop()[0]);
  page.click(stop()[0]);
  assert.equal(document.querySelectorAll('.wl-dialog').length, 1);
  const go = dialog()!.querySelector<HTMLButtonElement>('[data-press="more.cancel"]')!;
  page.click(go);
  page.click(go);
  await tick();
  assert.deepEqual(sent.map(({ url }) => url), [`/api/flights/${s.flight!.id}/cancel`]);
  end();
});

test('"I\'ve booked it" and "Use this plan" stand in the open, send one request of their own when pressed twice, and open nothing', async () => {
  for (const [name, press, url, body] of [['bookYours', 'dis.read', 'plan/read', undefined], ['planOffered', 'dis.usePlan', 'plan/use', { requestId: 'example-2' }]] as const) for (const phone of [false, true]) {
    media.phone = phone;
    const s = dispatchViews[name]()[0], { page, sent, end } = await openLine(s), b = document.querySelector<HTMLButtonElement>(`[data-press="${press}"]`)!, filled = [...document.querySelectorAll<HTMLElement>('.wl-app-shell__side button:not(.wl-button--link)')].map((x) => x.dataset.press);
    assert.deepEqual(filled, [name === 'bookYours' ? 'dis.open' : press], name);
    if (name === 'bookYours') assert.equal(document.querySelector<HTMLElement>('.wl-step-note__outs button')!.dataset.press, press, 'the first of the links');
    page.click(b);
    page.click(b);
    await tick();
    assert.deepEqual(sent.map((x) => x.url), [`/api/flights/${s.flight!.id}/${url}`], name);
    if (body) assert.deepEqual(sent[0].body, body);
    end();
  }
});

test('risk 4: a tablet has it as it has More\'s, one that is locked or has lost the core has none, and neither has a flight at the stand', async () => {
  const tablet = await openLine(dispatchViews.book()[0], { lock: { here: 'tablet' } });
  assert.equal(stop().length, 1);
  openMore(tablet.page);
  assert.equal(document.querySelectorAll(':is(.wl-popover, .wl-bottom-sheet) [data-press="more.cancel"]').length, 1, 'the same rule as in More');
  tablet.end();
  const lost = await openLine(dispatchViews.book()[0], { lost: true });
  assert.equal(stop().length, 0);
  lost.end();
  for (const name of ['plan-loading', 'vatsim-cruise'] as const) {
    const { end } = await openLine(load(name));
    assert.equal(stop().length, 0, name);
    end();
  }
});

test('F4: "Then press Create Booking" stands under the values, and nothing copies it', async () => {
  const { page, end } = await openLine(dispatchViews.asks()[0]);
  page.click(document.querySelector('[data-press="dis.values"]')!);
  const open = document.querySelector('.wl-popover')!;
  assert.match(open.textContent!, /Then press Create Booking$/);
  assert.ok(![...open.querySelectorAll('[role="menuitem"]')].some((b) => /Create Booking/.test(b.textContent!)));
  clipboard.text = null;
  end();
});

test('F3: in every stage, what a phone leaves out of the sentence stands in the list of a stop on its line', async () => {
  media.phone = true;
  let left = 0, kept = 0, taxi = 0;
  const calls = (s: Snapshot) => { s.flight!.messages = [{ n: 1, kind: 'radio', from: 'XEXA_TWR', frequency: '120.500', at: s.now, text: 'XAMPLE1, contact me please.' }]; return s; };
  const all: [string, Snapshot][] = [...Object.entries(dispatchViews).map(([name, make]): [string, Snapshot] => [name, make()[0]]), ...answers().live.map(([name, s]): [string, Snapshot] => [name, s as Snapshot]), ['vatsim-taxi-out-connect', load('vatsim-taxi-out-connect')]];
  for (const [name, told] of all.flatMap(([name, s]): [string, Snapshot][] => [[name, s], ...(s.flight?.asks?.some((a) => a.state === 'current') ? [[`${name}, called`, calls(structuredClone(s))] as [string, Snapshot]] : [])])) {
    const m = stageModel(told, { lost: false, acts: activities });
    const said = m.built ? [m.sentence, ...(m.step?.questions ?? []).map((q) => q.sentence)].filter((x) => x?.second === 'wayPoint will see it.') : [];
    if (!m.built || !said.length) continue;
    const { end } = await openLine(told), drawn = /wayPoint will see it\./.test(document.querySelector('.wl-app-shell__said')!.textContent!);
    if (drawn) kept++;
    else { left++; assert.ok(m.line.nodes.some((n) => m.stops[n.id]?.rows.some((r) => r.label === 'How it ends' && r.text === 'wayPoint will see it.')), name); }
    // On its way to the runway the line has no stop to connect at.
    if (/taxi-out-connect/.test(name)) { taxi++; assert.ok(drawn, name); }
    end();
  }
  assert.ok(left > 3 && kept > 3 && taxi > 0, `${left} ${kept} ${taxi}`);
});
