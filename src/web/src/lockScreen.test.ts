import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError, type LockState } from './answer.ts';
import { airport, network, type } from './testing/airports.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { load, loadDebrief } from './testing/snapshots.ts';
import { entry, planned } from './testing/start.ts';
import { differentPin, newPin } from './testing/pins.ts';
const PIN = newPin();
const OTHER = differentPin(PIN);

after(close);
const { openLine, shown } = await import('./testing/line.ts');
const tick = () => act(async () => {});

const lock = (over: Partial<LockState> = {}): LockState => ({ locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, ...over });
const open = lock({ locked: false });
const noPin = lock({ locked: false, pinSet: false });

test('the lock card draws the card and none of the flight', () => {
  const page = render(load('climb'), { lock: lock({ asksWaiting: 2 }) });
  assert.equal(page.text('h1'), 'Unlock wayPoint');
  assert.equal(page.all('.wp-flight-header__callsign, .wp-badge, .wp-tool-strip, .wp-nav-rail__foot, .wp-panel').length, 0);
  assert.equal(page.all('.wp-nav-rail__item[href]').length, 0);
  assert.equal(page.all('.wp-nav-rail__item[aria-disabled="true"]').length, 4);
  assert.equal(page.find<HTMLInputElement>('#unlock-pin').type, 'password');
  assert.equal(page.text('.wp-field__help'), '2 asks are waiting');
  assert.equal(page.all('.wp-clock__utc').length, 1);
  page.unmount();
});

test('a locked device with the new look sees the lock card and nothing else, and gets the page after it', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'), { lock: lock({ here: 'device' }) });
  assert.equal(page.text('h1'), 'Unlock wayPoint');
  assert.equal(page.all('.wl-lock-card').length, 1);
  assert.deepEqual(page.all('.wl-app-shell, .wl-page-around, .wl-banner, [class*="wp-"]').map((e) => e.className), []);
  assert.doesNotMatch(window.document.body.textContent!, /XEXA|XEXB|XAMPLE/);
  assert.deepEqual(sent, []);
  page.update(load('vatsim-cruise'), false, open);
  await shown(page);
  assert.equal(page.all('.wl-app-shell').length, 1);
  page.update(load('vatsim-cruise'), false, lock());
  assert.deepEqual([page.all('.wl-lock-card').length, page.all('.wl-app-shell, .wl-page-around').length], [1, 0]);
  assert.doesNotMatch(window.document.body.textContent!, /XEXA|XEXB|XAMPLE/);
  end();
});

test('one ask is said in the singular and none is not said', () => {
  const page = render(load('climb'), { lock: lock({ asksWaiting: 1 }) });
  assert.equal(page.text('.wp-field__help'), '1 ask is waiting');
  page.update(load('climb'), false, lock());
  assert.equal(page.all('.wp-field__help').length, 0);
  page.unmount();
});

test('waiting messages are only counted, under the asks', () => {
  const page = render(load('climb'), { lock: lock({ asksWaiting: 2, messagesWaiting: 1 }) });
  const lines = () => page.all('.wp-field__help').map((l) => l.textContent);
  assert.deepEqual(lines(), ['2 asks are waiting', '1 message is waiting']);
  page.update(load('climb'), false, lock({ messagesWaiting: 3 }));
  assert.deepEqual(lines(), ['3 messages are waiting']);
  page.unmount();
});

test('Enter unlocks with the typed PIN, a wrong one says so and clears the field', async () => {
  const tried: string[] = [];
  const page = render(null, {
    lock: lock(),
    unlock: async (pin) => { tried.push(pin); throw new CoreError('Wrong PIN.', 403, 'wrong-pin'); },
  });
  page.find<HTMLInputElement>('#unlock-pin').focus();
  type(page, '#unlock-pin', PIN);
  page.key('Enter');
  await tick();
  assert.deepEqual(tried, [PIN]);
  assert.equal(page.text('.wp-field__error'), 'Wrong PIN.');
  assert.equal(page.find<HTMLInputElement>('#unlock-pin').value, '');
  assert.equal(page.find('#unlock-pin').getAttribute('aria-invalid'), 'true');
  page.unmount();
});

test('a wait disables the field and the button and ends with the field focused', async () => {
  const page = render(null, { lock: lock({ waitSeconds: 30 }) });
  assert.equal(page.find<HTMLInputElement>('#unlock-pin').disabled, true);
  assert.equal(page.button('Unlock').disabled, true);
  assert.equal(page.text('.wp-field__error'), 'Wait 30 s, then try again.');
  page.update(null, false, lock({ waitSeconds: 400 }));
  assert.equal(page.text('.wp-field__error'), 'Wait 7 min, then try again.');
  page.update(null, false, lock({ waitSeconds: 120 }));
  assert.equal(page.text('.wp-field__error'), 'Wait 120 s, then try again.');
  page.update(null, false, lock());
  await tick();
  assert.equal(page.find<HTMLInputElement>('#unlock-pin').disabled, false);
  assert.equal(document_active(), 'unlock-pin');
  page.unmount();
});

