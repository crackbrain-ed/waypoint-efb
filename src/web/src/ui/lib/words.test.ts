// Where the words are, and when they are looked for. scripts/behindWords.mjs looks at the same in a real browser, by its pixels.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { window } from '../../testing/ui.ts';
import { watchWords, wordsIn } from './words.ts';

const { document } = window, proto = window.Element.prototype;
/** jsdom lays nothing out: each element has the place its data-at gives, and a text that of what it stands in. */
const placeOf = (one: Element | null) => { const [left, top, width, height] = (one?.closest('[data-at]')?.getAttribute('data-at') ?? '0 0 0 0').split(' ').map(Number); return new window.DOMRect(left, top, width, height); };
Object.assign(proto, { getBoundingClientRect(this: Element) { return this.hasAttribute('data-at') ? placeOf(this) : new window.DOMRect(0, 0, 0, 0); } });
Object.assign(window.Range.prototype, { getBoundingClientRect(this: Range) { return placeOf(this.startContainer.parentElement); } });
for (const [name, from] of [['scrollHeight', 'data-high'], ['scrollWidth', 'data-wide']] as const) Object.defineProperty(proto, name, { configurable: true, get(this: Element) { return Number(this.getAttribute(from) ?? 0); } });
for (const [name, i] of [['clientWidth', 2], ['clientHeight', 3]] as const) Object.defineProperty(proto, name, { configurable: true, get(this: Element) { return this.hasAttribute('data-high') || this.hasAttribute('data-wide') ? Number(this.getAttribute('data-at')!.split(' ')[i]) : 0; } });

const observers: { told: () => void; on: Set<Element>; fires: boolean }[] = [];
Object.assign(globalThis, {
  MutationObserver: window.MutationObserver,
  ResizeObserver: class { at: (typeof observers)[number]; constructor(told: () => void) { observers.push(this.at = { told, on: new Set(), fires: false }); } observe(one: Element) { this.at.on.add(one); this.at.fires = true; } unobserve(one: Element) { this.at.on.delete(one); } disconnect() { this.at.on.clear(); this.at.fires = false; } },
});
/** The end of a frame, as the browser has it: what changed is told of, then the sizes, then it is drawn. */
const frame = async () => { await new Promise((ok) => { setTimeout(ok, 0); }); for (const one of observers) if (one.fires) { one.fires = false; one.told(); } };
afterEach(() => { observers.length = 0; });

const page = (inside: string) => {
  document.body.innerHTML = `<div class="wl-app-shell" data-at="0 0 1000 800"><div class="wl-sky-ground"><canvas data-at="0 0 1000 800"></canvas></div>${inside}</div>`;
  const root = document.querySelector('.wl-app-shell')!, ground = root.firstElementChild!;
  return { root, ground, words: () => wordsIn(root, ground).map(({ left, top, right, bottom }) => [left, top, right, bottom]) };
};

test('F8.3: text, fields, drawings and marks without words count; what is only heard and the drawn weather do not', () => {
  const { words } = page(`<p data-at="10 10 100 20">Boarding</p><p data-at="1 1 9 9">  </p><span class="wl-said" data-at="5 5 50 50">heard</span>
    <div class="wl-app-shell__pictures"><svg data-at="0 500 1000 300"></svg></div><input data-at="10 40 200 44"><svg data-at="300 10 200 100"><text data-at="0 0 1 1">x</text></svg><i data-at="600 10 90 6"></i>`);
  assert.deepEqual(words(), [[10, 10, 110, 30], [10, 40, 210, 84], [300, 10, 500, 110], [600, 10, 690, 16]]);
});

test('a sign has the room of one that turns, so that it stands the same at every moment', () => {
  const { words } = page('<svg data-at="100 100 18 18"></svg><svg data-at="96 296 26 26"></svg><svg data-at="200 100 36 36"></svg>');
  assert.deepEqual(words(), [[92, 92, 126, 126], [92, 292, 126, 326], [192.5, 92.5, 243.5, 143.5]]);
});

