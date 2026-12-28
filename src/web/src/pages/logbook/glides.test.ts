// After a press the page glides to what is new. What it glides from and to is measured here in a layout of the test's own; scripts/glides.mjs does it in the browser.
import assert from 'node:assert/strict';
import { afterEach, after, beforeEach, test } from 'node:test';
import { createElement as h, useRef, useState } from 'react';
import { act, close, createRoot, source, window, type Page } from '../../testing/dom.ts';
import { latest } from '../../testing/homeViews.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { agreed, momentsOf } from '../../testing/momentViews.ts';
import { openHome } from '../../testing/openHome.ts';
import { load } from '../../testing/snapshots.ts';
import type { FlightMoments } from '../../state.ts';
import { rose, WINDS_AT } from '../../ui/gallery/measures.ts';

const own = { rect: window.Element.prototype.getBoundingClientRect, high: window.innerHeight, match: window.matchMedia };
let end = () => {}, asked = 0, now = 0, scroll = 0;
const waits = new Map<number, (now: number) => void>();
let id = 0;
Object.assign(globalThis, { requestAnimationFrame: (f: (now: number) => void) => { asked++; waits.set(++id, f); return id; }, cancelAnimationFrame: (one: number) => { waits.delete(one); } });
const places = new Map<Element, [top: number, height: number]>(), watch = new MutationObserver(() => places.clear());
watch.observe(document, { childList: true, subtree: true });
beforeEach(() => {
  // Everything stands under what comes before it, and is as high as what is in it.
  const place = (one: Element) => {
    if (watch.takeRecords().length || !places.size) { places.clear(); [...document.querySelectorAll('[role="tabpanel"], [role="tabpanel"] *:not(svg *)')].forEach((each, i) => places.set(each, [i * 10, (each.querySelectorAll('*:not(svg *)').length + 1) * 10])); }
    return places.get(one) ?? [0, 0];
  };
  window.Element.prototype.getBoundingClientRect = function () {
    const [top, height] = place(this);
    let by = 0;
    for (let one: Element | null = this; one; one = one.parentElement) by += Number(/translateY\((-?[\d.]+)px\)/.exec(one.getAttribute('style') ?? '')?.[1] ?? 0);
    by -= scroll;
    return { top: top + by, bottom: top + by + height, height, left: 0, right: 100, width: 100 } as DOMRect;
  };
  Object.assign(window, { innerHeight: 1e6 });
});
afterEach(() => { end(); end = () => {}; scroll = 0; window.Element.prototype.getBoundingClientRect = own.rect; Object.assign(window, { innerHeight: own.high, matchMedia: own.match }); });
after(close);

const frame = async (ms: number) => { now += ms; await act(async () => { const all = [...waits.values()]; waits.clear(); for (const one of all) one(now); }); };
const rest = async () => { for (let i = 0; i < 60 && waits.size; i++) await frame(40); };
const open = async (look = {}, options: Parameters<typeof openHome>[1] = {}) => { const opened = await openHome({ told: { ...load('vatsim-cruise'), look: { panelOpacity: 100, showTips: true, reduceMotion: false, ...look } }, insights: agreed(latest()), history: historyAt() }, { still: false, ...options }); end = opened.end; await rest(); asked = 0; return opened.page; };
const PRESSES = [['value', 'touchdown'], ['value', 'point'], ['part', 'out'], ['value', 'pushback'], ['part', 'air'], ['part', 'air'], ['value', 'speed'], ['part', 'in'], ['value', 'descent'], ['part', 'before']];
const press = async (page: Page, [kind, value]: string[]) => { page.click(page.find(`[data-press="ins.last.${kind}"][value="${value}"]`)); await act(async () => {}); };
const panel = (page: Page) => page.find('[role="tabpanel"]').innerHTML.replace(/ style=""| data-enter="[^"]*"|_r_\w+_/g, '');
const gliding = (page: Page) => page.all('[role="tabpanel"] [style*="px)"], svg.wl-chart circle[style], svg.wl-chart [style*="opacity"]').filter((one) => !one.closest('.wl-digits, .wl-wind-stream, .wl-wind-round')).length;

test('risk 1: ten presses one on the other end in the same page as ten that each came to rest, and the words are the last ones at once', async () => {
  const page = await open(), said: string[] = [];
  let most = 0;
  for (const one of PRESSES) { await press(page, one); said.push(page.text('main')); most = Math.max(most, gliding(page)); await rest(); assert.equal(gliding(page), 0); }
  const slow = panel(page);
  assert.ok(most > 3, `${most} glide`);
  end();
  const quick = await open();
  for (const [i, one] of PRESSES.entries()) { await press(quick, one); assert.equal(quick.text('main'), said[i]); await frame(40); await frame(60); }
  assert.ok(gliding(quick) > 0);
  await rest();
  assert.ok(panel(quick) === slow, 'the same page');
  assert.equal(waits.size, 0, 'no frame is asked for after the end');
});

