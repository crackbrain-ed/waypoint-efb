import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { useRef, useState } from 'react';
import { click, createElement as h, draw, act, part, window } from '../../testing/ui.ts';
import { all, at, focused, giveTopLayer, key, none, phone } from '../../testing/over.ts';
import { IN_A_BOX } from '../lib/soft.ts';

const Popover = await part('overlay/Popover'), Dialog = await part('overlay/Dialog'), LockCard = await part('shell/LockCard');
Object.assign(globalThis, { MutationObserver: window.MutationObserver });
afterEach(() => phone(false));

/** Two openers with a panel each, and a button of the page. */
function Page({ children = h('a', { href: '#x', id: 'in' }, 'Inside'), pressed, ...more }: any) {
  const one = useRef(null), two = useRef(null), [open, setOpen] = useState<string | null>(null);
  const panel = (name: string, anchor: any) => h(Popover, { anchor, open: open === name, onClose: () => setOpen(null), title: `Title ${name}`, close: 'Close', ...more }, children);
  return h('div', null,
    h('button', { id: 'one', ref: one, 'aria-haspopup': 'dialog', onClick: () => setOpen('one') }, 'One'), h('button', { id: 'two', ref: two, 'aria-haspopup': 'dialog', onClick: () => setOpen('two') }, 'Two'),
    h('button', { id: 'page', onClick: pressed }, 'Page'), panel('one', one), panel('two', two));
}
const press = (id: string) => { at(`#${id}`).focus(); click(at(`#${id}`)); };
const start = (props = {}) => { const drawn = draw(h(Page, props)); return { ...drawn, end: () => drawn.again(null) }; };

test('a panel with its name; closed there is nothing of it', () => {
  const { end } = start();
  assert.ok(none('.wl-popover') && none('.wl-scrim'));
  press('one');
  const box = at('.wl-popover');
  for (const [name, value] of Object.entries(IN_A_BOX)) assert.equal(box.style.getPropertyValue(name), value, `${name}: a box has a ground of its own, and the plain fills and rules`);
  assert.deepEqual([box.getAttribute('role'), box.getAttribute('aria-modal'), box.getAttribute('aria-label')], ['dialog', 'true', 'Title one']);
  assert.equal(focused(), box, 'the focus is in it');
  end();
  assert.ok(none('.wl-popover') && none('[inert]'), 'nothing stays behind');
});

test('Escape and a press beside it close it, and the focus goes back to what opened it', () => {
  const { end } = start();
  for (const close of [() => key('Escape'), () => click(at('.wl-scrim'))]) {
    press('one');
    close();
    assert.ok(none('.wl-popover'));
    assert.equal(focused().id, 'one');
  }
  end();
});

test('risk 1: Tab stays in it in both directions, and the page behind is out of reach', () => {
  const { place, end } = start({ children: [h('button', { id: 'a', key: 'a' }, 'A'), h('button', { id: 'no', key: 'n', disabled: true }, 'No'), h('button', { id: 'b', key: 'b' }, 'B')] });
  press('one');
  assert.ok(place.hasAttribute('inert'));
  key('Tab');
  assert.equal(focused().id, 'a');
  assert.equal(key('Tab'), true, 'inside the browser goes on by itself');
  at('#b').focus();
  assert.equal(key('Tab'), false);
  assert.equal(focused().id, 'a');
  key('Tab', { shiftKey: true });
  assert.equal(focused().id, 'b');
  key('Escape');
  assert.equal(place.hasAttribute('inert'), false);
  end();
});

test('risk 1: a press beside it does nothing to the page; on what opens another list it opens that one', () => {
  let pressed = 0;
  const { end } = start({ pressed: () => { pressed++; } }), was = window.document.elementFromPoint;
  const under = (id: string) => { window.document.elementFromPoint = () => at(`#${id}`); };
  press('one');
  under('page');
  click(at('.wl-scrim'));
  assert.deepEqual([pressed, all('.wl-popover').length], [0, 0]);
  press('one');
  under('two');
  click(at('.wl-scrim'));
  assert.deepEqual(all('.wl-popover').map((b) => b.getAttribute('aria-label')), ['Title two']);
  key('Escape');
  assert.equal(focused().id, 'two');
  // On its own opener it only closes.
  press('one');
  under('one');
  click(at('.wl-scrim'));
  assert.ok(none('.wl-popover'));
  window.document.elementFromPoint = was;
  end();
});