test('the line counts along its path and not as one box, with what stands on it and the room of its glide', () => {
  const { words } = page(`<svg class="wl-line" data-at="0 300 1000 200"><path class="wl-line__path" d="M0 100L500 50L1000 100"></path><g><circle data-at="300 340 30 30"></circle><g class="wl-conditions" data-at="0 0 900 90"></g></g>
    <g><circle class="wl-line-activity__dot" data-at="1 1 9 9"></circle></g><g class="wl-aircraft" data-at="500 330 80 30"><path data-at="0 0 5 5" d="M0 0"></path></g><svg class="wl-wind-arrow" x="100" y="20" width="40" height="40" data-at="0 0 999 999"></svg></svg>`);
  assert.deepEqual(words(), [[0, 342, 508, 408], [492, 342, 1000, 408], [292, 332, 338, 378], [492, 322, 588, 368], [92, 312, 148, 368]]);
});

test('risk 2: what scrolls counts at every place it can be scrolled to, cut off where its place ends: scrolling changes nothing', () => {
  const inside = (by: number) => `<main style="overflow-y: auto; overflow-x: hidden" data-at="100 100 800 400" data-high="600"><p data-at="120 ${450 - by} 300 20">Low</p><p data-at="700 ${680 - by} 300 20">Under the edge</p></main>`;
  const first = page(inside(0)).words();
  assert.deepEqual(first, [[120, 250, 420, 470], [700, 480, 900, 500]]);
  const later = page(inside(150));
  later.root.querySelector('main')!.scrollTop = 150;
  assert.deepEqual(later.words(), first);
});

test('what stands outside of a box that cuts it off is not there', () => {
  assert.deepEqual(page('<span style="overflow: hidden" data-at="10 10 20 30" data-high="300"><b data-at="10 -50 20 30">4</b><b data-at="10 10 20 30">5</b></span>').words(), [[10, 10, 30, 40]]);
});

test('risk 5: it is looked at once when it opens, once in a frame however much changes, and never while nothing changes', async () => {
  const { root, ground } = page('<p data-at="10 10 100 20">Boarding</p>'), text = root.querySelector('p')!;
  let told = 0;
  const end = watchWords(root, ground, () => { told++; });
  await frame();
  assert.equal(told, 1);
  for (let i = 0; i < 5; i++) await frame();
  assert.equal(told, 1, 'nothing changed');
  for (let i = 0; i < 20; i++) { text.textContent = `${i}`; await Promise.resolve(); }
  await frame();
  assert.equal(told, 2, 'twenty changes');
  root.append(document.createElement('b'));
  await frame();
  text.setAttribute('class', 'other');
  await frame();
  assert.equal(told, 4, 'something new, and another style');
  ground.setAttribute('style', 'opacity: 1');
  ground.append(document.createElement('i'));
  await frame();
  assert.equal(told, 4, 'the ground\'s own changes are none');
  root.dispatchEvent(new window.Event('scroll'));
  await frame();
  assert.equal(told, 4, 'scrolling is none');
  end();
  text.textContent = 'after';
  await frame();
  assert.equal(told, 4);
});

test('risk 2: what draws itself anew because its size changed, after the words were looked for, is looked for in the same frame', async () => {
  const { root, ground } = page('<p data-at="10 10 100 20">Boarding</p>'), text = root.querySelector('p')!;
  let told = 0;
  const end = watchWords(root, ground, () => { told++; });
  for (const one of observers) { one.fires = false; one.told(); }
  text.setAttribute('data-at', '300 10 100 20');
  await Promise.resolve();
  assert.equal(told, 2, 'before the frame is over');
  assert.ok(observers.every((one) => !one.fires), 'and not once more in the next one');
  await frame();
  assert.equal(told, 2);
  end();
});

test('risk 5: while the aircraft glides the page is looked at only when something has gone out of the room it has', async () => {
  const { root, ground } = page('<svg class="wl-line" data-at="0 300 1000 200"><g class="wl-aircraft" data-at="500 330 80 30"></g></svg><p data-at="10 10 9 9">1</p>'), plane = root.querySelector('.wl-aircraft')!;
  let told = 0;
  const end = watchWords(root, ground, () => { told++; }), to = async (x: number) => { plane.setAttribute('data-at', `${x} 330 80 30`); await frame(); };
  await frame();
  for (const x of [502, 504, 506]) await to(x);
  assert.equal(told, 1);
  await to(507);
  assert.equal(told, 2);
  await to(513);
  assert.equal(told, 2);
  plane.setAttribute('data-at', '514 330 80 30');
  root.querySelector('p')!.textContent = '2';
  await frame();
  assert.equal(told, 3, 'a word that changed in the same frame counts');
  end();
});
