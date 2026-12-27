// The last 20 flights in the page (H2): chosen by keys, by the mouse and by a finger, opened, and the way to the approaches.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, window, type Page } from '../../testing/dom.ts';
import { last20Views } from '../../testing/last20Views.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load, loadDebrief, loadInsights } from '../../testing/snapshots.ts';

const own = Object.getOwnPropertyDescriptor(window.HTMLElement.prototype, 'clientWidth')!;
const wide = (width: number) => Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', { configurable: true, get: () => width });
after(close);
afterEach(() => { window.history.replaceState(null, '', '/'); Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', own); });
const open = (view: ReturnType<typeof last20Views.full>, options = {}) => openLogbook({ told: load('vatsim-cruise'), insights: view, history: historyAt() }, 'Insights', { debrief: async () => loadDebrief('example'), ...options });
const chart = (page: Page) => page.find('[data-press="ins.20.pick"]'), said = (page: Page) => page.find('[data-v="ins.20.said"] [role="status"]').textContent;
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
const rows = (page: Page) => page.all('[data-v="ins.20"] tbody tr').map((r) => [...r.children].map((c) => c.textContent));

test('risk 3: the newest is chosen, left, right, Home and End move, the sentence is live, and the table holds all 20', async () => {
  const { page, end } = await open(last20Views.full());
  assert.equal(page.text('#last-20'), 'Your last 20 flights');
  assert.equal(chart(page).tabIndex, 0);
  const steps = [said(page), ...['ArrowLeft', 'ArrowLeft', 'ArrowRight', 'Home', 'ArrowLeft', 'End'].map((k) => { key(chart(page), k); return said(page); })].map((s) => s!.split(':')[0]);
  assert.deepEqual(steps, ['10 Jan', '2 Jan', '27 Dec 2025', '2 Jan', '18 Oct 2025', '18 Oct 2025', '10 Jan']);
  const table = rows(page);
  assert.equal(table.length, 20);
  assert.deepEqual(table.at(-1), ['10 Jan', '1.24 G', '150 ft/min', 'stable', 'stable', '92']);
  assert.deepEqual(table[11], ['6 Dec 2025', 'Not recorded', 'Not recorded', 'stable', 'stable', 'No score']);
  end();
});

test('risk 1: for every flight the sentence, the figure over the chart, the bold score and the row of the table agree', async () => {
  const { page, end } = await open(last20Views['not recorded']());
  key(chart(page), 'Home');
  for (const [i, [day, byG, rate, high, low, score]] of rows(page).entries()) {
    const text = said(page)!, figure = byG === 'Not recorded' ? rate : byG, bold = page.all('[data-v="ins.20"] svg .wl-chart__word--strong').map((t) => t.textContent);
    assert.ok(text.startsWith(`${day}: ${figure === 'Not recorded' ? 'landing not recorded' : figure}`), text);
    assert.deepEqual(bold, [...(score === 'No score' ? [] : [score]), figure]);
    assert.ok(text.endsWith(score === 'No score' ? 'no score.' : `score ${score}.`), text);
    assert.equal(/gates not recorded/.test(text), high === 'not recorded' && low === 'not recorded');
    assert.equal(page.find('[data-v="ins.20"] .wl-trend-line__chosen') !== null && chart(page).getAttribute('aria-valuenow'), `${i + 1}`);
    key(chart(page), 'ArrowRight');
  }
  end();
});

test('E5: the ways to the page of the approaches stand while an approach was recorded, also without an answer', async () => {
  for (const recorded of [true, false]) {
    const view = last20Views.full(), one = view.answers.answers.find((a) => a.id === 'stable')!;
    Object.assign(one, { state: 'cantTell', reason: 'notRecorded' });
    if (!recorded) for (const r of view.logbook) Object.assign(r, { stable1000: null, stable500: null, rate: null, g: null });
    const { page, go, end } = await open(view);
    assert.equal(page.all('[data-press="ins.20.depth"]').length, recorded ? 1 : 0);
    await go('You');
    assert.equal(page.all('[data-press="you.answer"]').filter((e) => e.textContent!.startsWith('All approaches')).length, recorded ? 1 : 0);
    end();
  }
});

test('risk 2: a gate that was not recorded has a sign and a word of its own', async () => {
  const { page, end } = await open(last20Views['not recorded']()), last = (n: number) => page.all('[data-v="ins.20"] svg.wl-chart .wl-chart__dot:not([data-chosen])').map((d) => d.getAttribute('data-sign')).slice(-20)[n];
  // The lower row of gates is drawn last.
  assert.deepEqual([last(19), last(18), last(17)], ['none', 'in', 'out']);
  assert.deepEqual(rows(page).slice(-3).map((r) => r[4]), ['not yet stable', 'stable', 'not recorded']);
  assert.deepEqual(page.all('[data-v="ins.20"] .wl-chart__sign').map((s) => s.textContent), ['soft, good or in your band, stable', 'firm, hard or not in it, not yet stable', 'not recorded']);
  end();
});

test('H2.2: ten flights and their heading where the chart is narrow, and a flight that is no longer shown gives way to the newest', async () => {
  wide(390);
  const { page, end } = await open(last20Views.full());
  assert.equal(page.text('#last-20'), 'Your last 10 flights');
  assert.equal(rows(page).length, 10);
  key(chart(page), 'Home');
  assert.match(said(page)!, /^29 Nov 2025: /);
  end();
  wide(560);
  const { page: pc, end: close20 } = await open(last20Views.full());
  key(chart(pc), 'Home');
  assert.deepEqual([pc.text('#last-20'), said(pc)!.split(':')[0]], ['Your last 20 flights', '18 Oct 2025']);
  wide(400);
  act(() => { window.dispatchEvent(new window.Event('resize')); });
  assert.deepEqual([pc.text('#last-20'), said(pc)!.split(':')[0]], ['Your last 10 flights', '10 Jan']);
  close20();
});

test('the heading has as many flights as are shown', async () => {
  for (const [flights, says] of [[7, 'Your last 7 flights'], [1, 'Your last flight']] as const) for (const width of [560, 390]) {
    wide(width);
    const view = last20Views.full();
    view.logbook = view.logbook.slice(0, flights);
    const { page, end } = await open(view);
    assert.equal(page.text('#last-20'), says);
    end();
  }
});

test('H2.4: Enter opens the debrief of the chosen flight', async () => {
  const { page, end } = await open(last20Views.full());
  key(chart(page), 'ArrowLeft');
  key(chart(page), 'Enter');
  await settle();
  assert.deepEqual(page.asked, ['f1']);
  end();
});

test('H2.3 and H2.4: a finger chooses with its first tap and opens with the second, and a mouse opens what it shows', async () => {
  wide(700);
  const { page, end } = await open(last20Views.full()), place = chart(page);
  place.getBoundingClientRect = () => ({ left: 0, top: 0, width: 700, height: 290, right: 700, bottom: 290, x: 0, y: 0, toJSON: () => ({}) });
  const send = (type: string, x: number, pointerType: string) => act(() => { const e = new window.MouseEvent(type, { bubbles: true, clientX: x, clientY: 40 }); Object.defineProperty(e, 'pointerType', { value: pointerType }); place.dispatchEvent(e); });
  const press = (x: number, by: string) => { send('pointerdown', x, by); send('click', x, by); };
  press(300, 'touch');
  await settle();
  const day = said(page);
  assert.doesNotMatch(day!, /^10 Jan/);
  assert.deepEqual(page.asked, []);
  send('pointermove', 690, 'mouse');
  assert.match(said(page)!, /^10 Jan/);
  press(300, 'touch');
  assert.deepEqual([said(page), page.asked], [day, []]);
  press(300, 'touch');
  await settle();
  assert.equal(page.asked.length, 1);
  end();
});

test('H2.5: "Approach in depth" opens the approaches, and Insights stays marked', async () => {
  const { page, end } = await open(last20Views.full(), { approaches: () => new Promise(() => {}) });
  page.click(page.button('Approach in depth'));
  await settle();
  assert.match(window.location.search, /tab=/);
  assert.equal(page.find('[role="tab"][aria-selected="true"]').textContent, 'Insights');
  assert.equal(page.all('#last-20').length, 0);
  end();
});

test('H2.6: one landing has no chart: the sentence about the words and the flight itself; and none without a flight of its own', async () => {
  const { page, end } = await open(last20Views.one());
  assert.equal(page.all('[data-v="ins.20"] svg, [data-press="ins.20.pick"]').length, 0);
  assert.match(page.find('[aria-labelledby="last-20"]').textContent!, /Softer is not better\.10 Jan: 1\.24 G, good/);
  end();
  for (const name of ['none', 'imported'] as const) {
    const { page: other, end: done } = await open(loadInsights(name));
    assert.equal(other.all('#last-20, [data-v="ins.20"]').length, 0, name);
    done();
  }
});

test('what comes from a flight is drawn as typed, and a figure without measure stays in the chart', async () => {
  const view = last20Views.full();
  Object.assign(view.logbook[2], { aircraft: '<b>X</b>', g: 6, word: 'hard', rate: 1e9 });
  const { page, end } = await open(view);
  assert.equal(page.all('[data-v="ins.20"] b').length, 0);
  for (const dot of page.all('[data-v="ins.20"] svg.wl-chart .wl-chart__dot')) assert.ok(Number(dot.getAttribute('cy')) >= 0 && Number(dot.getAttribute('cy')) <= 290);
  end();
});
