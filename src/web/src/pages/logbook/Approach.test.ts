// Approach in depth in the page (H5): the way there and back, the read and its refusal, and what is drawn of what was recorded.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { ApproachesView } from '../../state.ts';
import { approachViews } from '../../testing/approachViews.ts';
import { answerOf, openApproaches as open } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source, window, type Page } from '../../testing/dom.ts';
import { settle } from '../../testing/logbook.ts';

const own = Object.getOwnPropertyDescriptor(window.HTMLElement.prototype, 'clientWidth')!;
after(close);
afterEach(() => { window.history.replaceState(null, '', '/'); Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', own); });
const lines = (page: Page) => page.all('.wl-page-insights__lanes svg.wl-chart .wl-chart__line').length;
const whys = (page: Page) => page.all('.wl-approach-lanes__why li').map((l) => l.textContent);
const table = (page: Page) => page.all('.wl-page-insights__lanes tbody tr').map((r) => [...r.children].map((c) => c.textContent));

test('H5.1: one press from Insights, which stays marked, and the way back', async () => {
  const { page, end } = await open(approachViews.ten());
  const marked = () => page.find('[role="tab"][aria-selected="true"]').textContent;
  assert.deepEqual([marked(), page.text('#approach'), page.all('.wp-app, .wl-page-logbook__before').length], ['Insights', 'Is your approach repeatable?', 0]);
  assert.match(page.text('[role="tabpanel"]'), /Your last 10 approaches on one axis\. Where the lines meet early, you are settled early\.XTWN · from 10 nm to the runway · 2 flights left out: no approach was recorded/);
  page.click(page.find('[data-press="app.back"]'));
  await settle();
  assert.deepEqual([marked(), page.all('#last-20').length, page.all('#approach').length], ['Insights', 1, 0]);
  end();
});

test('H5.3 to H5.5: both lanes, the strip, the words at the gate, the readings and all gates, on a phone too', async () => {
  for (const width of [900, 342]) {
    Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', { configurable: true, get: () => width });
    const { page, end } = await open(approachViews.ten());
    assert.equal(lines(page), 20);
    assert.match(page.text('.wl-page-insights__lanes svg'), /Height against a 3 degree path.*geometric, to your touchdown point/);
    assert.match(page.text('.wl-page-insights__lanes'), /about \d+ ft above/);
    assert.match(page.text('.wl-page-insights__lanes .wl-chart__key'), /tonight.*your 9 before.*settled.*gate.*gear down.*your usual landing flaps/);
    assert.deepEqual(whys(page), []);
    assert.deepEqual(page.all('[data-v="app.reads"] b').map((b) => b.textContent), ['Path.', 'Gear down.', 'Landing flaps.', 'Speed.']);
    assert.equal(page.text('#approach-gates'), 'Gates, last 20');
    assert.deepEqual([page.all('[data-v="app.gates"] svg.wl-chart circle').length, page.all('[data-v="app.gates"] tbody tr').length], [40, 20]);
    end();
  }
});

test('risk 1: with a touchdown speed the last point is 0; without one there is no line, and the reason is said', async () => {
  const { page, end } = await open(approachViews.ten());
  const last = table(page).find((r) => r[0] === '0.00 nm')!;
  assert.deepEqual(last.slice(0, 3), ['0.00 nm', '0 ft', '0 kt']);
  end();
  const one = approachViews.one();
  (one.approaches as ApproachesView).approaches[0].touchdownSpeedKt = null;
  const { page: without, end: done } = await open(one);
  assert.equal(lines(without), 1);
  assert.doesNotMatch(without.text('.wl-page-insights__lanes svg.wl-chart'), /Speed above|kt/);
  assert.deepEqual(whys(without), ['Speed above your own touchdown speed. Not drawn for tonight: the touchdown speed was not recorded.']);
  assert.ok(table(without).every((r) => r[2] === 'Not recorded' || r[2] === ''));
  assert.ok(!without.text('[data-v="app.reads"]').includes('Speed'));
  done();
});

test('nothing recorded is said, never a zero', async () => {
  const { page, end } = await open(approachViews.nothing());
  assert.equal(page.text('[data-v="app.reads"]'), 'Too little was recorded to say.');
  assert.equal(page.all('.wl-page-insights__lanes svg.wl-chart').length, 0);
  assert.deepEqual(whys(page), [
    'Height against a 3 degree path. Not drawn for tonight: no height was recorded.', 'Speed above your own touchdown speed. Not drawn for tonight: the touchdown speed was not recorded.',
    'Not drawn for tonight. Flaps: The recording has a gap. Gear: The recording has a gap.',
  ]);
  end();
});

test('H5.2: the ring while read, the refusal with its reason, and Try again', async () => {
  const { page: waits, end: stop } = await open(approachViews.reading());
  assert.match(waits.text('[role="tabpanel"]'), /Reading your approaches…/);
  stop();
  const good = approachViews.ten();
  let broken = true;
  const { page, end } = await open(good, { approaches: () => (broken ? answerOf(approachViews.unread())() : answerOf(good)()) });
  assert.match(page.text('[role="tabpanel"]'), /Couldn't read your approaches\. wayPoint can't read the flight file\./);
  assert.equal(lines(page), 0);
  broken = false;
  page.click(page.find('[data-press="app.again"]'));
  await settle();
  assert.equal(lines(page), 20);
  assert.doesNotMatch(page.text('[role="tabpanel"]'), /Couldn't read/);
  end();
});

test('risk 3: of two reads the newest wins, whichever answers last, a refusal too', async () => {
  const { useApproaches } = await source('/src/pages/logbook/useApproaches.ts') as typeof import('./useApproaches.ts');
  const some = (n: number): ApproachesView => ({ approaches: [], leftOut: n });
  for (const late of ['answer', 'refusal'] as const) {
    const asked: { answer: (v: ApproachesView) => void; refuse: (e: Error) => void }[] = [], ask = () => new Promise<ApproachesView>((answer, refuse) => { asked.push({ answer, refuse }); });
    let held: ReturnType<typeof useApproaches>;
    const Probe = ({ newest }: { newest: string }) => { held = useApproaches(ask, newest); return null; };
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Probe, { newest: 'f1' })));
    // A flight ends while the first read is still on its way.
    act(() => root.render(createElement(Probe, { newest: 'f0' })));
    assert.equal(asked.length, 2);
    await act(async () => { asked[1].answer(some(2)); });
    await act(async () => { if (late === 'answer') asked[0].answer(some(1)); else asked[0].refuse(new Error('late')); });
    assert.deepEqual([held!.flown?.leftOut, held!.failed], [2, null], late);
    // One that fails later leaves what was read.
    act(() => held.again());
    await act(async () => { asked[2].refuse(new Error('no')); });
    assert.deepEqual([held!.flown?.leftOut, held!.failed], [2, 'no']);
    act(() => root.unmount());
  }
});

test('what comes from a flight is drawn as typed', async () => {
  const one = approachViews.one();
  (one.approaches as ApproachesView).approaches[0].aircraft = '<img src=x>';
  const { page, end } = await open(one);
  assert.match(page.text('[role="tabpanel"]'), /<img src=x> · from 10 nm/);
  assert.equal(page.all('[role="tabpanel"] img').length, 0);
  end();
});
