// What is pressed on the top of a flight, on Insights and on its own page: a value, a part of the evening and the aircraft on the line.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, type Page } from '../../testing/dom.ts';
import { flightCalls, flightViews, pageOf } from '../../testing/flightViews.ts';
import { latest } from '../../testing/homeViews.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { agreed, momentsOf } from '../../testing/momentViews.ts';
import { openFlight } from '../../testing/openBook.ts';
import { openHome } from '../../testing/openHome.ts';
import { pressTop } from '../../testing/topScene.ts';
import { load } from '../../testing/snapshots.ts';
import type { FlightMoments } from '../../state.ts';

let end = () => {};
afterEach(() => { end(); end = () => {}; });
after(close);

const view = () => ({ told: load('vatsim-cruise'), insights: agreed(latest()), history: historyAt() });
const chosen = (page: Page) => page.all('[data-press="ins.last.value"][aria-pressed="true"], [data-press="ins.last.part"][aria-expanded="true"]').map((b) => b.getAttribute('value'));
const minute = (page: Page) => page.find('[data-aircraft]').getAttribute('data-aircraft');
const lead = (page: Page) => page.find('.wl-lead-value').textContent;
const time = (page: Page) => page.find('[data-v="ins.last.now"] dd').textContent;

test('risk 1: a value and a part are of this visit: the tab opened anew shows again what was different', async () => {
  const line = await openHome(view()), { page } = line;
  end = line.end;
  const first = [lead(page), minute(page), chosen(page)];
  assert.deepEqual(first[2], []);
  await pressTop(page, 'ins.last', { value: 'touchdown', part: 'out' });
  assert.deepEqual([page.text('.wl-lead-value').startsWith('1.24'), chosen(page), minute(page)], [true, ['touchdown', 'out'], '77']);
  assert.equal(page.all('[data-v="ins.last.dots"] [role="slider"]')[0].getAttribute('aria-valuemax'), '21');
  await line.go('Flights');
  await line.go('Insights');
  assert.deepEqual([lead(page), minute(page), chosen(page)], first);
  // The way back on the page is the same place.
  await pressTop(page, 'ins.last', { value: 'pushback' });
  act(() => page.find('[data-press="ins.last.different"]').focus());
  page.click(page.find('[data-press="ins.last.different"]'));
  assert.deepEqual([lead(page), minute(page), chosen(page)], first);
  assert.ok(document.activeElement === page.find('[data-press="ins.last.value"][value="pushback"]'), 'the keyboard goes on at the row that was chosen');
});

test('each value puts the aircraft at its moment, each part at its last minute, and a second press closes the part alone', async () => {
  const { page, end: close } = await openHome(view());
  end = close;
  const at = (press: string, value: string) => { page.click(page.find(`[data-press="ins.last.${press}"][value="${value}"]`)); return minute(page); };
  // Off blocks 64, take-off 78, landing 179, on stand 185; the middle of the air time lies at 128.5.
  assert.deepEqual(['touchdown', 'point', 'centreline', 'airTime', 'pushback'].map((v) => at('value', v)), ['179', '179', '179', '129', '64']);
  assert.ok(Number(at('value', 'speed')) >= 170 && Number(minute(page)) <= 179);
  assert.deepEqual(['before', 'out', 'air', 'in', 'stand'].map((v) => at('part', v)), ['63', '77', '178', '184', '185']);
  const stage = (part: string) => { at('part', part); return page.text('[data-v="ins.last.now"]').match(/Stage(.*?)(Height|Over)/)![1]; };
  assert.deepEqual(['in', 'stand', 'air', 'out'].map(stage), ['Taxi in', 'On stand', 'Approach', 'Taxi out']);
  assert.deepEqual([at('part', 'out'), chosen(page)], ['77', ['speed']]);
});

test('risk 4: minutes that come late change nothing that was pressed meanwhile', async () => {
  let answer = (_: FlightMoments) => {};
  const one = view(), { page, end: close } = await openHome(one, { moments: () => new Promise((ok) => { answer = ok; }) });
  end = close;
  assert.match(page.text('[data-v="ins.last.now"]'), /Reading the minutes/);
  assert.equal(page.all('[data-press="ins.last.move"]').length, 0);
  await pressTop(page, 'ins.last', { value: 'touchdown', part: 'before' });
  const before = [lead(page), minute(page), chosen(page), time(page)];
  await act(async () => answer(momentsOf(one.insights.home.latest!)));
  assert.deepEqual([lead(page), minute(page), chosen(page), time(page)], before);
  assert.match(page.text('[data-v="ins.last.now"]'), /StageYour own time/);
});

