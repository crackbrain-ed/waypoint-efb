import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { load, loadInsights } from './testing/snapshots.ts';
import { CoreError } from './answer.ts';
import type { HistoryPreview, HistoryState, Insights } from './state.ts';

after(close);

const settle = () => act(async () => {});
const state = (more: Partial<HistoryState> = {}): HistoryState =>
  ({ hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null, kept: null, added: null, ...more });
const preview = (more: Partial<HistoryPreview> = {}): HistoryPreview => ({
  stamp: 'P1', readAt: '2026-01-10T09:00:00+00:00', sessions: 87, new: 87, onlineMinutes: 12720, first: '2024-02-03T10:00:00+00:00',
  last: '2026-01-09T21:00:00+00:00', withRoute: 50, gainRoute: 0, pilotHours: 230.4, filingsTold: true, controllers: 0,
  unfinished: 0, unreadable: 0, rows: 87, total: 87, incomplete: null, ...more,
});

/** Insights home with the history answering `first`, the view `view`. */
async function open(options: Options = {}, view: Insights = loadInsights('full')) {
  const page = render(load('start-recent'), { insights: async () => structuredClone(view), history: async () => state(), ...options });
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent!.trim() === 'Logbook')!);
  await settle();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Insights')!);
  await settle();
  return page;
}
const seed = (page: Page) => page.text('.wp-seed');
const press = async (page: Page, name: string) => {
  page.click(page.button(name));
  await settle();
};

test('without an ID the card says so and leads to Settings, Plugins', async () => {
  const page = await open({ history: async () => state({ hasId: false }), setup: () => new Promise(() => {}) as never });
  assert.match(seed(page), /It needs your VATSIM ID\./);
  assert.ok(!page.all('button').some((b) => b.textContent === 'See what VATSIM has'));
  page.click(page.button('Settings'));
  await settle();
  assert.equal(page.text('main h1'), 'Settings');
  assert.equal(page.text('.wp-settings__title'), 'Plugins');
  page.unmount();
});

test('a read shows its progress, can be stopped, and a second press is ignored while one has no answer', async () => {
  let answer: (s: HistoryState) => void = () => {};
  const page = await open({
    readHistory: () => new Promise((done) => { answer = done; }),
    dropHistory: async () => state(),
    history: async () => state(),
  });
  assert.match(seed(page), /Nothing is kept until you bring it in\./);
  page.click(page.button('See what VATSIM has'));
  page.click(page.button('See what VATSIM has'));
  assert.deepEqual(page.historyPresses, ['read']);
  await act(async () => answer(state({ state: 'reading', read: 300, total: 900 })));
  // The count stands beside the sign: the status says its sentence once, not every count.
  assert.equal(page.text('.wp-seed [role="status"]'), 'Reading your VATSIM history…');
  assert.equal(page.text('.wp-seed div.wp-reading'), 'Reading your VATSIM history…300 of 900 sessions');
  await press(page, 'Stop');
  assert.deepEqual(page.historyPresses, ['read', 'drop']);
  page.button('See what VATSIM has');
  page.unmount();
});

test('a read is asked about each second while it runs, a failed look is told, and leaving stops the looking', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const answers: (() => Promise<HistoryState>)[] = [
    async () => state({ state: 'reading', read: 100, total: null }),
    async () => { throw new CoreError("wayPoint isn't answering"); },
    async () => state({ state: 'reading', read: 200, total: 900 }),
    async () => state({ state: 'preview', preview: preview() }),
  ];
  let looks = 0;
  const page = await open({ history: () => answers[looks++]() });
  assert.match(seed(page), /Reading your VATSIM history…100 sessions/);
  const second = () => act(async () => t.mock.timers.tick(1000));
  await second();
  assert.match(seed(page), /wayPoint isn't answering/);
  assert.equal(page.all('.wp-reading__ring').length, 0);
  assert.doesNotMatch(seed(page), /Reading your VATSIM history/);
  await second();
  assert.match(seed(page), /200 of 900 sessions/);
  assert.doesNotMatch(seed(page), /isn't answering/);
  await second();
  page.button('Bring in my VATSIM history');
  await second();
  assert.equal(looks, 4, 'nothing is asked once the read is over');
  page.unmount();
});

test('an older look does not put back a read that was stopped', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  let late: (s: HistoryState) => void = () => {};
  let looks = 0;
  const page = await open({
    history: () => (looks++ ? new Promise((done) => { late = done; }) : Promise.resolve(state({ state: 'reading', read: 1 }))),
    dropHistory: async () => state(),
  });
  await act(async () => t.mock.timers.tick(1000));
  await press(page, 'Stop');
  await act(async () => late(state({ state: 'reading', read: 2 })));
  page.button('See what VATSIM has');
  page.unmount();
});

