import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const StepNote = await part('base/StepNote');
const wide = (phone: boolean) => { window.matchMedia = ((media: string) => ({ matches: phone, media, addEventListener() {}, removeEventListener() {} })) as never; };
const words = (place: Element, selector: string) => [...place.querySelectorAll(selector)].map((e) => e.textContent);
const press = (label: string, onPress = () => {}) => ({ press: `x.${label}`, label, onPress });
const note = { tone: 'failed', icon: 'failed', state: 'Went wrong.', second: 'It is not there.', filled: press('Find it'), outs: { stop: [press('Stop')], without: [press('Go on without it')], on: [press('Look again')] } };

test('the ways out stand in one order, under the words on a PC and under the button on a phone', () => {
  for (const phone of [false, true]) {
    wide(phone);
    const { place, find } = draw(h(StepNote, note, 'Not found.'));
    assert.deepEqual(words(place, '.wl-button'), phone ? ['Find it', 'Look again', 'Go on without it', 'Stop'] : ['Look again', 'Go on without it', 'Stop', 'Find it']);
    assert.equal(!!find('.wl-step-note__outs').closest('.wl-sentence__words'), !phone);
    assert.equal(place.querySelectorAll('.wl-button:not(.wl-button--link)').length, 1);
  }
});

test('where its button stands below, it is the first under the words on a PC and on a phone, before the answers, and the quiet one is there too', () => {
  for (const phone of [false, true]) {
    wide(phone);
    const { place } = draw(h(StepNote, { ...note, below: true, answers: [press('Look there')], quiet: press('Wait') }, 'Not found.'));
    const answers = ['Find it', 'Look there'], outs = ['Look again', 'Go on without it', 'Stop'];
    assert.deepEqual(words(place, '.wl-button'), phone ? [...answers, ...outs, 'Wait'] : [...answers, 'Wait', ...outs]);
    assert.equal(!!place.querySelector('.wl-step-note__presses'), phone);
  }
  wide(false);
});

test('a screen reader hears the state, the cause and the buttons, and a press goes out once', () => {
  let sent = 0;
  const { place, find } = draw(h(StepNote, { ...note, filled: press('Find it', () => { sent += 1; }) }, 'Not found.'));
  assert.equal(find('[role="alert"]').textContent, 'Went wrong. Not found. It is not there.');
  assert.equal(place.querySelectorAll('button').length, 4);
  click(find('[data-press="x.Find it"]'));
  assert.equal(sent, 1);
});

test('its words and its presses can stand in two places, and nothing is in both', () => {
  for (const phone of [false, true]) {
    wide(phone);
    const all = ['words', 'presses'].flatMap((part) => words(draw(h(StepNote, { ...note, part }, 'Not found.')).place, '.wl-button'));
    assert.deepEqual(all.toSorted(), ['Find it', 'Go on without it', 'Look again', 'Stop']);
  }
});

test('a button with the focus never becomes another press when the presses change', () => {
  for (const phone of [false, true]) {
    wide(phone);
    const [a, b, c] = ['A', 'B', 'C'].map((x) => press(x));
    for (const [before, now, on] of [
      [{ filled: a, outs: { on: [b, c] } }, { filled: a, outs: { on: [c] } }, 'B'], [{ filled: a, outs: { on: [b] } }, { filled: b, outs: { on: [c] } }, 'A'], [{ quiet: a, outs: { on: [b, c] } }, { quiet: c, outs: { on: [b, a] } }, 'A'],
    ] as const) {
      const { place, again } = draw(h(StepNote, before, 'Not found.')), its = place.querySelector<HTMLButtonElement>(`[data-press="x.${on}"]`)!;
      its.focus();
      again(h(StepNote, now, 'Not found.'));
      assert.ok(!its.isConnected || its.dataset.press === `x.${on}`, `${on} became ${its.dataset.press}`);
    }
  }
});

test('a row says what was looked at, what is there and when it was read', () => {
  wide(false);
  const { place } = draw(h(StepNote, { rows: [{ name: 'Example Air', text: 'XAMPLE1', at: 'read 10:01Z' }, { name: 'Tracker', text: 'Nothing', quiet: true }] }, 'You have a booking.'));
  assert.deepEqual(words(place, 'li').map((w) => w!.trim()), ['Example Air XAMPLE1 read 10:01Z', 'Tracker Nothing']);
  assert.equal(place.querySelectorAll('.wl-step-note__text.wl-step-note__small').length, 1);
});
