import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const Globe = await part('data/Globe');
/** The frames of the page, given one after another. */
let waiting = new Map<number, (now: number) => void>(), asked = 0, now = 1000;
Object.assign(globalThis, { requestAnimationFrame: (f: (now: number) => void) => { waiting.set(++asked, f); return asked; }, cancelAnimationFrame: (id: number) => waiting.delete(id) });
const tick = (ms = 16) => act(() => { now += ms; const all = [...waiting.values()]; waiting = new Map(); all.forEach((f) => f(now)); });
/** Every frame until it stands still. */
const rest = () => { let n = 0; while (waiting.size && n < 500) { tick(); n++; } assert.ok(n < 500, 'it comes to rest'); return n; };
const root = window.document.documentElement;
afterEach(() => root.removeAttribute('data-wl-motion'));

const place = (code: string, lat: number | null, lon: number | null, visits: number) => ({ code, name: `Example ${code}`, lat, lon, visits, figure: `${visits} visits` });
const PLACES = [place('XEXA', 42.7, 23.4, 12), place('XEXB', 50.9, 7.1, 7), place('XEXE', 25.3, 55.4, 3), place('XEXG', null, null, 1), place('XEXH', -37, -175, 1)];
const ROUTES = [{ a: 'XEXA', b: 'XEXB', flights: 12, figure: '12 flights' }, { a: 'XEXA', b: 'XEXG', flights: 2, figure: '2 flights' }, { a: 'XEXB', b: 'XEXB', flights: 1, figure: '1 flight' }];
const frame = { places: PLACES, routes: ROUTES, value: 'XEXA', head: ['Airport', 'Flown'], label: 'A globe with your airports', keys: 'Arrows turn it.', said: 'XEXA: 12 visits.', larger: 'Closer', smaller: 'Further away', press: { turn: 'turn', larger: 'more', smaller: 'less' }, onChoose: () => {} };

/** A globe with the list that belongs to it, as a page has it. */
function page(more: Record<string, unknown> = {}) {
  let value = 'XEXA', asks = 0;
  const chosen: string[] = [], opened: string[] = [];
  const choose = (code: string) => { chosen.push(code); value = code; again(at()); };
  const at = () => h('div', null, h(Globe, { ...frame, value, asked: asks, said: `${value} is chosen.`, onChoose: choose, onOpen: (code: string) => opened.push(code), ...more }),
    ...PLACES.map((p) => h('button', { key: p.code, 'data-row': p.code, onClick: () => { asks++; choose(p.code); } }, p.code)));
  const { place: all, find, again } = draw(at()), globe = find('[role="application"]');
  globe.getBoundingClientRect = () => ({ left: 0, top: 0, width: 700, height: 470 }) as DOMRect;
  const key = (name: string, extra = {}) => { const e = new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true, ...extra }); act(() => { globe.dispatchEvent(e); }); return e.defaultPrevented; };
  const pointer = (type: string, x: number, y: number, how = 'mouse', id = 1) => { const e = new window.MouseEvent(type, { bubbles: true, clientX: x, clientY: y }); Object.assign(e, { pointerId: id, pointerType: how }); act(() => { globe.dispatchEvent(e); }); };
  const tap = (x: number, y: number, how = 'mouse') => ['pointerdown', 'pointerup', 'click'].forEach((type) => pointer(type, x, y, how));
  /** Where the points stand: the place of each by its name beside it. */
  const spots = () => [...all.querySelectorAll('.wl-globe__place')].map((c) => ({ x: Number(c.getAttribute('cx')), y: Number(c.getAttribute('cy')), chosen: c.hasAttribute('data-chosen') }));
  return { all, find, again, globe, key, pointer, tap, spots, chosen, opened, land: () => find('.wl-globe__land').getAttribute('d'), sea: () => Number(find('.wl-globe__sea').getAttribute('r')), middle: () => spots().some((s) => s.chosen && Math.hypot(s.x - 350, s.y - 235) < 1), said: () => find('[role="status"]').textContent };
}

test('risk 2: one stop with a name and its keys; every airport and route stands in the table, also what is not drawn', () => {
  const { all, globe, spots, said } = page();
  assert.equal(globe.tabIndex, 0);
  assert.equal(globe.getAttribute('aria-label'), 'A globe with your airports');
  assert.equal(window.document.getElementById(globe.getAttribute('aria-describedby')!)!.textContent, 'Arrows turn it.');
  assert.equal(all.querySelectorAll('[tabindex]').length, 1);
  assert.equal(said(), 'XEXA is chosen.');
  assert.deepEqual([...all.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent)), [['Airport', 'Flown'], ['XEXA, Example XEXA', '12 visits'], ['XEXB, Example XEXB', '7 visits'], ['XEXE, Example XEXE', '3 visits'],
    ['XEXG, Example XEXG', '1 visits'], ['XEXH, Example XEXH', '1 visits'], ['XEXA, XEXB', '12 flights'], ['XEXA, XEXG', '2 flights'], ['XEXB', '1 flight']]);
  assert.equal(spots().length, 3);
});

