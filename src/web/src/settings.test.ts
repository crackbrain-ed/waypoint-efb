import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { differentPin, newPin } from './testing/pins.ts';
const PIN = newPin();
const OTHER = differentPin(PIN);

after(close);
const tick = () => act(async () => {});
const on = { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0 };

function type(page: Page, selector: string, value: string) {
  const input = page.find<HTMLInputElement>(selector);
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

async function settingsTab(page: Page, name: 'Appearance' | 'Window' | 'Phone and tablet') {
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Settings')!);
  await tick();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === name)!);
}

async function opened(pinSet: boolean, pin: Parameters<typeof render>[1] extends infer O ? NonNullable<O> extends { pin?: infer P } ? P : never : never = {}) {
  const page = render(load('start-empty'), {
    lock: { ...on, pinSet },
    pin: { get: async () => ({ pinSet, lockAfterMinutes: 5 }), ...pin },
  });
  await settingsTab(page, 'Phone and tablet');
  return page;
}

test('Settings is a page of its own with the PIN off, and the nav marks it', async () => {
  const page = await opened(false);
  assert.equal(page.text('h1'), 'Settings');
  assert.equal(page.text('.wp-list-row__meta'), 'Off');
  assert.equal(page.all('.wp-nav-rail__item[aria-current="page"]').map((a) => a.textContent).join(), 'Settings');
  assert.equal(page.all('.wp-list-row').length, 1);
  page.unmount();
});

test('Set asks for the PIN twice, refuses a short or different one, and saves a good one', async () => {
  const saved: [string, string | undefined][] = [];
  const page = await opened(false, { set: async (pin, current) => { saved.push([pin, current]); } });
  page.click(page.button('Set'));
  type(page, '#pin-new', '123');
  type(page, '#pin-repeat', '123');
  page.click(page.button('Save'));
  assert.equal(page.text('#pin-new-error'), 'Use 4 to 8 digits.');
  type(page, '#pin-new', PIN);
  type(page, '#pin-repeat', OTHER);
  page.click(page.button('Save'));
  assert.equal(page.text('#pin-repeat-error'), 'The two PINs are different.');
  assert.deepEqual(saved, []);
  type(page, '#pin-repeat', PIN);
  page.click(page.button('Save'));
  await tick();
  assert.deepEqual(saved, [[PIN, undefined]]);
  page.unmount();
});

test('with a PIN on: Change needs the current PIN, Remove too, and a core refusal shows under the field', async () => {
  const calls: string[] = [];
  const page = await opened(true, {
    set: async (pin, current) => { calls.push(`set ${pin} ${current}`); },
    remove: async (current) => { calls.push(`remove ${current}`); throw new CoreError('Wrong PIN.', 403, 'wrong-pin'); },
  });
  assert.equal(page.all('.wp-list-row__meta').map((m) => m.textContent).join(), 'On,5 minutes');
  page.click(page.button('Change'));
  type(page, '#pin-current', OTHER);
  type(page, '#pin-new', PIN);
  type(page, '#pin-repeat', PIN);
  page.click(page.button('Save'));
  await tick();
  assert.deepEqual(calls, [`set ${PIN} ${OTHER}`]);
  page.click(page.button('Remove'));
  type(page, '#pin-current', '00000000');
  page.click(page.button('Remove PIN'));
  await tick();
  assert.equal(page.text('#pin-current-error'), 'Wrong PIN.');
  page.unmount();
});

test('one area is open at a time and pressing its button again closes it and forgets what was typed', async () => {
  const page = await opened(true);
  page.click(page.button('Change'));
  type(page, '#pin-current', PIN);
  page.click(page.button('Remove'));
  assert.equal(page.all('#pin-new').length, 0);
  assert.equal(page.find<HTMLInputElement>('#pin-current').value, '');
  page.click(page.button('Remove'));
  assert.equal(page.all('#pin-current').length, 0);
  page.unmount();
});

test('an open Remove form is closed when the PIN is removed elsewhere', async () => {
  let pinSet = true;
  const page = render(load('start-empty'), { lock: on, pin: { get: async () => ({ pinSet, lockAfterMinutes: 5 }) } });
  await settingsTab(page, 'Phone and tablet');
  page.click(page.button('Remove'));
  type(page, '#pin-current', PIN);
  pinSet = false;
  page.update(load('start-empty'), false, { ...on, pinSet: false });
  await tick();
  assert.equal(page.all('#pin-current').length, 0);
  assert.equal(page.text('.wp-list-row__meta'), 'Off');
  page.unmount();
});

