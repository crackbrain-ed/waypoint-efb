// What is pressed on the top of a flight, on Insights and on its own page: a value, a part of the evening and the aircraft on the line.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { flushSync } from 'react-dom';
import { act, close, type Page } from '../../testing/dom.ts';
import { flightCalls, flightViews, pageOf } from '../../testing/flightViews.ts';
import { latest, noPlan } from '../../testing/homeViews.ts';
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
  assert.deepEqual([page.text('.wl-lead-value').startsWith('1.24'), chosen(page), minute(page)], [true, ['touchdown', 'out'], '71']);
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

test('each value puts the aircraft at its moment, each part at its middle, and a second press closes the part alone', async () => {
  const { page, end: close } = await openHome(view());
  end = close;
  const at = (press: string, value: string) => { page.click(page.find(`[data-press="ins.last.${press}"][value="${value}"]`)); return minute(page); };
  // Off blocks 64, take-off 78, landing 179, on stand 185; the middle of the air time lies at 128.5.
  assert.deepEqual(['touchdown', 'point', 'centreline', 'airTime', 'pushback'].map((v) => at('value', v)), ['179', '179', '179', '129', '32']);
  assert.ok(Number(at('value', 'speed')) >= 170 && Number(minute(page)) <= 179);
  assert.deepEqual(['before', 'out', 'air', 'in', 'stand'].map((v) => at('part', v)), ['32', '71', '129', '182', '185']);
  const stage = (part: string) => { at('part', part); return page.text('[data-v="ins.last.now"]').match(/Phase(.*?)(Height|Over)/)![1]; };
  assert.deepEqual(['in', 'stand', 'air', 'out'].map(stage), ['Taxi in', 'On stand', 'Cruise', 'Taxi out']);
  assert.deepEqual([at('part', 'out'), chosen(page)], ['71', ['speed']]);
  at('value', 'touchdown');
  assert.match(page.text('[data-v="ins.last.now"]'), /PhaseLanding.*Wind8 kt ahead, 9 kt from the right at the touchdown/);
});

test('risk 3: across the edge of a part the keys take the mark and the sentence along, and an opened part closes and stays closed', async () => {
  const { page, end: close } = await openHome(view());
  end = close;
  const control = page.find('[data-press="ins.last.move"]'), key = (name: string) => { act(() => control.focus()); page.key(name); };
  const stood = () => [minute(page), page.all('[data-press="ins.last.part"][aria-pressed="true"]').map((b) => b.getAttribute('value')).join(), page.text('.wl-evening-slip__say').split(' was ')[0].split(' took ')[0], page.all('[data-v="ins.last.inside"]').length];
  assert.deepEqual(stood(), ['159', 'air', 'Air time', 0]);
  await pressTop(page, 'ins.last', { part: 'in' });
  assert.deepEqual(stood(), ['182', 'in', 'Taxi in', 1]);
  for (let i = 0; i < 3; i++) key('ArrowLeft');
  assert.deepEqual(stood(), ['179', 'in', 'Taxi in', 1]);
  key('ArrowLeft');
  assert.deepEqual(stood(), ['178', 'air', 'Air time', 0]);
  key('ArrowRight');
  assert.deepEqual(stood(), ['179', 'in', 'Taxi in', 0]);
  // A value sends the aircraft away too.
  await pressTop(page, 'ins.last', { part: 'out' });
  await pressTop(page, 'ins.last', { value: 'touchdown' });
  assert.deepEqual([...stood(), chosen(page)], ['179', 'in', 'Taxi in', 0, ['touchdown']]);
  await pressTop(page, 'ins.last', { value: 'pushback', part: 'before' });
  assert.deepEqual(stood(), ['32', 'before', 'Off blocks', 1]);
  page.click(page.find('[data-press="ins.last.different"]'));
  assert.deepEqual(stood(), ['159', 'air', 'Air time', 0]);
});