const document_active = () => window.document.activeElement?.id;

test('lock and unlock on one mounted page work without a hook error and the heading takes the focus', async () => {
  const page = render(load('start-empty'), { lock: open });
  assert.equal(page.all('#unlock-pin').length, 0);
  page.update(null, false, lock());
  assert.equal(page.text('h1'), 'Unlock wayPoint');
  page.update(load('start-empty'), false, open);
  await tick();
  assert.notEqual(page.text('h1'), 'Unlock wayPoint');
  assert.equal(window.document.activeElement?.tagName, 'H1');
  page.unmount();
});

test('the lock button is in the headers of Start, the flight and the debrief only with a PIN', async () => {
  const withPin = open;
  const buttons = (page: Page) => page.all('button[aria-label="Lock"]').length;
  for (const snapshot of [load('start-empty'), load('climb')]) {
    const page = render(snapshot, { lock: noPin });
    assert.equal(buttons(page), 0);
    page.update(snapshot, false, withPin);
    assert.equal(buttons(page), 1);
    assert.ok(page.find('button[aria-label="Lock"]').nextElementSibling?.classList.contains('wp-clock') || page.find('button[aria-label="Lock"]').parentElement!.querySelector('.wp-clock'));
    page.unmount();
  }
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { lock: withPin, debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await tick();
  assert.equal(buttons(page), 1);
  page.unmount();
});

test('Lock calls lockNow and locking drops an open sheet', async () => {
  let locked = 0;
  const page = render(load('climb'), { lock: open, lockNow: () => { locked++; } });
  page.update(load('climb'), false, { ...open });
  page.click(page.button('Lock'));
  assert.equal(locked, 1);
  page.click(page.find('.wp-tool-strip'));
  assert.ok(page.all('[role="dialog"]').length > 0);
  page.update(null, false, lock());
  assert.equal(page.all('[role="dialog"]').length, 0);
  page.unmount();
});

// What was typed on Start survives a lock, in memory only.
const several = () => {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN'), entry('X-EXMQ', null)] });
  snapshot.setup = { ...snapshot.setup, vatsim: 'saved' };
  return snapshot;
};
const pickOption = (page: Page, button: string, name: string) => {
  page.click(button);
  page.click(page.all('[role=option]').find((o) => o.textContent!.includes(name))!);
};
const values = (page: Page) => page.all('input').map((i) => (i as HTMLInputElement).value);
/** The pass as Fly draws it: route, aircraft chip and departure chip. */
const pass = (page: Page) => [
  `${page.find<HTMLInputElement>('#fly-from').value} ${page.find<HTMLInputElement>('#fly-to').value}`,
  page.text('.fx-facts > div:nth-child(1) .fx-chip'),
  page.text('.fx-facts > div:nth-child(3) .fx-mono'),
  page.text('.fx-facts > div:nth-child(5) .fx-fact'),
];
/** XEXA to XEXB on VATSIM, with the second aircraft, a type picked for it, a callsign and a time. */
function fill(page: Page) {
  airport(page, '#fly-to', 'XEXB');
  airport(page, '#fly-from', 'XEXA');
  network(page, 'SimBrief', 'VATSIM');
  page.click('.fx-facts .fx-chip');
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('X-EXMQ'))!);
  pickOption(page, '#fly-type', 'A321');
  page.click(page.find('.fx-facts > div:nth-child(3) .fx-chip'));
  type(page, '#fly-departure', '1135');
  page.click(page.button('Load, level, fuel'));
  type(page, '#fly-callsign', 'ZZQ9');
}