test('a wait disables the fields and says how long', async () => {
  const page = await opened(true, { remove: async () => { throw new CoreError('Wait 30 s, then try again.', 429, 'pin-wait', 30); } });
  page.click(page.button('Remove'));
  type(page, '#pin-current', '00000000');
  page.click(page.button('Remove PIN'));
  await tick();
  assert.equal(page.find<HTMLInputElement>('#pin-current').disabled, true);
  assert.equal(page.button('Remove PIN').disabled, true);
  assert.match(page.text('.wp-conn__edit'), /Wait 30 s, then try again\./);
  page.unmount();
});

test('Lock after is offered only with a PIN and saves one of six choices', async () => {
  const off = await opened(false);
  assert.equal(off.all('[aria-label="Change lock after"]').length, 0);
  off.unmount();
  const saved: number[] = [];
  const page = await opened(true, { setLockAfter: async (m) => { saved.push(m); } });
  page.click(page.find('[aria-label="Change lock after"]'));
  assert.equal(page.all('[role="radio"]').length, 6);
  assert.equal(page.all('[role="radio"][aria-checked="true"]').length, 1);
  page.click(page.all('[role="radio"]')[5]);
  page.click(page.button('Save'));
  await tick();
  assert.deepEqual(saved, [0]);
  page.unmount();
});

test('a new PIN field says 4 to 8 digits, also beside an error', async () => {
  for (const pinSet of [false, true]) {
    const page = await opened(pinSet);
    page.click(page.button(pinSet ? 'Change' : 'Set'));
    assert.equal(page.text('#pin-new-help'), '4 to 8 digits.');
    assert.equal(page.find('#pin-new').getAttribute('aria-describedby'), 'pin-new-help');
    assert.equal(page.all('#pin-repeat-help, #pin-current-help').length, 0);
    if (pinSet) type(page, '#pin-current', PIN);
    type(page, '#pin-new', '12');
    page.click(page.button('Save'));
    assert.equal(page.find('#pin-new').getAttribute('aria-describedby'), 'pin-new-help pin-new-error');
    if (pinSet) {
      page.unmount();
      const remove = await opened(true);
      remove.click(remove.button('Remove'));
      assert.equal(remove.all('.wp-field__help').length, 0);
      remove.unmount();
      continue;
    }
    page.unmount();
  }
});

test('Keep wayPoint on top shows what the core holds, is off by default and posts its change', async () => {
  const view = loadSetup('connections');
  assert.equal(view.window.onTop, false);
  for (const onTop of [false, true]) {
    const page = render(load('start-empty'), { lock: on, setup: { ...view, window: { onTop, keepAwake: true } } });
    await settingsTab(page, 'Window');
    const button = page.button('Keep wayPoint on top');
    assert.equal(button.getAttribute('aria-checked'), String(onTop));
    assert.equal(button.closest('section')!.getAttribute('aria-label'), 'The window');
    page.click(button);
    await tick();
    assert.deepEqual(page.setupPosts, [['window', { on: !onTop }]]);
    assert.deepEqual(page.setupVersions, [view.version]);
    page.unmount();
  }
});

test('Keep the PC awake is on by default, posts its own change and is greyed on a phone', async () => {
  const view = loadSetup('connections');
  assert.equal(view.window.keepAwake, true);
  const name = 'Keep the PC awake during a flight';
  const page = render(load('start-empty'), { lock: on, setup: view });
  await settingsTab(page, 'Window');
  const button = page.button(name);
  assert.equal(button.getAttribute('aria-checked'), 'true');
  assert.match(button.closest('.wp-list-row')!.textContent!, /From Dispatch until 30 minutes after you park\. The screen may still turn off\./);
  page.click(button);
  await tick();
  assert.deepEqual(page.setupPosts, [['window', { keepAwake: false }]]);
  page.unmount();

  const phone = render(load('start-empty'), { lock: { ...on, here: 'device' }, setup: view });
  await settingsTab(phone, 'Window');
  assert.equal((phone.button(name) as HTMLButtonElement).disabled, true);
  assert.match(phone.button(name).closest('.wp-list-row')!.textContent!, /Window settings are changed on the PC\./);
  phone.unmount();
});
