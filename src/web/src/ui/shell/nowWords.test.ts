import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, window } from '../../testing/ui.ts';
import { makeClock } from '../line/lineClock.ts';
import { Words } from './nowWords.ts';

function clocked() {
  let frame: ((now: number) => void) | null = null, now = 0, changed = () => {}, asked = 0;
  const is = { hidden: false, still: false }, clock = makeClock({ ask: (f) => { frame = f; return ++asked; }, drop: () => { frame = null; }, hidden: () => is.hidden, still: () => is.still, onHidden: (c) => { changed = c; } });
  return { clock, is, waits: () => frame !== null, tick: (ms: number) => act(() => { now += ms; const f = frame; frame = null; f?.(now); }), hide: () => act(() => { is.hidden = true; changed(); }) };
}
const words = (c: ReturnType<typeof clocked>, stage: string, more: { flight?: string; placed?: boolean; ask?: boolean } = {}) => h(Words, { clock: c.clock, moment: more.placed === false ? null : { flight: more.flight ?? 'one', stage } },
  h('div', { className: 'wl-app-shell__said' }, h('p', { id: 'say' }, h('span', { className: 'wl-said', role: 'status' }, stage), stage), more.ask && h('div', { className: 'wl-app-shell__ask' }, h('button', { 'data-press': 'yes' }, 'Yes'))),
  h('div', { className: 'wl-app-shell__values' }, h('button', { 'data-press': 'more.value', 'data-v': 'level' }, `value of ${stage}`)));
const near = (a: number, b: number) => assert.ok(Math.abs(a - b) < 0.001, `${a} is not ${b}`);
const old = (place: Element) => place.querySelector<HTMLElement>('.wl-app-shell__was'), shares = (place: Element) => [Number(old(place)?.style.opacity), Number(place.querySelector<HTMLElement>('.wl-app-shell__values')!.style.opacity)];

test('risk 3: the old words go in their place and the new ones come; the old ones can only be seen', () => {
  const c = clocked(), { place, find, again } = draw(words(c, 'a', { ask: true })), value = find('.wl-app-shell__values button');
  again(words(c, 'b'));
  const was = old(place)!;
  assert.equal(was.textContent, 'avalue of a', 'without what is only read out, and without the question');
  assert.ok(was.hasAttribute('inert') && was.getAttribute('aria-hidden') === 'true');
  assert.equal(was.querySelectorAll('[data-press], [data-v], [id], [role]').length, 0);
  assert.ok(find('.wl-app-shell__values button') === value, 'the button stays the one it was');
  assert.deepEqual([...place.querySelectorAll('[role="status"]')].map((e) => e.textContent), ['b']);
  assert.equal(value.parentElement!.style.pointerEvents, 'none', 'what is not seen yet is not pressed');
  c.tick(0); c.tick(200);
  const [gone, come] = shares(place);
  assert.ok(gone > 0 && gone < 1 && come === 0);
  c.tick(500);
  assert.equal(shares(place)[0], 0);
  assert.ok(shares(place)[1] > 0 && value.parentElement!.style.pointerEvents === '');
  c.tick(700);
  assert.deepEqual([old(place), !!find<HTMLElement>('.wl-app-shell__now').style.position, value.parentElement!.style.opacity, c.waits()], [null, false, '', false]);
});

test('a second stage on the way goes on from what is seen, with one picture of the old words', () => {
  const c = clocked(), { place, again } = draw(words(c, 'a'));
  again(words(c, 'b')); c.tick(0); c.tick(200);
  const [seen] = shares(place);
  again(words(c, 'c'));
  assert.equal(place.querySelectorAll('.wl-app-shell__was').length, 1);
  assert.equal(old(place)!.textContent, 'avalue of a');
  near(shares(place)[0], seen);
  c.tick(0); c.tick(700);
  const [, come] = shares(place);
  again(words(c, 'd'));
  assert.equal(old(place)!.textContent, 'cvalue of c');
  near(shares(place)[0], come);
  assert.equal(old(place)!.querySelector<HTMLElement>('.wl-app-shell__values')!.style.opacity, '', 'faded once, not twice');
});

test('a sentence that is new on the way comes with the values, and a page without a stage ends the move at once', () => {
  const c = clocked(), { place, again } = draw(words(c, 'a')), key = (stage: string, name: string) => h(Words, { clock: c.clock, moment: { flight: 'one', stage } }, h('div', { className: 'wl-app-shell__said' }, h('p', { key: name }, name)), h('div', { className: 'wl-app-shell__values' }, 'values'));
  const said = () => place.querySelector<HTMLElement>('.wl-app-shell__now > .wl-app-shell__said > p')!.style.opacity;
  again(key('b', 'first')); c.tick(0); c.tick(200);
  again(key('b', 'second'));
  assert.equal(said(), '0');
  c.tick(400); again(key('b', 'third'));
  near(Number(said()), shares(place)[1]);
  assert.ok(Number(said()) > 0 && Number(said()) < 1);
  again(words(c, 'b', { placed: false }));
  assert.deepEqual([old(place), said(), c.waits()], [null, '', false]);
});

test('at once: the first picture, still, hidden also on the way, not placed, another flight on the way', () => {
  const c = clocked(), { place, again } = draw(words(c, 'a')), stands = (why: string) => assert.deepEqual([old(place), c.waits()], [null, false], why);
  stands('first');
  again(words(c, 'a')); stands('the same stage');
  again(words(c, 'b')); c.tick(0); again(words(c, 'b', { flight: 'two' })); stands('another flight');
  again(words(c, 'c', { flight: 'two' })); again(words(c, 'c', { placed: false })); stands('not placed');
  again(words(c, 'd')); stands('placed again');
  again(words(c, 'e')); c.tick(0); c.hide(); stands('hidden');
  again(words(c, 'f')); stands('while hidden');
  c.is.hidden = false; again(words(c, 'f')); stands('shown again');
  c.is.still = true; again(words(c, 'g')); stands('still');
  assert.equal(window.document.querySelectorAll('.wl-app-shell__was').length, 1, 'the one of the test before');
});
