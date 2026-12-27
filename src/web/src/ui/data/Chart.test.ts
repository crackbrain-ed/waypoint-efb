import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import type { Box } from '../lib/chart.ts';

const Chart = await part('data/Chart');
interface Data { days: { id: string; name: string; rate: number | null }[] }
const DATA: Data = { days: [['a', '1 Nov', 180], ['b', '2 Nov', null], ['c', '3 Nov', 0]].map(([id, name, rate]) => ({ id, name, rate })) as Data['days'] };
const copy = (data: Data): Data => JSON.parse(JSON.stringify(data));
/** Counts what is drawn, and keeps the room it was given. */
function counted() {
  const rooms: Box[] = [];
  return { rooms, draw: ({ days }: Data, box: Box) => { rooms.push(box); return days.map((d) => h('text', { key: d.id }, d.name)); } };
}
const table = ({ days }: Data) => ({ head: ['Day', 'Rate'], rows: days.map((d) => ({ id: d.id, cells: [d.name, d.rate === null ? 'Not recorded' : `${d.rate} ft/min`] })) });
const frame = (more = {}) => ({ label: 'Your last landings', data: DATA, draw: counted().draw, table, ...more });
const key = (on: Element, name: string) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
/** What every element says its width is, for one test. */
async function wide(width: number, what: (set: (width: number) => void) => void | Promise<void>) {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
  try { await what((next) => { width = next; }); } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
}

test('risk 1: a chart has a name and a table with the values of its points', () => {
  const { place, find } = draw(h(Chart, frame()));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), 'Your last landings');
  assert.equal(find('svg.wl-chart').getAttribute('aria-hidden'), 'true');
  assert.equal(find('caption').textContent, 'Your last landings');
  assert.deepEqual([...place.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent)), [['Day', 'Rate'], ['1 Nov', '180 ft/min'], ['2 Nov', 'Not recorded'], ['3 Nov', '0 ft/min']]);
  assert.equal(place.querySelectorAll('tbody th[scope="row"]').length, 3);
});

test('risk 1: the chosen point moves by keys and is said', () => {
  let value = 'c';
  const opened: string[] = [], of = ({ days }: Data) => days.map((d) => ({ id: d.id, name: d.name, said: `${d.name} is chosen.` }));
  const at = () => h(Chart, frame({ pick: { of, value, press: 'example', onPick: (id: string) => { value = id; again(at()); }, onOpen: (id: string) => opened.push(id) } }));
  const { find, again } = draw(at()), chart = find('[role="slider"]'), said = () => [value, chart.getAttribute('aria-valuetext'), chart.getAttribute('aria-valuenow'), find('[role="status"]').textContent];
  assert.equal(chart.tabIndex, 0);
  key(chart, 'ArrowLeft');
  assert.deepEqual(said(), ['b', '2 Nov', '2', '2 Nov is chosen.']);
  key(chart, 'Home');
  assert.equal(value, 'a');
  key(chart, 'End');
  key(chart, 'Enter');
  assert.deepEqual([value, opened], ['c', ['c']]);
});

test('risk 4: a name with markup in it shows as typed, in the drawing and in the table', () => {
  const bad = '<script>x()</script><img src=x onerror=y()>', data = { days: [{ id: 'a', name: bad, rate: 1 }] }, { place, find } = draw(h(Chart, frame({ data, label: bad, signs: [{ kind: 'in', text: bad }] })));
  assert.equal(place.querySelector('script, img'), null);
  assert.deepEqual([find('svg.wl-chart text'), find('tbody th'), find('.wl-chart__sign'), find('caption')].map((e) => e.textContent), [bad, bad, bad, bad]);
});

