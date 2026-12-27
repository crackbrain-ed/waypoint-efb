import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const FormTape = await part('data/FormTape');
const tape = { name: 'Touchdown', word: 'Steadier', first: 1.5, last: 1.3, aim: { from: 1.2, to: 1.4 }, scale: { from: 1, to: 2 }, said: 'Touchdown: 1.5 G over your first 10 flights, 1.3 G over your last 10.', children: 'Typically 1.3 G, was 1.5' };
const at = (place: HTMLElement) => [...place.querySelectorAll<HTMLElement>('.wl-form-tape__tape > *')].map((e) => [e.className.replace('wl-form-tape__', ''), e.style.left, e.style.width]);

test('risk 1: the first ten, the last ten and the aim stand at their values, and a sentence says them', () => {
  const { place, find } = draw(h(FormTape, tape));
  assert.deepEqual(at(place), [['aim', '20%', '20%'], ['way', '30%', '20%'], ['point', '50%', ''], ['point wl-form-tape__point--last', '30%', '']]);
  assert.equal(find('[role="img"]').getAttribute('aria-label'), tape.said);
  assert.equal(find('.wl-form-tape__figures').textContent, 'Typically 1.3 G, was 1.5');
});

test('a first ten at the place of the last ten is a ring around it', () => {
  const around = (first: number) => draw(h(FormTape, { ...tape, first })).find('.wl-form-tape__point:not(.wl-form-tape__point--last)').hasAttribute('data-around');
  assert.deepEqual([1.3, 1.32, 1.36].map(around), [true, true, false]);
});

test('without a first ten only the last ten and the aim; the scale may run from high to low', () => {
  assert.deepEqual(at(draw(h(FormTape, { ...tape, first: undefined, scale: { from: 2, to: 1 } })).place), [['aim', '60%', '20%'], ['point wl-form-tape__point--last', '70%', '']]);
});

test('risk 3: not recorded has no tape, and a value beyond the tape stands at its end', () => {
  const none = draw(h(FormTape, { ...tape, last: null, word: undefined, children: 'Not recorded' })).place;
  assert.deepEqual([none.querySelector('[role="img"]'), none.textContent], [null, 'TouchdownNot recorded']);
  assert.deepEqual(at(draw(h(FormTape, { ...tape, first: undefined, last: 9 })).place).at(-1), ['point wl-form-tape__point--last', '100%', '']);
});

test('risk 2: away from the aim the point is the same, and the word is only quiet', () => {
  const away = draw(h(FormTape, { ...tape, last: 1.9, word: 'Less steady lately', quiet: true })), good = draw(h(FormTape, tape));
  assert.equal(away.find('.wl-form-tape__point--last').className, good.find('.wl-form-tape__point--last').className);
  assert.deepEqual([away.find('.wl-form-tape__word').hasAttribute('data-quiet'), good.find('.wl-form-tape__word').hasAttribute('data-quiet')], [true, false]);
});