test('a glide begins where a thing stands, also on the way of another, and what opens is not seen over what lies under it', async () => {
  const page = await open(), notes = () => page.find('[data-v="ins.last.notes"]').getBoundingClientRect().top;
  const first = notes();
  await press(page, ['part', 'air']);
  assert.ok(Math.abs(notes() - first) < 1, `${notes()} and ${first}`);
  await frame(40); await frame(80);
  const way = notes(), inside = page.find('[data-v="ins.last.inside"]'), cut = Number(/clip-path: inset\(\S+ \S+ ([\d.]+)px/.exec(inside.getAttribute('style')!)![1]), box = inside.getBoundingClientRect();
  assert.ok(way > first + 10, `${way}`);
  assert.ok(cut > 0 && box.bottom - cut <= way, `${box.bottom - cut} over ${way}`);
  await press(page, ['value', 'touchdown']);
  assert.ok(Math.abs(notes() - way) < 1, `${notes()} and ${way}`);
});

test('the aircraft flies along the line after a press, and is there at once by a key', async () => {
  const page = await open(), at = () => (page.find('.wl-evening-slip__aircraft').getAttribute('transform')!.match(/-?[\d.]+/g)!).slice(0, 2).map(Number), minute = () => page.find('[data-aircraft]').getAttribute('data-aircraft');
  await press(page, ['value', 'pushback']);
  await rest();
  const from = at(), seen: number[][] = [];
  await press(page, ['value', 'touchdown']);
  assert.equal(minute(), '179');
  assert.deepEqual(at(), from);
  for (let i = 0; i < 30 && waits.size; i++) { await frame(40); seen.push(at()); }
  assert.ok(seen.every(([x], i) => !i || x >= seen[i - 1][0]) && seen.at(-1)![0] > from[0] + 300, `${seen}`);
  assert.ok(Math.min(...seen.map(([, y]) => y)) < from[1] - 100, 'over the top of the way');
  asked = 0;
  act(() => page.find('[data-press="ins.last.move"]').focus());
  page.key('Home');
  assert.deepEqual([minute(), at(), asked], ['0', [expected(page), from[1]], 0]);
});
const expected = (page: Page) => Number(page.find('.wl-evening-slip__now-at').getAttribute('cx'));

test('risk 3: with "Movement: Less" and with reduced motion no frame is asked for and nothing is on its way', async () => {
  for (const [reduceMotion, windows] of [[true, false], [false, true]]) {
    Object.assign(window, { matchMedia: (query: string) => ({ matches: windows && query.includes('reduced-motion'), addEventListener() {}, removeEventListener() {} }) });
    const page = await open({ reduceMotion });
    assert.equal(document.documentElement.getAttribute('data-wl-motion'), 'still');
    for (const one of PRESSES) { await press(page, one); assert.deepEqual([asked, gliding(page)], [0, 0], `${one}`); }
    end();
  }
});

const notesOf = (page: Page) => page.find('[data-v="ins.last.notes"]').getBoundingClientRect().top;
/** The page with its minutes still on the way. */
async function late() {
  let answer = (_: FlightMoments) => {};
  const page = await open({}, { moments: () => new Promise((ok) => { answer = ok; }) }), main = page.find('main');
  Object.defineProperty(main, 'scrollTop', { configurable: true, get: () => scroll, set: (to: number) => { scroll = to; } });
  return { page, main, tell: () => act(async () => answer(momentsOf(agreed(latest()).home.latest!))) };
}

test('nothing moves away from under a finger that lies down, and it goes on when the finger is up', async () => {
  const page = await open();
  await press(page, ['part', 'air']);
  await rest();
  await press(page, ['part', 'stand']);
  await frame(40); await frame(80);
  const way = notesOf(page);
  act(() => { page.find('[data-v="ins.last.notes"]').dispatchEvent(new window.MouseEvent('pointerdown', { bubbles: true })); });
  await rest();
  assert.ok(gliding(page) > 0 && notesOf(page) === way, `${notesOf(page)} and ${way}`);
  act(() => { window.dispatchEvent(new window.MouseEvent('pointerup')); });
  await rest();
  assert.equal(gliding(page), 0);
});

test('a point that is on its way goes on from where it is', async () => {
  const page = await open(), at = () => new Map(page.all('svg.wl-chart circle[style]').filter((one) => one.getAttribute('style')!.includes('cy')).map((one) => [one as Element, parseFloat(one.style.getPropertyValue('cy'))]));
  await press(page, ['value', 'touchdown']);
  await rest();
  await press(page, ['value', 'point']);
  await frame(40); await frame(80);
  const way = at(), to = new Map([...way.keys()].map((one) => [one, Number(one.getAttribute('cy'))]));
  assert.ok([...way].filter(([one, y]) => Math.abs(y - to.get(one)!) > 3).length > 3, 'some are far from their end');
  await press(page, ['value', 'centreline']);
  const next = at(), both = [...way].filter(([one]) => next.has(one));
  assert.ok(both.length > 3 && both.every(([one, y]) => Math.abs(next.get(one)! - y) < 0.5), `${both.map(([one, y]) => [y, next.get(one)])}`);
});

test('risk 4: where the pilot has scrolled before an answer comes, the page glides from where it stands then', async () => {
  const { page, main, tell } = await late(), head = page.find('.wl-page-insights__landing');
  await press(page, ['value', 'touchdown']);
  await rest();
  scroll = 100;
  main.dispatchEvent(new window.Event('scroll'));
  const [above, below] = [head.getBoundingClientRect().top, notesOf(page)];
  await tell();
  assert.ok(gliding(page) > 0);
  assert.deepEqual([head.getBoundingClientRect().top, notesOf(page)].map(Math.round), [above, below].map(Math.round));
});

test('risk 4: an answer that comes long after its press is drawn at once', async () => {
  const { page, tell } = await late(), real = performance.now;
  await press(page, ['value', 'touchdown']);
  await rest();
  asked = 0;
  performance.now = () => real.call(performance) + 2500;
  try { await tell(); } finally { performance.now = real; }
  assert.ok(page.all('[data-press="ins.last.move"]').length > 0, 'the minutes are there');
  assert.deepEqual([gliding(page), asked], [0, 0]);
});

test('a drag along the line moves the aircraft and all with it at once', async () => {
  const page = await open(), line = page.find('[data-press="ins.last.move"]');
  const send = (type: string, x: number) => { const e = new window.MouseEvent(type, { bubbles: true, clientX: x, buttons: type === 'pointerup' ? 0 : 1 }); Object.defineProperties(e, { pointerType: { value: 'mouse' }, pointerId: { value: 1 } }); line.dispatchEvent(e); };
  const at = () => Number(page.find('.wl-evening-slip__aircraft').getAttribute('transform')!.match(/-?[\d.]+/)![0]);
  await press(page, ['value', 'pushback']);
  await rest();
  const from = page.find('[data-aircraft]').getAttribute('data-aircraft');
  asked = 0;
  await act(async () => { send('pointerdown', 70); send('pointermove', 80); });
  const to = page.find('[data-aircraft]').getAttribute('data-aircraft');
  assert.notEqual(to, from);
  assert.deepEqual([at(), gliding(page), asked], [expected(page), 0, 0]);
  await act(async () => { send('pointerup', 80); send('pointerdown', 80); });
});

test('another size of the window, and leaving the page, end what is on its way', async () => {
  const page = await open();
  await press(page, ['part', 'air']);
  await frame(40);
  assert.ok(gliding(page) > 0);
  act(() => { window.dispatchEvent(new window.Event('resize')); });
  assert.equal(gliding(page), 0);
  await press(page, ['part', 'stand']);
  await frame(40);
  assert.ok(gliding(page) > 0);
  const was = page.find('[role="tabpanel"]');
  end();
  assert.deepEqual([waits.size, was.querySelectorAll('[style*="clip-path"], [data-v][style*="translateY"]').length], [0, 0]);
});

test('the globe turns itself and the tails of the winds stand at once, while the points beside them glide', async () => {
  const [{ useGlides }, { Globe }, { WindRose }] = [await source('/src/ui/lib/glide.ts'), await source('/src/ui/data/Globe.tsx'), await source('/src/ui/weather/WindRose.tsx')], pick = { value: '', press: 'example', onPick() {} };
  const places = [['XEXA', 42.7, 23.4], ['XEXB', 50.9, 7.1]].map(([code, lat, lon]) => ({ code, name: code, lat, lon, visits: 3, figure: '' })), globe = { places, routes: [{ a: 'XEXA', b: 'XEXB', flights: 1, figure: '' }], head: ['', ''], label: 'globe', keys: '', said: '', larger: '', smaller: '', press: { turn: 'a', larger: 'b', smaller: 'c' }, onChoose() {} };
  const winds = (by: number) => [0, 1, 2].map((i) => rose(i, -9 - by - i, 6 + i));
  function Both() {
    const place = useRef<HTMLDivElement>(null), [next, go] = useState(false);
    useGlides(place);
    return h('div', { role: 'tabpanel', ref: place }, h('button', { id: 'next', onClick: () => go(true) }), h(WindRose, { ...WINDS_AT, landings: winds(next ? 3 : 0), pick }), h(Globe, { ...globe, value: next ? 'XEXB' : 'XEXA' }));
  }
  const place = document.body.appendChild(document.createElement('div')), root = createRoot(place), styled = (what: string) => place.querySelectorAll(`svg.wl-chart ${what}[style]`).length;
  end = () => { act(() => root.unmount()); place.remove(); };
  act(() => root.render(h(Both)));
  await rest();
  const land = () => place.querySelector('.wl-globe__land')!.getAttribute('d'), tails = () => place.querySelector('.wl-runway-view__across')!.getAttribute('d'), was = [land(), tails()];
  await act(async () => { place.querySelector<HTMLElement>('#next')!.click(); });
  await frame(40); await frame(80);
  assert.ok(land() !== was[0] && tails() !== was[1] && styled('.wl-chart__dot') > 0);
  assert.deepEqual([styled('.wl-globe__sight .wl-globe__land') + styled('.wl-globe__sight .wl-globe__place'), styled('.wl-runway-view__across')], [0, 0]);
});