test('risk 5: it draws once for each change of the data and of the width, and never for a snapshot with the same values', async () => {
  await wide(800, (set) => {
    const { rooms, draw: drawing } = counted(), at = (data: Data, more = {}) => h(Chart, frame({ data, draw: drawing, ...more })), { again } = draw(at(DATA));
    assert.deepEqual(rooms.map((r) => r.width), [800]);
    for (let i = 0; i < 5; i++) again(at(copy(DATA)));
    again(at(DATA, { label: 'Another name' }));
    assert.equal(rooms.length, 1);
    const resized = () => act(() => { window.dispatchEvent(new window.Event('resize')); });
    resized();
    assert.equal(rooms.length, 1);
    set(390);
    resized();
    resized();
    assert.deepEqual(rooms.map((r) => [r.width, r.height]), [[800, 220], [390, 180]]);
    again(at({ days: DATA.days.slice(1) }));
    assert.equal(rooms.length, 3);
  });
});

test('risk 5: where the browser tells of sizes there is one observer for all charts, and it lets go of one that has left', async () => {
  const seen = new Set<Element>();
  let made = 0, tell = (_: Element) => {};
  class Observer {
    constructor(changed: (found: { target: Element }[]) => void) { made++; tell = (target) => changed([{ target }]); }
    observe(place: Element) { seen.add(place); }
    unobserve(place: Element) { seen.delete(place); }
  }
  Object.assign(globalThis, { ResizeObserver: Observer });
  try {
    await wide(800, (set) => {
      const { rooms, draw: drawing } = counted(), { again, find } = draw(h('div', null, h(Chart, frame({ draw: drawing })), h(Chart, frame())));
      assert.deepEqual([made, seen.size], [1, 2]);
      set(600);
      act(() => tell(find('.wl-chart__place')));
      assert.deepEqual(rooms.map((r) => r.width), [800, 600]);
      again(null);
      assert.equal(seen.size, 0);
    });
  } finally { Reflect.deleteProperty(globalThis, 'ResizeObserver'); }
});

test('under 560 px the drawing, the table and the keys all have the short form', async () => {
  const short = ({ days }: Data) => ({ days: days.slice(-2) }), pick = { of: ({ days }: Data) => days.map((d) => ({ ...d, said: d.name })), value: 'c', press: 'example', onPick: () => {} };
  for (const [width, many] of [[559, 2], [560, 3]]) await wide(width, () => {
    const { place, find } = draw(h(Chart, frame({ short, pick })));
    assert.deepEqual([place.querySelectorAll('svg.wl-chart text').length, place.querySelectorAll('tbody tr').length, find('[role="slider"]').getAttribute('aria-valuemax')], [many, many, `${many}`], `${width}`);
  });
});

test('with nothing to draw its words stand there, and no drawing, table or key', () => {
  const { rooms, draw: drawing } = counted(), { place } = draw(h(Chart, frame({ draw: drawing, empty: 'Your first landing shows here.' })));
  assert.deepEqual([place.textContent, place.querySelector('svg, table'), rooms.length], ['Your first landing shows here.', null, 0]);
});

test('a line draws itself once: after it has entered, a new drawing does not start it again', () => {
  const at = (data: Data) => h(Chart, frame({ data })), { find, again } = draw(at(DATA)), svg = find('svg.wl-chart');
  assert.ok(svg.hasAttribute('data-enter'));
  // jsdom has no animations, so React waits for the event by its older name.
  act(() => { svg.dispatchEvent(new window.Event('webkitAnimationEnd', { bubbles: true })); });
  assert.ok(!svg.hasAttribute('data-enter'));
  again(at({ days: DATA.days.slice(1) }));
  assert.ok(!find('svg.wl-chart').hasAttribute('data-enter'));
});

test('with less movement a line stands there at once, and does not draw itself when movement comes back', () => {
  const root = window.document.documentElement;
  root.setAttribute('data-wl-motion', 'still');
  try {
    const { find, again } = draw(h(Chart, frame()));
    assert.ok(!find('svg.wl-chart').hasAttribute('data-enter'));
    root.removeAttribute('data-wl-motion');
    again(h(Chart, frame({ label: 'Another name' })));
    assert.ok(!find('svg.wl-chart').hasAttribute('data-enter'));
  } finally { root.removeAttribute('data-wl-motion'); }
});