test('the preview says what VATSIM has, and bringing it in asks for the view again', async () => {
  let asked = 0;
  const page = await open({
    insights: async () => structuredClone(loadInsights(asked++ ? 'full-imported' : 'full')),
    history: async () => state({ state: 'preview', preview: preview({ controllers: 2, unfinished: 1, unreadable: 3, incomplete: 'This is not all of it.' }) }),
    bringIn: async () => state({ kept: { sessions: 87, onlineMinutes: 12720, at: '2026-01-10T09:00:00+00:00' }, added: 87 }),
  });
  const facts = page.all('.wp-seed dl > div').map((d) => d.textContent);
  assert.deepEqual(facts, ['Preview: what VATSIM has87 sessions', 'Hours online212 h', 'Filings with a route50 the last 50', 'SinceFeb 2024']);
  assert.match(seed(page), /Last session 9 Jan\. VATSIM's total for you: 230 h\./);
  assert.match(seed(page), /Left out: 2 controller sessions, 1 not finished, 3 that can't be read\./);
  assert.match(seed(page), /This is not all of it\./);
  await press(page, 'Bring in my VATSIM history');
  assert.deepEqual(page.historyPresses, ['bring-in P1']);
  assert.equal(asked, 2);
  assert.match(page.app.textContent!, /Your VATSIM history is in/);
  page.unmount();
});

test('a preview with nothing new, with routes to gain, and with no session at all', async () => {
  const with_ = async (more: Partial<HistoryPreview>) => open({ history: async () => state({ state: 'preview', preview: preview(more) }) });
  const bring = (page: Page) => page.all('button').some((b) => b.textContent!.trim() === 'Bring in my VATSIM history');

  const nothing = await with_({ new: 0, pilotHours: null });
  assert.match(seed(nothing), /VATSIM's total for you: not in VATSIM's history\./);
  assert.match(seed(nothing), /Nothing new: all of it is already here\./);
  assert.ok(!bring(nothing));
  nothing.unmount();
  const routes = await with_({ new: 0, gainRoute: 40 });
  assert.match(seed(routes), /Nothing new, but 40 sessions get their route\./);
  assert.ok(bring(routes));
  routes.unmount();
  const none = await with_({ sessions: 0, new: 0, first: null, last: null });
  assert.match(seed(none), /VATSIM publishes no past sessions for this ID\./);
  assert.ok(!bring(none));
  assert.equal(none.all('.wp-seed dl').length, 0);
  none.button('Not now');
  none.unmount();
});

test('a failed read says why and can be tried again, and a refused bring-in looks again', async () => {
  const failed = await open({ history: async () => state({ state: 'failed', problem: "VATSIM didn't answer. Try again later." }), readHistory: async () => state() });
  assert.match(seed(failed), /VATSIM didn't answer\./);
  await press(failed, 'Try again');
  assert.deepEqual(failed.historyPresses, ['read']);
  failed.unmount();

  let looks = 0;
  const refused = await open({
    history: async () => (looks++ ? state() : state({ state: 'preview', preview: preview() })),
    bringIn: async () => { throw new CoreError('That preview is no longer current. Nothing was brought in: look again.', 409, 'history-changed'); },
  });
  await press(refused, 'Bring in my VATSIM history');
  assert.match(seed(refused), /no longer current/);
  refused.button('See what VATSIM has');
  refused.unmount();
});