test('risk 4: minutes that can not be read say so once, the rest works, and they are read again by a press', async () => {
  let failing = true;
  const one = view(), { page, end: close } = await openHome(one, { moments: async () => { if (failing) throw new Error('Example reason.'); return momentsOf(one.insights.home.latest!); } });
  end = close;
  const said = () => page.text('main').split("The minutes of this flight can't be read now.").length - 1;
  assert.ok(said() > 0);
  assert.equal(page.all('[data-v="ins.last.now"] .wl-sentence').length, 1);
  await pressTop(page, 'ins.last', { value: 'pushback', part: 'air' });
  assert.deepEqual([chosen(page), minute(page)], [['pushback', 'air'], '178']);
  assert.match(page.text('[data-v="ins.last.inside"]'), /Level on the way down/);
  failing = false;
  page.click(page.find('[data-press="ins.last.move.again"]'));
  await settle();
  assert.deepEqual([said(), minute(page), page.all('[data-press="ins.last.move"]').length], [0, '178', 1]);
});

test('the aircraft is one control with a name: arrows, Home and End move it, and its minute is read out in words', async () => {
  const { page, end: close } = await openFlight(flightViews.last());
  end = close;
  const control = page.find('[data-press="fl.move"]'), says = () => control.getAttribute('aria-valuetext')!, key = (name: string) => { act(() => control.focus()); page.key(name); return minute(page); };
  assert.equal(control.getAttribute('aria-label'), 'The minutes of this flight');
  const from = Number(minute(page));
  assert.deepEqual([key('ArrowRight'), key('ArrowLeft'), key('ArrowLeft'), key('Home'), key('End')], [`${from + 1}`, `${from}`, `${from - 1}`, '0', '185']);
  assert.match(says(), /^Time 09:05Z\. Stage .+\. Height on the ground\. Over the ground standing\./);
  page.click(page.find('[data-press="fl.value"][value="airTime"]'));
  assert.match(says(), /Height about 36,500 ft, above sea level\. Over the ground \d+ kt\. Wind 16 kt ahead, 7 kt from the left, told 18 kt ahead\. ATC where you were Example Centre$/);
});

test('a gap in the minutes is told, and no aircraft flies over it', async () => {
  const one = view(), d = one.insights.home.latest!, off = Date.parse(d.start!.at!), at = (m: number) => new Date(off + m * 60_000).toISOString();
  d.profile.gaps = [{ from: at(120), to: at(140) }];
  d.profile.points = d.profile.points.filter((p) => Date.parse(p.at) <= off + 120 * 60_000 || Date.parse(p.at) >= off + 140 * 60_000);
  const { page, end: close } = await openHome(one, { moments: async () => momentsOf(d, [120, 140]) });
  end = close;
  page.click(page.find('[data-press="ins.last.value"][value="airTime"]'));
  assert.equal(minute(page), '129');
  assert.equal(page.all('.wl-evening-slip__aircraft').length, 0);
  assert.match(page.text('[data-v="ins.last.now"]'), /Heightcan't tell.*Windcan't tell.*Nothing was recorded at this minute\./);
});