test('without an observer the width is read again with every drawing of the page', async () => {
  await wide(0, (set) => {
    const { rooms, draw: drawing } = counted(), at = (hidden: boolean) => h('div', { hidden }, h(Chart, frame({ draw: drawing }))), { again } = draw(at(true));
    set(900);
    again(at(false));
    assert.equal(rooms.at(-1)!.width, 900);
    // Its column has become narrower: no window has changed.
    set(420);
    again(at(false));
    assert.equal(rooms.at(-1)!.width, 420);
    const many = rooms.length;
    again(at(false));
    assert.equal(rooms.length, many);
  });
});

test('a width that is another one after each drawing makes no loop', () => {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!, { rooms, draw: drawing } = counted(), at = () => h(Chart, frame({ draw: drawing }));
  const { again } = draw(at());
  // As with a scroll bar that comes and goes with the drawing.
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => (rooms.length % 2 ? 640 : 655) });
  try {
    const many = rooms.length;
    again(at());
    assert.ok(rooms.length - many <= 1, `${rooms.length - many} drawings`);
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});

/** A chart of three days in a room of 300 px, with 60 px of words beside its plot: a day is 80 px wide. */
function pressed() {
  let value = 'c';
  const opened: string[] = [], of = ({ days }: Data) => days.map((d) => ({ id: d.id, name: d.name, said: d.name })), edges = () => ({ left: 60 });
  const at = () => h(Chart, frame({ edges, pick: { of, value, press: 'example', onPick: (id: string) => { value = id; again(at()); }, onOpen: (id: string) => opened.push(id) } }));
  const { find, again } = draw(at()), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 0, width: 300 }) as DOMRect;
  const tell = (type: string, x: number, pointerType = 'touch') => act(() => { chart.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: x }), { pointerType })); });
  const press = (x: number, ...way: number[]) => { tell('pointerdown', x); way.forEach((to) => tell('pointermove', to)); const last = way.at(-1) ?? x; tell('pointerup', last); tell('click', last); };
  return { chart, tell, press, now: () => [value, opened.join()] };
}

test('a finger: the first tap on a flight chooses it, the second one opens it', async () => {
  await wide(300, () => {
    const { press, now, chart } = pressed();
    press(260);
    assert.deepEqual(now(), ['c', ''], 'chosen from the start: a tap to look at it does not leave the chart');
    press(100);
    assert.deepEqual(now(), ['a', '']);
    press(180);
    assert.deepEqual(now(), ['b', '']);
    press(185, 187);
    assert.deepEqual(now(), ['b', 'b']);
    // What a key has chosen is opened by one press, as by Enter.
    key(chart, 'ArrowLeft');
    press(100);
    assert.deepEqual(now(), ['a', 'b,a']);
  });
});

test('a mouse on its way over the chart chooses and opens nothing; one click opens the flight it shows', async () => {
  await wide(300, () => {
    const { tell, now } = pressed();
    tell('pointermove', 180, 'mouse');
    assert.deepEqual(now(), ['b', '']);
    tell('pointerdown', 180, 'mouse');
    tell('click', 180, 'mouse');
    assert.deepEqual(now(), ['b', 'b']);
  });
});

test('a drag along the chart chooses and never opens, also when it ends where it began or is taken over by the page', async () => {
  await wide(300, () => {
    const { press, tell, now } = pressed();
    press(260, 180, 100);
    assert.deepEqual(now(), ['a', '']);
    press(100, 180, 100);
    assert.deepEqual(now(), ['a', '']);
    press(70, 90, 110);
    assert.deepEqual(now(), ['a', '']);
    tell('pointerdown', 100);
    tell('pointercancel', 100);
    tell('click', 100);
    assert.deepEqual(now(), ['a', '']);
  });
});

test('a press beside the plot, on the words there, chooses the nearest and opens nothing', async () => {
  await wide(300, () => {
    const { press, now } = pressed();
    press(20);
    press(20);
    press(20);
    assert.deepEqual(now(), ['a', '']);
  });
});

