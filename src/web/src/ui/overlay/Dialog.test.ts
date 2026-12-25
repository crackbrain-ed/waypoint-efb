import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';
import { all, at, focused, key, none } from '../../testing/over.ts';
import { IN_A_BOX } from '../lib/soft.ts';

const Dialog = await part('overlay/Dialog');
const answers = (told: string[] = []) => [
  { text: 'End flight', press: 'end', danger: true, onPress: () => { told.push('end'); } }, { text: 'Keep flying', press: 'keep', main: true, onPress: () => { told.push('keep'); } },
];

test('a question with its name and its words; nothing of it is a <dialog>, which the tablet does not know', () => {
  const { again } = draw(h(Dialog, { title: 'End this flight?', actions: answers(), onClose: () => {} }, 'The booking stays.')), box = at('.wl-dialog');
  for (const [name, value] of Object.entries(IN_A_BOX)) assert.equal(box.style.getPropertyValue(name), value, `${name}: a box has a ground of its own, and the plain fills and rules`);
  assert.deepEqual([box.tagName, box.getAttribute('role'), box.getAttribute('aria-modal')], ['DIV', 'dialog', 'true']);
  assert.equal(at(`[id="${box.getAttribute('aria-labelledby')}"]`).textContent, 'End this flight?');
  assert.equal(at(`[id="${box.getAttribute('aria-describedby')}"]`).textContent, 'The booking stays.');
  assert.ok(at('.wl-scrim[data-dim][aria-hidden="true"]'));
  again(null);
});

test('risk 1: the question has the focus first, Tab never leaves it, and it goes back where it was', () => {
  const { again, find } = draw(h('button', { id: 'was' }, 'Page'));
  find('#was').focus();
  again([h('button', { id: 'was', key: 'was' }, 'Page'), h(Dialog, { key: 'd', title: 'End?', actions: answers() }, 'Words')]);
  assert.equal(focused().tagName, 'H2');
  assert.equal(key('Enter'), true);
  assert.equal(all('.wl-dialog').length, 1, 'an Enter that was meant for the page answers nothing');
  for (const [shiftKey, to] of [[false, 'End flight'], [true, 'Keep flying'], [false, 'End flight']] as const) {
    if (to === 'End flight' && focused().tagName !== 'H2') at('[data-press="keep"]').focus();
    key('Tab', { shiftKey });
    assert.equal(focused().textContent, to);
  }
  at('#was').focus();
  key('Tab');
  assert.ok(at('.wl-dialog').contains(focused()), 'also from the page behind');
  again(null);
});

test('risk 1: Escape and a press beside it are the quiet answer, and press nothing', () => {
  const told: string[] = [], { again } = draw(h(Dialog, { title: 'End?', actions: answers(told), onClose: () => { told.push('quiet'); } }, 'Words'));
  key('Escape');
  click(at('.wl-scrim'));
  assert.deepEqual(told, ['quiet', 'quiet']);
  click(at('[data-press="end"]'));
  assert.deepEqual(told, ['quiet', 'quiet', 'end']);
  again(null);
});

test('without a quiet answer only a button closes it', () => {
  const { again } = draw(h(Dialog, { title: 'End?', actions: answers().map((a) => ({ ...a, busy: a.press === 'end' })) }, 'Words'));
  key('Escape');
  click(at('.wl-scrim'));
  assert.ok(!none('.wl-dialog'));
  assert.deepEqual([at<HTMLButtonElement>('[data-press="end"]').disabled, at('[data-press="end"]').getAttribute('aria-busy')], [true, 'true']);
  again(null);
});

test('a dangerous answer is never the filled button, and one is filled at most', () => {
  const { again } = draw(h(Dialog, { title: 'End?', actions: answers() }, 'Words'));
  assert.ok(at('[data-press="end"]').classList.contains('wl-button--quiet'));
  again(null);
  const none = (actions: object[]) => () => Dialog({ title: 'End?', actions, children: '' } as never);
  assert.throws(none([{ ...answers()[0], main: true }]), /dialog-danger-filled/);
  assert.throws(none([answers()[1], { ...answers()[1], press: 'b' }]), /dialog-two-filled/);
});

test('markup in its words is only text', () => {
  const words = '<img src="x" onerror="alert(1)">', { again } = draw(h(Dialog, { title: words, actions: [] }, words));
  assert.equal(at('.wl-dialog').querySelector('img'), null);
  assert.equal(at('.wl-dialog').textContent, words + words);
  again(null);
});
