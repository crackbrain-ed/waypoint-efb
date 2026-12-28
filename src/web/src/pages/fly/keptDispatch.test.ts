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

test('F14: on a phone it shares the row of a link, never that of a button, and with several questions it stands under them in a row of its own', async () => {
  media.phone = true;
  const beside = () => { const row = stop()[0].closest('.wl-app-shell__pair, .wl-app-shell__presses'); return row && [...row.querySelectorAll('button')].map((b) => b.textContent); };
  for (const [name, stands] of [['failed', null], ['notPressed', null], ['fill', ['Skip filing', 'Stop Dispatch']], ['three', null], ['count', null], ['failedTalks', null]] as const) {
    const { end } = await openLine(dispatchViews[name]()[0]);
    assert.equal(stop().length, 1, name);
    assert.deepEqual(beside(), stands, name);
    end();
  }
  // A low phone has no room for that row: it stands at the other end of the row with one press alone.
  media.low = true;
  for (const [name, stands] of [['three', ['Leave it to me', 'Stop Dispatch']], ['failedTalks', ['Clear', 'Stop Dispatch']], ['failed', null], ['fill', ['Skip filing', 'Stop Dispatch']]] as const) {
    const { end } = await openLine(dispatchViews[name]()[0]), row = stop()[0].closest('.wl-app-shell__presses');
    assert.equal(stop().length, 1, name);
    assert.deepEqual(beside(), stands, name);
    if (row) assert.equal(row.getAttribute('data-apart'), 'true', name);
    end();
  }
  media.low = false;
  const held = await openLine(load('starting-held-skipped'));
  assert.match(document.querySelector('.wl-app-shell__side')!.textContent!, /Start the apps anywayStop Dispatch$/);
  assert.equal(beside(), null, 'the only button keeps its row');
  held.end();
  media.phone = false;
  const { end } = await openLine(dispatchViews.three()[0]);
  assert.ok(stop()[0].closest('.wl-app-shell__side'), 'on a PC beside the questions');
  end();
});

test('F3: on a phone with little room the line that says only how it ends stands in the list of its stop, and else under the sentence', async () => {
  for (const [name, stop] of [['talks', 'connect'], ['failedTalks', 'file'], ['alreadyConnected', 'connect']] as const) for (const phone of [false, true]) {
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
    const s = dispatchViews[name]()[0], { page, sent, end } = await openLine(s), row = document.querySelector('.wl-app-shell__side')!, b = row.querySelector<HTMLButtonElement>(`[data-press="${press}"]`)!;
    assert.deepEqual([...row.querySelectorAll('button:not(.wl-button--link)')].map((x) => (x as HTMLElement).dataset.press).filter((id) => id !== 'dis.values' && id !== 'dis.ways'), name === 'bookYours' ? ['dis.open', press] : [press, 'dis.read'], name);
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