test('a page that scrolls under it or a window of another width closes it; its own scrolling and another height do not', () => {
  const { place, end } = start();
  const tell = (on: EventTarget, name: string) => act(() => { on.dispatchEvent(new window.Event(name)); });
  press('one');
  tell(at('.wl-popover'), 'scroll');
  tell(window, 'resize');
  assert.ok(!none('.wl-popover'));
  tell(place, 'scroll');
  assert.ok(none('.wl-popover'));
  press('one');
  Object.defineProperty(window.document.documentElement, 'clientWidth', { value: 900, configurable: true });
  tell(window, 'resize');
  delete (window.document.documentElement as any).clientWidth;
  assert.ok(none('.wl-popover'));
  end();
});

test('the wheel over it never moves the page behind, and the zoom of the browser stays', () => {
  const { end } = start();
  press('one');
  const wheel = (on: Element, more = {}) => on.dispatchEvent(new window.WheelEvent('wheel', { deltaY: 100, bubbles: true, cancelable: true, ...more }));
  assert.equal(wheel(at('.wl-scrim')), false);
  assert.equal(wheel(at('#in')), false, 'it is all in sight');
  assert.equal(wheel(at('#in'), { ctrlKey: true }), true);
  Object.defineProperty(at('.wl-popover'), 'scrollHeight', { value: 900 });
  at('.wl-popover').style.overflowY = 'auto';
  assert.equal(wheel(at('#in')), true, 'what is long scrolls');
  end();
});

test('on a phone it is a sheet with its title and a close button, and holds the focus', () => {
  phone(true);
  const { end } = start({ list: true });
  press('one');
  assert.ok(none('.wl-popover') && at('.wl-scrim[data-dim]'));
  assert.equal(at('.wl-bottom-sheet__title').textContent, 'Title one');
  at('#in').focus();
  assert.equal(key('Tab'), false, 'also a list');
  assert.equal(focused().textContent, 'Close');
  key('Enter');
  assert.ok(none('.wl-bottom-sheet'));
  assert.equal(focused().id, 'one');
  end();
});

test('risk 7: over a dialog the panel is on top, and Escape closes only the panel', () => {
  const { shown, take } = giveTopLayer();
  let closed = 0, heard = 0;
  // A dialog of today's page listens on the document.
  const old = (e: Event) => { if ((e as KeyboardEvent).key === 'Escape') heard++; };
  window.document.addEventListener('keydown', old);
  const { again } = draw(h(Dialog, { title: 'End?', actions: [], onClose: () => { closed++; } }, h(Page)));
  press('one');
  assert.deepEqual(shown.map((e) => e.className), ['wl-scrim', 'wl-dialog', 'wl-scrim', 'wl-popover']);
  assert.ok(at('.wl-dialog').closest('[inert]') || at('.wl-dialog').hasAttribute('inert'), 'the dialog waits');
  key('Escape');
  assert.deepEqual([none('.wl-popover'), closed, heard], [true, 0, 0]);
  assert.equal(at('.wl-dialog').closest('[inert]'), null);
  assert.equal(focused().id, 'one');
  key('Escape');
  assert.deepEqual([closed, heard], [1, 0]);
  again(null);
  assert.equal(shown.length, 0);
  key('Escape');
  assert.equal(heard, 1, 'with nothing open the key is the page\'s');
  window.document.removeEventListener('keydown', old);
  take();
});

test('a question that comes closes an open list, and the focus goes back to what opened the list', () => {
  const list = start();
  press('one');
  const { again } = draw(h(Dialog, { title: 'End?', actions: [] }, 'The booking stays.'));
  assert.ok(none('.wl-popover'));
  assert.equal(focused().textContent, 'End?');
  again(null);
  assert.equal(focused().id, 'one');
  list.end();
});

test('the lock lies over an open panel: the PIN can be typed, no key reaches the panel, and it is there again after', () => {
  const list = start();
  press('one');
  const nav = { places: [], label: 'Places', mark: 'Home' };
  const lock = draw(h(LockCard, { title: 'Locked', label: 'PIN', unlock: 'Unlock', press: 'x', onUnlock: () => {}, nav }));
  const pin = at('.wl-pin-field__input');
  assert.equal(pin.closest('[inert]'), null, 'the PIN is in reach');
  assert.equal(focused(), pin);
  assert.ok(at('.wl-popover').closest('[inert]'));
  key('Escape');
  assert.ok(!none('.wl-popover'));
  lock.again(null);
  assert.equal(at('.wl-popover').closest('[inert]'), null);
  assert.ok(list.place.hasAttribute('inert'), 'the page is out of reach again');
  key('Escape');
  assert.ok(none('.wl-popover'));
  list.end();
});