test('risk 2: the arrows turn it by 10 degrees, plus and minus change its size between two limits', () => {
  const g = page(), first = g.land(), size = g.sea();
  assert.equal(g.key('ArrowRight'), true);
  rest();
  assert.notEqual(g.land(), first);
  g.key('ArrowLeft');
  rest();
  assert.equal(g.land(), first);
  // Three presses in a row go three times as far, wherever it is on its way.
  for (let i = 0; i < 3; i++) { g.key('ArrowUp'); tick(); tick(); }
  rest();
  const far = g.land();
  for (let i = 0; i < 3; i++) { g.key('ArrowDown'); rest(); }
  assert.equal(g.land(), first);
  assert.notEqual(far, first);
  g.key('+');
  rest();
  assert.ok(Math.abs(g.sea() / size - 1.35) < 0.001);
  g.key('-');
  rest();
  assert.ok(Math.abs(g.sea() - size) < 0.001);
  for (let i = 0; i < 12; i++) { click(g.find('[data-press="more"]')); rest(); }
  assert.ok(Math.abs(g.sea() / size - 6) < 0.001);
  for (let i = 0; i < 12; i++) { click(g.find('[data-press="less"]')); rest(); }
  assert.ok(Math.abs(g.sea() / size - 0.9) < 0.001);
  // The browser keeps its own keys.
  assert.deepEqual([g.key('+', { ctrlKey: true }), g.key('ArrowLeft', { altKey: true }), g.key('a'), g.key('Tab')], [false, false, false, false]);
  assert.equal(g.key('Enter'), true);
  assert.deepEqual(g.opened, ['XEXA']);
});

test('risk 2: a press on a row brings its airport to the middle and says it, and again after it was turned away', () => {
  const g = page();
  assert.equal(g.middle(), false);
  for (const code of ['XEXE', 'XEXH', 'XEXA']) {
    click(g.find(`[data-row="${code}"]`));
    rest();
    assert.deepEqual([g.middle(), g.said()], [true, `${code} is chosen.`]);
  }
  g.key('ArrowLeft');
  rest();
  assert.equal(g.middle(), false);
  click(g.find('[data-row="XEXA"]'));
  rest();
  assert.equal(g.middle(), true);
  // One without a position turns nothing and is said all the same.
  const land = g.land();
  click(g.find('[data-row="XEXG"]'));
  assert.deepEqual([waiting.size, g.land(), g.said()], [0, land, 'XEXG is chosen.']);
});

test('a press on an airport chooses it; the mouse opens the chosen one, a finger with its second tap; a drag only turns', () => {
  const g = page(), other = () => g.spots().find((s) => !s.chosen)!, own = () => g.spots().find((s) => s.chosen)!;
  // A finger chooses first, also what is chosen from the start.
  g.tap(own().x, own().y, 'touch');
  rest();
  assert.deepEqual([g.chosen, g.opened, g.middle()], [[], [], true]);
  g.tap(350, 235, 'touch');
  assert.deepEqual(g.opened, ['XEXA']);
  const to = other();
  g.pointer('pointerdown', to.x, to.y);
  g.pointer('pointermove', to.x + 40, to.y);
  g.pointer('pointerup', to.x + 40, to.y);
  g.pointer('click', to.x + 40, to.y);
  rest();
  assert.deepEqual(g.chosen, []);
  const next = other();
  g.tap(next.x + 3, next.y);
  rest();
  assert.deepEqual([g.chosen.length, g.opened.length, g.middle()], [1, 1, true]);
  g.tap(350, 235);
  assert.deepEqual(g.opened, ['XEXA', g.chosen[0]]);
  g.tap(5, 5);
  assert.deepEqual([g.chosen.length, g.opened.length], [1, 2]);
});

test('on a phone held sideways it leaves room above and below, where a finger moves the page', () => {
  const before = window.innerHeight;
  try {
    window.innerHeight = 390;
    assert.equal(page().find('svg.wl-chart').style.height, '273px');
  } finally { window.innerHeight = before; }
});