/** Three days where only a press chooses, each 80 px wide behind 60 px of words. */
function onlyPressed(more = {}) {
  let value = 'c';
  const opened: string[] = [], of = ({ days }: Data) => days.map((d) => ({ id: d.id, name: d.name, said: `${d.name} is chosen.` })), edges = () => ({ left: 60 });
  const at = () => h(Chart, frame({ edges, height: () => 20, signs: [{ kind: 'in', text: 'a day' }], pick: { of, value, press: 'example', pressed: true, open: { text: 'Open this flight', press: 'example.open' }, onPick: (id: string) => { value = id; again(at()); }, onOpen: (id: string) => opened.push(id), ...more } }));
  const { find, place, again } = draw(at()), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 0, top: 0, width: 300 }) as DOMRect;
  const tell = (type: string, x: number, pointerType = 'mouse', buttons = 0) => act(() => { chart.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: x, buttons }), { pointerType })); });
  const press = (x: number, pointerType?: string) => { tell('pointerdown', x, pointerType, 1); tell('pointerup', x, pointerType); tell('click', x, pointerType); };
  return { chart, find, place, tell, press, now: () => [value, opened.join()] };
}

test('where only a press chooses, the mouse on its way does nothing, and the second press on a point opens it for the mouse and the finger', async () => {
  await wide(300, () => {
    for (const pointer of ['mouse', 'touch']) {
      const { tell, press, now } = onlyPressed();
      for (const hovering of ['mouse', 'pen']) tell('pointermove', 100, hovering);
      assert.deepEqual(now(), ['c', '']);
      press(260, pointer);
      assert.deepEqual(now(), ['c', ''], 'chosen from the start: the first press opens nothing');
      press(100, pointer);
      assert.deepEqual(now(), ['a', '']);
      press(100, pointer);
      assert.deepEqual(now(), ['a', 'a']);
      // Held down it goes along.
      tell('pointerdown', 100, 'mouse', 1);
      tell('pointermove', 180, 'mouse', 1);
      assert.deepEqual(now(), ['b', 'a']);
    }
  });
});

test('one stop for the keyboard: all arrows, Home and End move, the words are read out, and the way on stands under the drawing', () => {
  const { chart, find, place, now } = onlyPressed(), said = () => find('.wl-chart__on [role="status"]').textContent;
  assert.equal(place.querySelectorAll('[tabindex="0"]').length, 1);
  for (const [name, wanted] of [['ArrowDown', 'b'], ['ArrowLeft', 'a'], ['ArrowUp', 'b'], ['ArrowRight', 'c'], ['Home', 'a'], ['End', 'c'], ['PageUp', 'c']]) {
    key(chart, name);
    assert.equal(now()[0], wanted, name);
  }
  assert.deepEqual([said(), chart.getAttribute('aria-valuetext'), place.querySelectorAll('[role="status"]').length], ['3 Nov is chosen.', '3 Nov', 1]);
  assert.ok(chart.nextElementSibling === find('.wl-chart__on'), 'right under the drawing, before the key');
  const way = find('[data-press="example.open"]');
  assert.equal(way.textContent, 'Open this flight');
  act(() => { way.dispatchEvent(new window.MouseEvent('click', { bubbles: true })); });
  key(chart, 'Enter');
  assert.deepEqual(now(), ['c', 'c,c']);
});

test('a page puts its own way on under the drawing, for the one that is chosen', () => {
  const { chart, find, place } = onlyPressed({ open: undefined, onOpen: undefined, way: (id: string) => h('a', { href: '#' }, `the flights of ${id}`) });
  key(chart, 'Home');
  assert.deepEqual([find('.wl-chart__on a').textContent, place.querySelector('.wl-chart__on button')], ['the flights of a', null]);
});

test('a drawing to pick from is never lower than a finger needs, and a choice it does not show gives way to the newest', () => {
  assert.equal((onlyPressed().find('svg.wl-chart') as HTMLElement).style.height, '44px');
  const { find } = onlyPressed({ value: 'gone' });
  assert.deepEqual([find('[role="status"]').textContent, find('[role="slider"]').getAttribute('aria-valuenow')], ['3 Nov is chosen.', '3']);
  assert.equal((draw(h(Chart, frame({ height: () => 20 }))).find('svg.wl-chart') as HTMLElement).style.height, '20px');
});