test('what is pressed stays where it is on the screen when something opens or closes above it', async () => {
  let answer = (_: FlightMoments) => {};
  const one = view(), { page, end: close } = await openHome(one, { moments: () => new Promise((ok) => { answer = ok; }) }), main = page.find('main'), landing = page.find('.wl-page-insights__landing');
  end = close;
  // A layout of its own: jsdom has none. What opened stands over the values, and the page can not scroll above its top.
  let scroll = 0;
  Object.defineProperty(main, 'scrollTop', { configurable: true, get: () => scroll, set: (to: number) => { scroll = Math.max(0, to); } });
  const high = () => Math.max(300 + (landing.querySelector('.wl-page-insights__explored') ? 250 : 0) - (page.text('.wl-lead-value').startsWith('6') ? 40 : 0), parseFloat((landing as HTMLElement).style.minHeight) || 0);
  landing.getBoundingClientRect = () => ({ height: high() }) as DOMRect;
  const top = (value: string) => page.find(`[data-press="ins.last.value"][value="${value}"]`).getBoundingClientRect().top;
  for (const [i, b] of page.all('[data-press="ins.last.value"]').entries()) b.getBoundingClientRect = () => ({ top: high() + i * 44 - scroll }) as DOMRect;
  const before = top('point');
  page.click(page.find('[data-press="ins.last.value"][value="point"]'));
  assert.deepEqual([top('point'), scroll], [before, 290]);
  // Pressed once more it changes nothing, and what is drawn later leaves a page that was scrolled meanwhile alone.
  page.click(page.find('[data-press="ins.last.value"][value="point"]'));
  scroll = 90;
  await act(async () => answer(momentsOf(one.insights.home.latest!)));
  assert.equal(page.all('[data-press="ins.last.move"]').length, 1);
  assert.equal(scroll, 90);
  // At the top of the page nothing is left to scroll: what became shorter keeps its height.
  scroll = 0;
  const at = top('descent');
  page.click(page.find('[data-press="ins.last.value"][value="descent"]'));
  assert.deepEqual([top('descent'), scroll], [at, 0]);
});

test('Insights asks for the page of the flight when a part is opened, not before, and the sum needs none', async () => {
  const asked: string[] = [], one = view(), { page, end: close } = await openLogbook(one, 'Insights', { moments: flightCalls(flightViews.last()).moments, flightPage: async (id) => { asked.push(id); return pageOf(one.insights)!; } });
  end = close;
  await pressTop(page, 'ins.last', { value: 'touchdown', part: 'stand' });
  assert.deepEqual(asked, []);
  await pressTop(page, 'ins.last', { part: 'out' });
  assert.deepEqual(asked, ['f0']);
  await pressTop(page, 'ins.last', { part: 'in' });
  assert.deepEqual(asked, ['f0']);
  assert.match(page.text('[data-v="ins.last.inside"]'), /At XEXA, the middle6 min/);
  // The number leads to the flights it counts.
  assert.equal(page.text('[data-v="ins.last.inside"] [data-press="fs.open"]').startsWith('14'), true);
  page.click(page.find('[data-v="ins.last.inside"] [data-press="fs.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('set'), pageOf(one.insights)!.inside.taxiIn.sets!['middle.of']);
});

test('risk 1: another flight begins without the choice of the one before', async () => {
  const { page, end: close } = await openFlight(flightViews.last());
  end = close;
  await pressTop(page, 'fl', { value: 'touchdown', part: 'out' });
  const pressed = () => page.all('[data-press="fl.value"][aria-pressed="true"], [data-press="fl.part"][aria-expanded="true"]').length;
  assert.equal(pressed(), 2);
  page.click(page.find('[data-press="fl.before"]'));
  await settle();
  assert.deepEqual([page.all('[data-press="fl.value"]').length > 0, pressed()], [true, 0]);
  end();
  // On Insights the last flight becomes another one while the page is open.
  const one = view(), next = structuredClone(one.insights);
  next.last!.id = next.logbook[0].id = next.home.latest!.id = 'f-new';
  let reads = 0;
  const home = await openHome(one, { insights: async () => structuredClone(reads++ ? next : one.insights) });
  end = home.end;
  await pressTop(home.page, 'ins.last', { value: 'touchdown', part: 'out' });
  assert.deepEqual(chosen(home.page), ['touchdown', 'out']);
  home.page.update({ ...one.told, recent: [{ ...load('start-recent').recent![0], id: 'f-new' }] });
  await settle();
  assert.deepEqual([reads, chosen(home.page)], [2, []]);
});

test('risk 4: what is inside a part and can not be read says so, and is read again by a press', async () => {
  let failing = true;
  const one = view(), { page, end: close } = await openHome(one, { flightPage: async () => { if (failing) throw new Error('Example reason.'); return pageOf(one.insights)!; } });
  end = close;
  await pressTop(page, 'ins.last', { part: 'out' });
  assert.match(page.text('[data-v="ins.last.inside"]'), /The flights beside it can't be read now\..*Example reason\./);
  failing = false;
  page.click(page.find('[data-press="ins.last.inside.again"]'));
  await settle();
  assert.match(page.text('[data-v="ins.last.inside"]'), /At XEXB, the middle13 min/);
});