test('risk 4: a hundred moves of a finger are drawn once in a frame, and the ground stays under it', () => {
  const g = page();
  click(g.find('[data-row="XEXA"]'));
  rest();
  const before = g.land(), frames = asked;
  g.pointer('pointerdown', 350, 235, 'touch');
  for (let i = 1; i <= 100; i++) g.pointer('pointermove', 350 + i * 0.6, 235 + i * 0.3, 'touch');
  assert.deepEqual([asked - frames, waiting.size, g.land()], [1, 1, before]);
  tick();
  assert.notEqual(g.land(), before);
  const own = g.spots().find((s) => s.chosen)!;
  assert.ok(Math.hypot(own.x - 410, own.y - 265) < 12, `${own.x}, ${own.y}`);
  // A second finger changes nothing, and after the first one is gone nothing turns.
  const land = g.land();
  g.pointer('pointerdown', 10, 10, 'touch', 2);
  g.pointer('pointermove', 90, 90, 'touch', 2);
  g.pointer('pointerup', 410, 265, 'touch');
  g.pointer('pointermove', 90, 90, 'touch');
  assert.deepEqual([waiting.size, g.land()], [0, land]);
});

test('risk 6: with movement off a choice, a key and a button place it at once; nothing ever turns by itself', () => {
  const quiet = page(), frames = asked;
  assert.equal(waiting.size, 0, 'nothing moves when it comes');
  root.setAttribute('data-wl-motion', 'still');
  click(quiet.find('[data-row="XEXE"]'));
  assert.equal(quiet.middle(), true);
  const land = quiet.land(), size = quiet.sea();
  quiet.key('ArrowLeft');
  assert.notEqual(quiet.land(), land);
  click(quiet.find('[data-press="more"]'));
  assert.ok(quiet.sea() > size * 1.3);
  assert.equal(asked, frames, 'no frame was asked for');
  root.removeAttribute('data-wl-motion');
  // With movement it glides, and comes to rest.
  click(quiet.find('[data-row="XEXA"]'));
  assert.equal(quiet.middle(), false);
  assert.ok(rest() > 20);
  assert.equal(quiet.middle(), true);
  // A finger stops it where it is.
  quiet.key('ArrowLeft');
  tick();
  tick();
  quiet.pointer('pointerdown', 5, 5, 'touch');
  assert.equal(waiting.size, 0);
});

test('while it is turned the table is not written again', () => {
  const g = page(), table = g.find('table');
  let changed = 0;
  const watch = new window.MutationObserver((all) => { changed += all.length; });
  watch.observe(table, { subtree: true, childList: true, attributes: true, characterData: true });
  g.key('ArrowLeft');
  rest();
  changed += watch.takeRecords().length;
  assert.equal(changed, 0);
});

test('each kind of point has its own shape, and the key names what is drawn', () => {
  const kinds = [{ code: 'XEXA', kind: 'focus' }, { code: 'XEXB', kind: 'tour' }, { code: 'XEXG', kind: 'event' }], signs = { airport: 'airport', focus: 'focus airport', tour: 'tour', event: 'event', network: 'network', dash: 'its route' };
  const { place: all } = draw(h(Globe, { ...frame, kinds, signs, lines: [{ a: 'XEXA', b: 'XEXE', dash: true, figure: 'Example Crossing' }, { a: 'XEXA', b: 'XEXG', figure: 'Not placed' }] }));
  assert.deepEqual([...all.querySelectorAll('.wl-globe__sight .wl-globe__place')].map((p) => [p.tagName, p.getAttribute('data-kind')]).sort(), [['circle', 'airport'], ['path', 'focus'], ['rect', 'tour']]);
  assert.deepEqual([...all.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['airport', 'focus airport', 'tour', 'its route']);
  assert.ok([...all.querySelectorAll('tr')].some((r) => r.textContent === 'XEXA, XEXEExample Crossing'));
});

test('a name with markup in it shows as typed, and without an airport its words stand there', () => {
  const bad = '<img src=x onerror=y()>', { place: all } = draw(h(Globe, { ...frame, places: [{ ...place('XEXA', 1, 1, 1), code: bad, name: bad }], routes: [], value: bad, said: bad }));
  assert.equal(all.querySelector('img'), null);
  assert.equal(all.querySelector('.wl-globe__word')!.textContent, bad);
  const none = draw(h(Globe, { ...frame, places: [], routes: [], empty: 'Your first landing puts an airport here.' })).place;
  assert.equal(none.textContent, 'Your first landing puts an airport here.');
  assert.equal(none.querySelector('button, svg'), null);
});

test('airports that come later move a globe that nobody has turned, and leave one that was', () => {
  const at = (places: unknown[]) => h(Globe, { ...frame, places, routes: [] }), one = draw(at([PLACES[0]])), land = () => one.find('.wl-globe__land').getAttribute('d'), before = land();
  one.again(at([PLACES[0], PLACES[4]]));
  one.again(at([PLACES[4]]));
  const other = land();
  assert.notEqual(other, before);
  root.setAttribute('data-wl-motion', 'still');
  act(() => { one.find('[role="application"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true })); });
  const turned = land();
  one.again(at([PLACES[0]]));
  assert.equal(land(), turned);
});