test('a lock keeps what was typed and picked on Start, and nothing of it is drawn, stored or sent meanwhile', async () => {
  const stores = ['localStorage', 'sessionStorage'] as const;
  for (const name of stores) Object.defineProperty(globalThis, name, { value: window[name], configurable: true });
  const sets: string[] = [];
  const realSet = window.Storage.prototype.setItem;
  window.Storage.prototype.setItem = function (key: string, value: string) { sets.push(key + value); return realSet.call(this, key, value); };
  const fetched: unknown[] = [];
  const realFetch = globalThis.fetch;
  globalThis.fetch = ((...args: unknown[]) => { fetched.push(args); return Promise.reject(new Error('no network in the test')); }) as typeof fetch;
  const cookie = window.document.cookie;
  const href = window.location.href;
  try {
    const page = render(several());
    fill(page);
    const before = pass(page);
    assert.deepEqual(before, ['XEXA XEXB', 'X-EXMQ A321', '11:35Z', 'VATSIM']);

    page.update(null, false, lock());
    assert.equal(page.text('h1'), 'Unlock wayPoint');
    for (const typedValue of ['XEXA', 'XEXB', 'X-EXMQ', 'A321', 'ZZQ9', '11:35', '1135']) {
      assert.ok(!window.document.body.innerHTML.includes(typedValue), typedValue);
      assert.ok(!window.document.body.textContent!.includes(typedValue), typedValue);
      assert.ok(!values(page).some((v) => v.includes(typedValue)), typedValue);
    }
    page.update(null, false, open);
    page.update(several(), false, open);
    assert.deepEqual(pass(page), before);
    page.click(page.button('Dispatch'));
    await act(async () => {});
    assert.deepEqual(page.started, [{
      scenario: 'simbriefVatsim', from: 'XEXA', to: 'XEXB', registration: 'X-EXMQ', aircraftType: 'A321', callsign: 'ZZQ9', departureTime: '11:35',
    }]);
    assert.deepEqual(page.setupPosts, []);
    page.unmount();
  } finally {
    window.Storage.prototype.setItem = realSet;
    globalThis.fetch = realFetch;
    for (const name of stores) delete (globalThis as Record<string, unknown>)[name];
  }
  assert.deepEqual(sets, []);
  assert.deepEqual([window.localStorage.length, window.sessionStorage.length], [0, 0]);
  // The names of the airports on the pass are read from the core; nothing else goes out.
  assert.deepEqual(fetched.filter((args) => !String((args as unknown[])[0]).startsWith('/api/airports/names?')), []);
  assert.equal(window.document.cookie, cookie);
  assert.equal(window.location.href, href);
});

test('a lock keeps a typed registration and a typed type', async () => {
  const page = render(several());
  airport(page, '#fly-to', 'XEXB');
  airport(page, '#fly-from', 'XEXA');
  page.click('.fx-facts .fx-chip');
  page.click(page.button('Another aircraft'));
  type(page, '#fly-reg', 'X-EXMZ');
  pickOption(page, '#fly-type', 'A20N');
  page.update(null, false, lock());
  assert.ok(!values(page).includes('X-EXMZ'));
  page.update(several(), false, open);
  assert.equal(page.text('.fx-facts .fx-chip'), 'X-EXMZ A20N');
  page.click(page.button('Dispatch'));
  await act(async () => {});
  assert.equal(page.started.at(-1)?.registration, 'X-EXMZ');
  assert.equal(page.started.at(-1)?.aircraftType, 'A20N');
  page.unmount();
});

test('the Start card is empty again after a flight took the page, also one that opened while locked', () => {
  const page = render(several());
  airport(page, '#fly-to', 'XEXB');
  page.update(load('climb'), false, open);
  assert.equal(page.all('#fly-to').length, 0);
  page.update(several(), false, open);
  assert.equal(page.text('.fx-pass__flight'), 'Your routetype it here, or pick on the left');
  airport(page, '#fly-to', 'XEXB');
  page.update(null, false, lock());
  page.update(load('climb'), false, open);
  page.update(several(), false, open);
  assert.equal(page.text('.fx-pass__flight'), 'Your routetype it here, or pick on the left');
  page.unmount();
});

test('a lock keeps a From typed over the suggestion', () => {
  const suggested = (icao: string) => {
    const snapshot = several();
    snapshot.offer!.from = { icao, source: 'sim' };
    return snapshot;
  };
  for (const typed of ['XEXC']) {
    const page = render(suggested('XEXA'));
    airport(page, '#fly-to', 'XEXD');
    airport(page, '#fly-from', typed);
    page.update(null, false, lock());
    page.update(suggested('XEXB'), false, open);
    assert.equal(page.find<HTMLInputElement>('#fly-from').value, typed);
    page.unmount();
  }
});

test('the unlock card is the one column of the locked main, and no other page draws that pair', () => {
  const pair = '.wp-app__main > .wp-wizard__column';
  const locked = render(load('climb'), { lock: lock() });
  assert.equal(locked.all('.wp-app__main > *').length, 1);
  assert.equal(locked.all(pair).length, 1);
  assert.equal(locked.all(`${pair} > .wp-card`).length, 1);
  assert.equal(locked.all('.wp-card').length, 1);
  locked.unmount();
  for (const snapshot of [load('start-empty'), load('climb'), load('prepare')]) {
    const page = render(snapshot);
    assert.equal(page.all(pair).length, 0);
    page.unmount();
  }
  const settings = render(load('start-empty'));
  settings.click(settings.all('.wp-nav-rail__item').find((e) => /Settings/.test(e.textContent!))!);
  assert.equal(settings.text('h1').length > 0, true);
  assert.equal(settings.all(pair).length, 0);
  settings.click(settings.all('.wp-nav-rail__item').find((e) => /Flows/.test(e.textContent!))!);
  assert.equal(settings.all(pair).length, 0);
  settings.unmount();
});
