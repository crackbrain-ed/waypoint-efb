// The pages of the approach and of the start of descent (H5, E5): the way there and back, the read and its refusal, what is drawn of what was recorded, and what is chosen.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { ApproachesView } from '../../state.ts';
import { approachViews, descentViews } from '../../testing/approachViews.ts';
import { askedOf } from '../../testing/choiceViews.ts';
import { answerOf, openApproaches as open, openDescent } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source, window, type Page } from '../../testing/dom.ts';
import { settle } from '../../testing/logbook.ts';

const { placeIn } = await source('/src/pages/logbook/tab.ts') as typeof import('./tab.ts');
const own = Object.getOwnPropertyDescriptor(window.HTMLElement.prototype, 'clientWidth')!;
after(close);
afterEach(() => { window.history.replaceState(null, '', '/'); Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', own); });
const lines = (page: Page) => page.all('.wl-page-insights__lanes svg.wl-chart .wl-chart__line').length;
const whys = (page: Page) => page.all('.wl-approach-lanes__why li').map((l) => l.textContent);
const table = (page: Page) => page.all('.wl-page-insights__lanes tbody tr').map((r) => [...r.children].map((c) => c.textContent));

test('H5.1: one press from Flights, a page of Insights, and the way back', async () => {
  const { page, end } = await open(approachViews.ten(), {}, true);
  const marked = () => page.find('[role="tab"][aria-selected="true"]').textContent;
  assert.deepEqual([marked(), page.text('#answer-question'), page.text('#approach')], ['Insights', 'Am I stable at 1,000 ft?', 'Approach in depth']);
  assert.match(page.text('[role="tabpanel"]'), /Your last 10 approaches on one axis\. Where the lines meet early, you are settled early\.XTWN · from 10 NM to the runway · 2 flights left out: no approach was recorded/);
  page.click(page.find('[data-press="ins.answer.back"]'));
  await settle();
  assert.deepEqual([marked(), page.all('#last-20').length, page.all('#approach').length], ['Flights', 1, 0]);
  end();
});

test('H5.3 to H5.5: both lanes, the strip, the words at the gate, the readings and all gates, on a phone too', async () => {
  for (const width of [900, 342]) {
    Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', { configurable: true, get: () => width });
    const { page, end } = await open(approachViews.ten());
    assert.equal(lines(page), 20);
    assert.match(page.text('.wl-page-insights__lanes svg'), /Height against a 3 degree path.*geometric, to your touchdown point/);
    assert.match(page.text('.wl-page-insights__lanes'), /about \d+ ft above/);
    assert.match(page.text('.wl-page-insights__lanes .wl-chart__key'), /tonight.*your 9 before.*settled.*gate.*gear down$/);
    assert.deepEqual(whys(page), []);
    assert.deepEqual(page.all('[data-v="app.reads"] b').map((b) => b.textContent), ['Path.', 'Gear down.', 'Landing flaps.', 'Speed.']);
    assert.equal(page.text('#approach-gates'), 'Gates, last 20');
    assert.deepEqual([page.all('[data-v="app.gates"] svg.wl-chart circle').length, page.all('[data-v="app.gates"] tbody tr').length], [40, 20]);
    end();
  }
});

test('risk 1: with a touchdown speed the last point is 0; without one there is no line, and the reason is said', async () => {
  const { page, end } = await open(approachViews.ten());
  const last = table(page).find((r) => r[0] === '0.00 NM')!;
  assert.deepEqual(last.slice(0, 3), ['0.00 NM', '0 ft', '0 kt']);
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

test('E5 risk 1: from ten approaches before the last one they are the usual band, and fewer are drawn as lines; the core is asked for 21 of the type', async () => {
  const asked: unknown[][] = [], many = approachViews.usual(), drawn = (page: Page) => [lines(page), page.all('.wl-page-insights__lanes svg.wl-chart:not(.wl-chart__swatch) .wl-approach-lanes__usual').length];
  const { page, end } = await open(many, { approaches: (...of) => { asked.push(of); return answerOf(many)(); } });
  assert.deepEqual([asked, drawn(page)], [[['XTWN', 21]], [2, 2]]);
  assert.match(page.text('.wl-page-insights__lanes .wl-chart__key'), /tonight.*your usual, 20 approaches.*settled.*gate.*gear down.*your usual landing flaps/);
  assert.match(page.text('[role="tabpanel"]'), /Where your usual gets narrow early, you are settled early\./);
  assert.match(page.text('[data-v="ans.habit"]'), /Stable by 1,000 ft \d+ of \d+/);
  assert.equal(page.all('[role="tabpanel"] :is([data-tone="caution"], [data-tone="failed"])').length, 0);
  end();
  // Of all flights the core gives the band, which has a name of its own.
  asked.length = 0;
  const every = approachViews.all(), wide = await open(every, { approaches: (...of) => { asked.push(of); return answerOf(every)(); } });
  assert.deepEqual([asked, drawn(wide.page)], [[['XTWN', 21, 'all']], [2, 2]]);
  assert.match(wide.page.text('.wl-page-insights__lanes .wl-chart__key'), /tonight.*all 179 approaches.*settled/);
  assert.doesNotMatch(wide.page.text('.wl-page-insights__lanes .wl-chart__key').replace('your usual landing flaps', ''), /usual/);
  // It is every approach, and not the usual of those that are read beside it.
  const area = (page: Page) => page.all('.wl-page-insights__lanes svg.wl-chart:not(.wl-chart__swatch) .wl-approach-lanes__usual').map((p) => p.getAttribute('d')), all = area(wide.page);
  wide.end();
  const narrow = await open({ ...every, approaches: { ...(every.approaches as ApproachesView), band: undefined } });
  assert.equal(area(narrow.page).length, 2);
  assert.notDeepEqual(all, area(narrow.page));
  narrow.end();
  const flown = (many.approaches as ApproachesView).approaches;
  for (const [count, is] of [[11, [2, 2]], [10, [20, 0]], [4, [8, 0]]] as const) {
    const { page: some, end: done } = await open({ ...many, approaches: { leftOut: 0, approaches: flown.slice(0, count) } });
    assert.deepEqual(drawn(some), is, `${count}`);
    assert.equal(/usual/.test(some.text('.wl-page-insights__lanes .wl-chart__key li:nth-child(2)')), count > 10);
    done();
  }
});

test('E5.2: what was out at which gate, for the last flight and for the one that is chosen, and its way on', async () => {
  const flight = (n: number) => approachViews.usual().insights.logbook[n].id, { page, end } = await open(approachViews.usual());
  assert.equal(page.text('[data-v="app.out"]'), 'At 1,000 ft the speed changed by 9 kt where 5 is the most. The rest was inside: sink rate 742 ft/min, steady sink rate, landing flaps, gear, glide path and localiser.At 500 ft all was inside.');
  const said = () => page.text('[data-v="app.gates"] [role="status"]');
  assert.equal(said(), '10 Jan, XEXB to XEXA: at 1,000 ft the speed was not steady; stable at 500 ft.');
  const row = page.find('[data-press="app.gates.pick"]'), key = (name: string) => act(() => { row.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
  key('ArrowLeft'); key('ArrowLeft'); key('ArrowLeft');
  assert.match(said(), /^20 Dec 2025, XEXD to XEXB: stable at 1,000 and 500 ft\. A go-around was flown\.$/);
  assert.match(page.text('[data-v="app.gates"]'), /\d+ of 19 stable by 1,000 ft\. 1 not recorded\. Not stable at 500 ft and landed all the same: 2 of 19\. Gone around: 2 of 20\./);
  assert.match(page.text('[data-v="ans.goes"]'), /^Started down more than 2 min late 31 of 63All others 99 of 116Stable at 1,000 ftCounted on all your flights with this type\. It says what goes together, not why\.$/);
  page.click(page.find('[data-press="app.gates.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('flight'), flight(3));
  end();
  const { page: one, end: done } = await open(approachViews.one());
  assert.equal(one.all('[data-press="app.gates.pick"]').length, 0);
  assert.match(one.text('[data-v="ans.goes"]'), /^After 8 flights that started down more than 2 min late\. 1 so far\.$/);
  one.click(one.find('[data-press="app.gates.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('flight'), approachViews.one().insights.logbook[0].id);
  done();
});

test('E5.3: the start of descent of each flight at its value, the level time, and what was not recorded', async () => {
  const full = descentViews.full(), every = await openDescent(full, { answerPage: (async () => ({ answer: full.insights.answers.answers.find((a) => a.id === 'descent'), page: full.page, asked: askedOf('descent', 'XTWN', 20, 'all', 'wind', []) })) as never });
  assert.equal(every.page.text('#descent'), 'All 20 flights');
  every.end();
  const { page, end } = await openDescent(descentViews.full());
  assert.equal(page.text('#descent'), 'Last 20 flights');
  assert.equal(page.text('#answer'), 'Within 2 min of the plan on 8 of 20 flights, late on 8.');
  assert.equal(page.text('[data-v="ans.down"] [role="status"]'), '10 Jan, XEXB to XEXA: 6 min late, not stable at 1,000 ft, nothing flown level on the way down.');
  assert.equal(page.text('[data-v="ans.level"]').replaceAll('0123456789', ''), 'Level on the way down 5 min, middle of 20Longest level 9 minCounted from the start of the descent to 3,000 ft above the touchdown. With a low cruise a level on the way down can count as cruise.');
  page.click(page.find('[data-v="ins.answer.how"] button'));
  await settle();
  assert.match(document.body.textContent!, /ATC can hold you up or send you down early\./);
  page.click(page.find('[data-press="ans.down.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('flight'), descentViews.full().insights.logbook[0].id);
  end();
  const unread = descentViews['not recorded']();
  unread.page.form.last10.value = null;
  const { page: less, end: done } = await openDescent(unread), dots = less.all('[data-v="ans.down"] svg.wl-chart .wl-chart__dot:not([data-chosen])').slice(0, 20).map((d) => [d.getAttribute('data-sign'), Number(d.getAttribute('cy'))] as const), at = (n: number) => dots[19 - n];
  const foot = Math.max(...dots.map(([, y]) => y)), edge = less.all('[data-v="ans.down"] svg.wl-chart .wl-chart__dot:not([data-chosen])');
  assert.equal(less.all('[data-v="ans.habit"]').length, 0, 'no zero for a habit that was not recorded');
  assert.equal(less.all('[role="tabpanel"] :is([data-tone="caution"], [data-tone="failed"])').length, 0);
  // Counted late by 2.3 min: it says so, and its dot lies outside of the band of 2 min.
  const drawn = less.find('[data-v="ans.down"] svg.wl-chart'), band = drawn.querySelector('.wl-trend-line__band, .wl-chart__band')!;
  assert.ok(Number(edge[0].getAttribute('cy')) < Number(band.getAttribute('y')));
  assert.match(less.text('[data-v="ans.down"]'), /just over 2 min late/);
  // Without a start of descent it stands under the plot; without the gate at its own value, with the sign of what was not recorded.
  assert.deepEqual([at(2)[0], at(8)[0], at(2)[1], at(8)[1]], ['none', 'none', foot, foot]);
  assert.equal(at(4)[0], 'none');
  assert.ok(at(4)[1] < foot - 6);
  // One far off makes the scale larger and is not bent to its edge.
  assert.ok(dots.every(([, y], i) => i === 9 || y > at(10)[1]));
  assert.match(less.text('[data-v="ans.goes"]'), /^After 8 flights that started down more than 2 min late\. 7 so far\.$/);
  done();
  const { page: one, end: last } = await openDescent(descentViews.one());
  assert.equal(one.all('[data-v="ans.down"] svg.wl-chart').length, 0);
  assert.match(one.text('[data-v="ans.down"]'), /6 min late.*Open this flight/);
  last();
});

test('E5: while the answer waits or can not be told the approaches are drawn, the title says so with the count, and nothing is told as an answer', async () => {
  for (const [name, title, gates] of [['waits', 'Your older flights are being worked out: 12 flights to go.', 1], ["can't tell", "Can't tell. Your last flight has no reading of it.", 1]] as const) {
    const seen: unknown[] = [], { page, end } = await open(approachViews[name](), { seen: async (id) => { seen.push(id); return { id, type: null, at: '' } as never; } });
    assert.equal(page.text('#answer'), title);
    assert.deepEqual([lines(page) > 0, page.all('[data-v="app.reads"]').length, page.all('[data-v="app.gates"]').length], [true, 1, gates], name);
    assert.deepEqual([page.all('[data-v="app.out"], [data-v="ans.goes"], [data-v="ans.habit"]').length, seen], [0, []], name);
    assert.doesNotMatch(page.text('[role="tabpanel"]'), /\d+ of \d+ stable/);
    assert.doesNotMatch(page.find('[data-v="app.gates"] svg.wl-chart').getAttribute('aria-label') ?? '', /\d of \d/);
    end();
  }
  // The address of today, and none of it where nothing was recorded.
  const { insights } = approachViews.waits(), none = approachViews["can't tell"]().insights;
  for (const r of none.logbook) Object.assign(r, { stable1000: null, stable500: null, rate: null, g: null });
  assert.deepEqual([insights, none].map((view) => placeIn(view, { tab: 'home', q: 'stable' }).q ?? null), ['stable', null]);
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
    // While older flights are to go it asks again, but not for ever when none was done.
    act(() => held.again());
    for (const toGo of [30, 10, 10]) await act(async () => { asked.at(-1)!.answer({ ...some(2), band: { range: 'all', flights: 40, toGo, height: { approaches: 0, points: [] }, speed: { approaches: 0, points: [] } } }); });
    assert.deepEqual([asked.length, held!.flown?.band?.toGo], [6, 10]);
    act(() => root.unmount());
  }
});

test('what comes from a flight is drawn as typed', async () => {
  const one = approachViews.one();
  (one.approaches as ApproachesView).approaches[0].aircraft = '<img src=x>';
  const { page, end } = await open(one);
  assert.match(page.text('[role="tabpanel"]'), /<img src=x> · from 10 NM/);
  assert.equal(page.all('[role="tabpanel"] img').length, 0);
  end();
});