test('a part whose end was not seen opens where the aircraft stands, and closes when it moves on', async () => {
  const one = view(), d = one.insights.home.latest!, all = momentsOf(d), rows = all.rows.slice(0, 131), { account } = one.insights.last!;
  Object.assign(d.figures, { landedAt: null, onBlocksAt: null });
  d.profile.points = d.profile.points.filter((p) => Date.parse(p.at) <= Date.parse(d.start!.at!) + 130 * 60_000);
  account.atStand = null;
  for (const part of account.parts.slice(2)) Object.assign(part, { took: null, shown: null, reason: 'noEnd', inside: [] });
  const { page, end: close } = await openHome(one, { moments: async () => ({ ...all, rows, marks: { ...all.marks, descent: null, touchdown: null, onBlocks: null } }) });
  end = close;
  const stood = () => [minute(page), page.all('[data-press="ins.last.part"][aria-pressed="true"]').map((b) => b.getAttribute('value')).join(), chosen(page)];
  assert.deepEqual(stood(), ['32', 'before', []]);
  await pressTop(page, 'ins.last', { part: 'air' });
  assert.deepEqual(stood(), ['32', 'before', ['air']]);
  assert.match(page.text('.wl-evening-slip__say'), /^wayPoint doesn't know how air time compares/);
  assert.match(page.text('[data-v="ins.last.inside"]'), /Level on the way down/);
  act(() => page.find('[data-press="ins.last.move"]').focus());
  page.key('ArrowRight');
  assert.deepEqual(stood(), ['33', 'before', []]);
});

test('without a plan the stand is a part too: the aircraft marks it there, and its sentence says why it has no figure', async () => {
  const { page, end: close } = await openHome({ ...view(), insights: agreed(noPlan()) });
  end = close;
  act(() => page.find('[data-press="ins.last.move"]').focus());
  page.key('End');
  const stand = page.find('[data-press="ins.last.part"][value="stand"]');
  assert.deepEqual([stand.getAttribute('aria-pressed'), stand.textContent, page.text('.wl-evening-slip__say')], ['true', 'On stand', "wayPoint doesn't know how late you were on stand."]);
  page.click(stand);
  assert.deepEqual([chosen(page), page.text('[data-v="ins.last.inside"]')], [['stand'], '']);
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
  assert.match(page.text('[data-v="ins.last.now"]'), /PhaseServices at the stand/);
});

test('risk 4: minutes that can not be read say so once, the rest works, and they are read again by a press', async () => {
  let failing = true;
  const one = view(), { page, end: close } = await openHome(one, { moments: async () => { if (failing) throw new Error('Example reason.'); return momentsOf(one.insights.home.latest!); } });
  end = close;
  const said = () => page.text('main').split("The minutes of this flight were not read.").length - 1;
  assert.ok(said() > 0);
  assert.equal(page.all('[data-v="ins.last.now"] .wl-sentence').length, 1);
  await pressTop(page, 'ins.last', { value: 'pushback', part: 'air' });
  assert.deepEqual([chosen(page), minute(page)], [['pushback', 'air'], '129']);
  assert.match(page.text('[data-v="ins.last.inside"]'), /Level on the way down/);
  failing = false;
  page.click(page.find('[data-press="ins.last.move.again"]'));
  await settle();
  assert.deepEqual([said(), minute(page), page.all('[data-press="ins.last.move"]').length], [0, '129', 1]);
});

test('the aircraft is one control with a name: arrows, Home and End move it, and its minute is read out in words', async () => {
  const { page, end: close } = await openFlight(flightViews.last());
  end = close;
  const control = page.find('[data-press="fl.move"]'), says = () => control.getAttribute('aria-valuetext')!, key = (name: string) => { act(() => control.focus()); page.key(name); return minute(page); };
  assert.equal(control.getAttribute('aria-label'), 'The minutes of this flight');
  const from = Number(minute(page));
  assert.deepEqual([key('ArrowRight'), key('ArrowLeft'), key('ArrowLeft'), key('Home'), key('End')], [`${from + 1}`, `${from}`, `${from - 1}`, '0', '185']);
  assert.match(says(), /^Time 09:05Z\. Phase .+\. Height on the ground\. Over the ground standing\./);
  page.click(page.find('[data-press="fl.value"][value="airTime"]'));
  assert.match(says(), /Height about 36,500 ft, above sea level\. Over the ground \d+ kt\. Wind 10 kt ahead, 7 kt from the left, told 18 kt ahead\. ATC where you were Example Centre$/);
});

test('risk 1: at every minute the band, the round picture and the words say the same wind', async () => {
  const one = flightViews.last(), { page, end: close } = await openFlight(one);
  end = close;
  const numbers = (text: string | null) => (text ?? '').match(/-?[\d.]+/g)!.map(Number), control = page.find('[data-press="fl.move"]');
  act(() => control.focus());
  const edges = page.find('.wl-wind-stream__band').getAttribute('d')!.slice(1, -1).split('L').map(numbers), half = edges.length / 2, pairs = edges.slice(0, half).map((a, i) => [a, edges[edges.length - 1 - i]]);
  page.key('Home');
  const seen = new Set<string>();
  for (let i = 1; i <= 185; i++) {
    page.key('ArrowRight');
    const says = /Wind (.+?)(, told|, at the touchdown|\. ATC)/.exec(control.getAttribute('aria-valuetext')!)![1], blows = page.all('[data-blows]')[0];
    if (says === 'on the ground') { assert.ok(!blows, `${i}`); continue; }
    const along = /(\d+) kt (ahead|behind)/.exec(says), across = /(\d+) kt from the (left|right)/.exec(says), a = along ? Number(along[1]) * (along[2] === 'behind' ? 1 : -1) : 0, c = across ? Number(across[1]) * (across[2] === 'left' ? 1 : -1) : 0;
    const turn = (numbers(blows.getAttribute('transform'))[0] * Math.PI) / 180, long = parseFloat((blows.querySelector('.wl-wind-stream__layer') as unknown as SVGElement).style.getPropertyValue('--wl-wind-stream-x')), kt = Math.hypot(a, c);
    assert.ok(Math.abs(Math.cos(turn) * kt - c) < 0.1 && Math.abs(-Math.sin(turn) * kt - a) < 0.1 && Math.abs(long - (7 + Math.min(24, kt * 0.9))) < 0.06, `${i}: ${says}`);
    // The band is measured across the way, where the aircraft stands on it.
    const plane = page.all('.wl-evening-slip__aircraft')[0], [x, y] = numbers(plane.getAttribute('transform')), [p, q] = pairs.reduce((best, one) => { const far = ([m, n]: number[][]) => Math.hypot((m[0] + n[0]) / 2 - x, (m[1] + n[1]) / 2 - y); return far(one) < far(best) ? one : best; });
    if (Math.max(p[1], q[1]) < 210) { assert.ok(Math.abs(Math.hypot(p[0] - q[0], p[1] - q[1]) / 2 - Math.abs(a) * 1.25) < 0.7, `${i}: ${says}, ${p} ${q}`); seen.add('band'); }
    seen.add(/touchdown/.test(control.getAttribute('aria-valuetext')!) ? 'touchdown' : 'air');
  }
  assert.deepEqual([...seen].sort(), ['air', 'band', 'touchdown']);
});

test('over every minute the pressed part is the marked cell with the aircraft in it, and a part whose end was not seen has no cell', async () => {
  for (const lost of [false, true]) {
    const one = view(), minutes = momentsOf(one.insights.home.latest!);
    if (lost) { one.insights.home.latest!.figures.takeOffAt = null; minutes.marks.takeOff = null; minutes.rows = minutes.rows.filter((r) => r.name !== 'takeOff'); }
    const { page, end: close } = await openHome(one, { moments: async () => minutes });
    act(() => page.find('[data-press="ins.last.move"]').focus());
    page.key('Home');
    const met = new Set<string>();
    for (let i = 0; i <= 185; i++) {
      const [part, ...others] = page.all('.wl-evening-slip__part[aria-pressed="true"]').map((b) => b.getAttribute('value')!), number = (e: Element, name: string) => Number(e.getAttribute(name)), x = number(page.find('.wl-evening-slip__now-at'), 'cx');
      const cells = page.all('.wl-evening-slip__cell'), marked = cells.filter((c) => c.hasAttribute('data-on')), cell = cells.find((c) => c.getAttribute('data-part') === part), of = `${lost ? 'no take-off, ' : ''}${i}: ${part}`;
      assert.deepEqual([others.length, marked.map((c) => c.getAttribute('data-part'))], [0, cell ? [part] : []], of);
      if (cell) assert.ok(x >= number(cell, 'x') - 1.1 && x <= number(cell, 'x') + number(cell, 'width') + 1.1, `${of}, the aircraft at ${x}`);
      met.add(`${part}${cell ? '' : ' alone'}`);
      page.key('ArrowRight');
    }
    close();
    assert.deepEqual([...met], lost ? ['before', 'out alone', 'in', 'stand alone'] : ['before', 'out', 'air', 'in', 'stand alone']);
  }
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
  assert.match(page.text('[data-v="ins.last.now"]'), /Heightnot known.*Windnot known.*Nothing was recorded at this minute\./);
  // Risk 4: the band is open there, as the line is.
  const line = page.find('.wl-evening-slip__flown[data-rail]').getAttribute('d')!.match(/[\d.]+/g)!.map(Number), x = (m: number) => line[0] + (m / 185) * (line[2] - line[0]);
  const piecesOf = (path: string) => page.find(path).getAttribute('d')!.split('M').slice(1).map((p) => { const xs = p.match(/-?[\d.]+/g)!.map(Number).filter((_, i) => i % 2 === 0); return [Math.min(...xs), Math.max(...xs)]; }), pieces = piecesOf('.wl-wind-stream__band'), way = piecesOf('.wl-evening-slip__flown:not([data-rail])').filter(([from, to]) => to - from > 1);
  assert.equal(pieces.length, 2);
  assert.ok(pieces[0][1] <= x(119.1) && pieces[1][0] >= x(139.9) && Math.abs(pieces[0][1] - way[0][1]) < 4 && Math.abs(pieces[1][0] - way.at(-1)![0]) < 4, `${pieces}, ${way}`);
  assert.equal(page.all('.wl-wind-round [data-blows]').length, 0);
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
  // A browser draws between the way down to a press and the way up from it; jsdom does not.
  for (const b of page.all('[data-press="ins.last.value"]')) b.addEventListener('click', () => flushSync(() => {}), true);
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
  assert.match(page.text('[data-v="ins.last.inside"]'), /The flights beside it were not read\..*Example reason\./);
  failing = false;
  page.click(page.find('[data-press="ins.last.inside.again"]'));
  await settle();
  assert.match(page.text('[data-v="ins.last.inside"]'), /At XEXB, the middle13 min/);
});
