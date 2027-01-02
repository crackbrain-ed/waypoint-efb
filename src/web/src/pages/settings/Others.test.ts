// The groups Window, Notifications, Phone and tablet, Logbook and wayPoint: each setting of today has its row, goes through today's route,
// and stands as the core said it last.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { BackupNotice, Snapshot, UpdateView } from '../../state.ts';
import type { TabletView } from '../../answer.ts';
import { BUILD } from '../../version.ts';
import { flightNotes, noteFoot, noteSettings } from '../../tips.ts';
import { act, close, document, source, window } from '../../testing/dom.ts';
import { type as into } from '../../testing/flows.ts';
import { board, onlyOnPc, openSettings, tick } from '../../testing/settings.ts';
import { backupNow, FIX, others, phoneOff, phoneOn, resetNow, type Others } from '../../testing/settingsOthers.ts';
import { settingsViews } from '../../testing/settingsViews.ts';
import { load } from '../../testing/snapshots.ts';

// A test that fails leaves its page open, and with it the clock of the page.
after(() => { window.close(); return close(); });
const { backupWords } = await source('/src/backupWords.ts') as typeof import('../../backupWords.ts');
const { tabletWords } = await source('/src/stage/setTablet.ts') as typeof import('../../stage/setTablet.ts');
const { backupRows } = await source('/src/stage/setBackup.ts') as typeof import('../../stage/setBackup.ts');
const { about } = await source('/src/pages/settings/legal.ts') as typeof import('./legal.ts');

const PIN = { pin: { pinSet: true, lockAfterMinutes: 15 }, phone: phoneOn() };
const refusal = (code: string, message: string, more: object = {}) => ({ error: { code, message }, ...more });
async function open(here: Partial<Others> = {}, { device = false, update, fails, flying = false, told }: { device?: boolean; update?: Partial<UpdateView>; fails?: object; flying?: boolean; told?: Partial<Snapshot> } = {}) {
  const { snapshot, view, catalogue } = settingsViews.top(), all = others(here);
  if (update) snapshot.update = { state: 'latest', version: null, build: null, newBuild: false, inApp: true, prompt: false, failed: false, checkedAt: null, couldNotCheck: false, ...update };
  snapshot.flight = flying ? { ...snapshot.flight!, active: true } : null;
  Object.assign(snapshot, told);
  const opened = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others: all, fails }, lock: { here: device ? 'device' : 'pc', pinSet: all.pin.pinSet } });
  const has = (key: string) => !!document.getElementById(key), on = (key: string) => opened.row(key).querySelector('[role="switch"]')?.getAttribute('aria-checked');
  const fields = (at: string) => [...opened.row(at).querySelectorAll<HTMLInputElement>('.wl-pin-form input')], save = (at: string) => opened.page.click(opened.row(at).querySelector('.wl-pin-form .wl-button')!);
  const pick = async (key: string, text: string) => {
    opened.page.click(opened.row(key).querySelector('.wl-select-box__button, button')!);
    await tick();
    opened.page.click([...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.includes(text))!);
    await tick();
  };
  return { ...opened, has, on, fields, save, pick, all, snapshot };
}
const dialog = () => document.querySelector<HTMLElement>('.wl-dialog')!;
const answer = (text: string) => [...dialog().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent === text)!;

// The two sentences with a product's name are held in testing/named.
test('risk 1: every setting of today has its row and its sentences', async () => {
  const { page, press, end } = await open({ ...PIN });
  await press('notify-samples', 'set.notify.samples');
  await press('pin', 'set.pin.open', 'Change');
  const text = page.app.textContent!;
  const today = [
    ...[...noteSettings, ...flightNotes].flatMap(({ title, help }) => [title, help]).filter((words) => !/VATSIM|Pegasus/.test(words)), noteFoot, 'How they look in Windows', 'Keep wayPoint on top', 'Keep the PC awake during a flight',
    'From Dispatch until 30 minutes after you park. The screen may still turn off.', 'Open wayPoint on my phone or tablet', 'Open this on the phone', 'Signed-in phones and tablets', 'Sign out all', 'Current PIN', 'New PIN', '4 to 8 digits.', 'Repeat the PIN',
    'Lock after', 'Back up after every completed flight', 'A backup holds the same as your logbook', 'It stays on this PC and is never sent.', 'Open the folder', 'Reset settings', 'Erase everything',
    'Back to the first start: settings, flows, accounts and sign-ins go. The logbook stays.', 'The same, plus the logbook, its backups, recorded flights and logs.', 'Report a problem', 'Suggest an improvement', 'MIT licence', `build ${BUILD}`,
  ];
  assert.deepEqual(today.filter((words) => !text.includes(words)), []);
  end();
  assert.ok(about.legal.startsWith('For flight simulation only, never for real flying. Not affiliated with vAMSYS, VATSIM, SimBrief, Navigraph or Microsoft. Airport data from OurAirports, public domain. Sector outlines adapted from the VATSpy Data Project and the SimAware TRACON Project, under CC BY-SA 4.0.'), 'the note, letter for letter');
  assert.deepEqual(about.links.map((l) => l.url).sort(), [
    'https://crackbrain-ed.github.io/waypoint-efb/',
    'https://creativecommons.org/licenses/by-sa/4.0/',
    'https://github.com/crackbrain-ed/waypoint-efb',
    'https://github.com/crackbrain-ed/waypoint-efb/blob/main/THIRD-PARTY-NOTICES.md',
    'https://github.com/crackbrain-ed/waypoint-efb/releases',
    'https://github.com/vatsimnetwork/simaware-tracon-project',
    'https://github.com/vatsimnetwork/vatspy-data-project',
  ]);
});

test('a switch of the window or of a notification goes through its route with the version, and turns when the core says so', async () => {
  const { holds, sent, press, on, text, end } = await open();
  delete holds.view.appVersions; delete holds.view.window.closeToTray; delete holds.view.notifications.sound; delete holds.view.window.startWithWindows;
  assert.equal(on('window-startWithWindows'), 'false', 'a core that does not name it has it off');
  assert.match(text('window-closeToTray'), /On: closing the window keeps wayPoint running in the tray\. Off: closing exits wayPoint, but not during a flight or while it is at work\./);
  for (const key of ['notify-wrongAltimeter', 'window-closeToTray', 'notify-sound', 'waypoint-appVersions']) assert.equal(on(key), 'true', `a core that does not name ${key} has it on`);
  for (const [key, id, url, body] of [
    ['window-onTop', 'set.window.onTop', '/api/setup/window', { on: !holds.view.window.onTop }], ['window-keepAwake', 'set.window.keepAwake', '/api/setup/window', { keepAwake: !holds.view.window.keepAwake }],
    ['window-closeToTray', 'set.window.closeToTray', '/api/setup/window', { closeToTray: false }], ['window-startWithWindows', 'set.window.startWithWindows', '/api/setup/window', { startWithWindows: true }], ['notify-sound', 'set.notify.sound', '/api/setup/notifications/sound', { on: false }],
    ['waypoint-appVersions', 'set.appVersions', '/api/setup/app-versions', { on: false }],
    ['notify-wrongAltimeter', 'set.notify', '/api/setup/notifications', { wrongAltimeter: false }], ['notify-needsYou', 'set.notify', '/api/setup/notifications', { needsYou: false }],
  ] as const) {
    const was = on(key);
    await press(key, id);
    const post = sent.pop()!;
    assert.deepEqual([post.url, post.body], [url, { version: holds.view.version, ...body }]);
    assert.equal(on(key), was, `${key} waits for the core`);
    await post.answer(refusal('x', 'Not saved.'), 409);
    await tick();
    assert.deepEqual([on(key), /Not saved\./.test(text(key))], [was, true]);
  }
  holds.view = { ...holds.view, notifications: { ...holds.view.notifications, wrongAltimeter: false, sound: false }, window: { ...holds.view.window, closeToTray: false, startWithWindows: true } };
  await press('notify-wrongAltimeter', 'set.notify');
  await sent.pop()!.answer(holds.view);
  await tick();
  assert.deepEqual([on('notify-wrongAltimeter'), on('notify-sound'), on('window-closeToTray'), on('window-startWithWindows')], ['false', 'false', 'false', 'true']);
  end();
});

const note = (row: HTMLElement) => row.querySelector('.wl-row__note')!.textContent;
const WINDOWS_OFF = "Windows doesn't show wayPoint's notifications. Switch them on in Windows Settings, System, Notifications.";
test('N4: the line under Where is what the core says of MSFS, and the tablet is added from there', async () => {
  const says = {
    ready: 'MSFS: ready', settling: 'MSFS: ready in a few seconds', silent: "MSFS: wayPoint's app in the tablet is not answering", noFlight: 'MSFS: waiting for a flight', notRunning: 'MSFS: not running',
    cantTell: "MSFS: not known whether it can show one now", add: 'MSFS: add wayPoint to the tablet first', missing: 'MSFS: wayPoint is not in the tablet. Phone and tablet says why.',
    adds: 'MSFS: close MSFS once, wayPoint then adds its app', updates: 'MSFS: close MSFS once, wayPoint then replaces its app',
  };
  for (const [state, words] of Object.entries(says)) {
    const { row, control, end } = await open({ notify: { state: state as keyof typeof says } });
    assert.deepEqual([state, note(row('notify-where')), !!control('notify-where', 'set.tablet.add')], [state, words, state === 'add']);
    end();
  }
  // Windows' own settings hide them: said beside what MSFS can do.
  for (const [state, words] of [['ready', says.ready], ['missing', says.missing.slice(0, -1)]] as const) {
    const { row, end } = await open({ notify: { state, windowsOff: true } });
    assert.equal(note(row('notify-where')), `${words}. ${WINDOWS_OFF}`);
    end();
  }
  const { row, press, sent, all, end } = await open({ notify: { state: 'add' } });
  await press('notify-where', 'set.tablet.add');
  assert.equal(sent.at(-1)!.url, '/api/tablet/add');
  all.notify = { state: 'adds' };
  await sent.pop()!.answer({ state: 'adds', wanted: true, unsure: false });
  await tick();
  assert.equal(note(row('notify-where')), says.adds, 'read again after the press');
  end();
  // It could not be read: no guess, and no press that may not fit.
  const none = await open({}, { fails: { notify: new Response(JSON.stringify(refusal('x', 'No.')), { status: 503 }) } });
  assert.deepEqual([note(none.row('notify-where')), !!none.control('notify-where', 'set.tablet.add'), !!none.control('notify-where', 'set.notify.read')], ["MSFS: not known whether it can show one now", false, true]);
  none.end();
});

test('N4: Where goes through its route with the version, and is Automatic for a core that does not name it', async () => {
  const { holds, sent, pick, text, end } = await open({ notify: { state: 'ready' } });
  delete holds.view.notifications.where;
  assert.match(text('notify-where'), /Automatic/);
  for (const [words, where] of [['Windows', 'windows'], ['MSFS', 'sim'], ['Both', 'both']] as const) {
    await pick('notify-where', words);
    const post = sent.pop()!;
    assert.deepEqual([post.url, post.body], ['/api/setup/notifications/where', { version: holds.view.version, where }]);
    holds.view = { ...holds.view, notifications: { ...holds.view.notifications, where } };
    await post.answer(holds.view);
    await tick();
    assert.ok(text('notify-where').includes(words), words);
  }
  end();
});

test('N4: Send a test says where it went, as the core answers, and never before', async () => {
  const { row, sent, press, pick, holds, text, end } = await open({ notify: { state: 'ready' } }), before = 'It also comes while wayPoint is in front.';
  assert.equal(note(row('notify-test')), before);
  for (const [went, words] of [[{ windows: true, sim: true }, 'Sent to Windows and MSFS'], [{ windows: false, sim: true }, 'Sent to MSFS'], [{ windows: true, sim: false }, 'Sent to Windows'], [{ windows: false, sim: true, windowsOff: true }, `Sent to MSFS. ${WINDOWS_OFF}`]] as const) {
    await press('notify-test', 'set.notify.test');
    // Pressed again and again while it is on its way: one goes out.
    for (let i = 0; i < 9; i++) await press('notify-test', 'set.notify.test');
    assert.equal(sent.length, 1);
    const post = sent.pop()!;
    assert.deepEqual([post.url, post.body ?? null, note(row('notify-test'))], ['/api/setup/notifications/test', null, 'Sending']);
    await post.answer(went);
    await tick();
    assert.equal(note(row('notify-test')), words);
  }
  await press('notify-test', 'set.notify.test');
  await sent.pop()!.answer(refusal('test-too-soon', 'Press again in a few seconds.'), 409);
  await tick();
  assert.ok(note(row('notify-test')) === before && text('notify-test').includes('Press again in a few seconds.'));
  await press('notify-test', 'set.notify.test');
  await sent.pop()!.answer(refusal('windows-off', WINDOWS_OFF), 503);
  await tick();
  assert.ok(note(row('notify-test')) === before && text('notify-test').includes(WINDOWS_OFF));
  // Another choice: the old answer says nothing about it.
  await press('notify-test', 'set.notify.test');
  await sent.pop()!.answer({ windows: true, sim: false });
  await tick();
  await pick('notify-where', 'MSFS');
  assert.equal(note(row('notify-test')), before);
  await sent.pop()!.answer(holds.view);
  end();
});

test('risk 3 and 9: a phone changes only the notifications and the look, reads no reset and no tablet, and says where the rest is changed', async () => {
  const { page, holds, has, on, row, text, end } = await open(PIN, { device: true, update: { state: 'newer', version: '1.0.15', build: 1 } });
  const own = page.all('.wl-page-settings [data-press^="set."], .wl-page-settings [data-press="update.press"]').map((e) => e.dataset.press);
  assert.deepEqual([...new Set(own)].sort(), ['set.bg.pick', 'set.chartsButton', 'set.copy', 'set.look.motion', 'set.look.tips', 'set.notify', 'set.notify.samples', 'set.page', 'set.section', 'set.sections', 'set.theme', 'set.toLogbook']);
  assert.deepEqual(holds.reads.filter((r) => r === 'reset' || r === 'tablet' || r === 'notify'), []);
  assert.deepEqual([has('tablet-app') || has('notify-test'), page.app.textContent!.includes("In the sim's tablet"), has('phone-code'), on('notify-away')], [false, false, false, 'true']);
  // V1f.12: the phone has wayPoint open already. The address stays for another one; the code for a camera is on the PC.
  assert.match(text('phone-address'), /^Open this on another phone or tablethttp:\/\/192\.168\.0\.20:48800/);
  for (const key of ['window-startWithWindows', 'window-onTop', 'window-closeToTray', 'window-keepAwake', 'notify-where', 'notify-sound', 'phone-on', 'pin', 'pin-after', 'backup-on', 'waypoint-version', 'waypoint-appVersions', 'reset-settings', 'reset-everything']) assert.ok(onlyOnPc(row(key)), key);
  assert.match(text('pin-after'), /15 minutes/);
  end();
});

test('V1f.7: while the first PIN is typed at the phone, the row PIN offers it no second time; closed there, it does', async () => {
  const { page, press, control, end } = await open();
  const ways = () => page.all('[data-press="set.pin.open"]').map((e) => e.textContent);
  assert.deepEqual(ways(), ['Set a PIN', 'Set']);
  await press('phone-on', 'set.pin.open');
  assert.deepEqual([ways(), page.all('.wl-pin-form').length], [['Close'], 1]);
  await press('phone-on', 'set.pin.open', 'Close');
  assert.deepEqual([ways(), page.all('.wl-pin-form').length], [['Set a PIN', 'Set'], 0]);
  await press('pin', 'set.pin.open', 'Set');
  assert.ok(control('phone-on', 'set.pin.open', 'Set a PIN'), 'from its own row the other way stays');
  end();
});

test('risk 2: the first PIN is set and the phone turned on; the PIN goes out once and is never on the page', async () => {
  const { page, row, press, sent, fields, save, holds, all, end } = await open();
  assert.ok(row('phone-on').querySelector<HTMLButtonElement>('[role="switch"]')!.disabled, 'not without a PIN');
  await press('phone-on', 'set.pin.open');
  const [first, second] = fields('phone-on');
  into(first, '2580'); into(second, '2581');
  save('phone-on');
  assert.deepEqual([sent.length, row('phone-on').textContent!.includes('The two PINs are different.')], [0, true]);
  into(second, '2580');
  save('phone-on');
  assert.ok(!document.documentElement.outerHTML.includes('2580'));
  const post = sent.pop()!;
  assert.deepEqual([post.url, post.body], ['/api/settings/pin', { pin: '2580' }]);
  Object.assign(all, { pin: { pinSet: true, lockAfterMinutes: 15 }, phone: { ...phoneOff, pinSet: true } });
  await post.answer({ pinSet: true, lockAfterMinutes: 15, token: 'example' });
  for (let i = 0; i < 5; i++) await tick();
  const turn = sent.pop()!;
  assert.deepEqual([turn.url, turn.body], ['/api/settings/phone', { on: true }]);
  holds.others = { ...all, phone: phoneOn() };
  await turn.answer(phoneOn());
  await tick();
  assert.ok(row('phone-address').textContent!.includes('http://192.168.0.20:48800'));
  assert.equal(page.all('.wl-pin-form').length, 0);
  assert.ok(!document.documentElement.outerHTML.includes('2580'));
  end();
});

test('risk 2: Change and Remove ask for the PIN of now; a wrong one stands at its field, a wait closes the fields, closing forgets', async () => {
  const { row, press, sent, fields, save, end } = await open(PIN);
  await press('pin', 'set.pin.open', 'Change');
  fields('pin').forEach((one, i) => into(one, ['1111', '2580', '2580'][i]));
  save('pin');
  const post = sent.pop()!;
  assert.deepEqual(post.body, { pin: '2580', current: '1111' });
  await post.answer(refusal('wrong-pin', 'Wrong PIN.'), 403);
  await tick();
  assert.equal(row('pin').querySelector('.wl-pin-field__error')!.textContent, 'Wrong PIN.');
  assert.ok(!document.documentElement.outerHTML.includes('1111'));
  save('pin');
  await sent.pop()!.answer(refusal('pin-wait', 'Wait.', { waitSeconds: 30 }), 429);
  await tick();
  assert.match(row('pin').textContent!, /Wait 30 s, then try again\./);
  assert.ok(fields('pin').every((f) => f.disabled));
  await press('pin', 'set.pin.open', 'Close');
  await press('pin', 'set.pin.open', 'Remove');
  assert.deepEqual(fields('pin').map((f) => f.value), ['']);
  end();
});

test('risk 2: what was typed to change the PIN is not in the question to remove it', async () => {
  const { press, fields, end } = await open(PIN);
  await press('pin', 'set.pin.open', 'Change');
  into(fields('pin')[0], '1111');
  await press('pin', 'set.pin.open', 'Remove');
  assert.deepEqual(fields('pin').map((f) => f.value), ['']);
  end();
});

test('V1b: where the current PIN is asked for, the way on without it is said once', async () => {
  const FORGOT = "Forgot it? Choose Remove PIN at wayPoint's icon in the Windows tray.", { page, press, end } = await open(PIN), times = () => page.app.textContent!.split(FORGOT).length - 1;
  assert.equal(times(), 0);
  for (const name of ['Change', 'Remove']) {
    await press('pin', 'set.pin.open', name);
    assert.equal(times(), 1, name);
    assert.doesNotMatch(page.app.textContent!, /You set the PIN here/);
  }
  end();
});

test('when the page locks is a list with all times of today, and a press sends the one that was chosen', async () => {
  const { row, sent, pick, all, end } = await open(PIN);
  await pick('pin-after', '1 hour');
  const post = sent.pop()!;
  assert.deepEqual([post.url, post.body], ['/api/settings/lock-after', { minutes: 60 }]);
  assert.match(row('pin-after').textContent!, /15 minutes/, 'as the core has it');
  Object.assign(all.pin, { lockAfterMinutes: 60 });
  await post.answer({ pinSet: true, lockAfterMinutes: 60 });
  await tick();
  assert.match(row('pin-after').textContent!, /1 hour/);
  end();
});

test('the phone: a refusal has its fix and changes nothing, another address is sent, the address and the command are copied', async () => {
  const { press, sent, on, text, pick, end } = await open({ ...PIN, phone: phoneOn({ addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }, { address: '192.168.0.21', name: 'Ethernet', preferred: false }], firewall: 'likely-blocked', fix: FIX }) });
  await press('phone-on', 'set.phone.on');
  assert.deepEqual(sent.at(-1)!.body, { on: false });
  await sent.pop()!.answer(refusal('port', 'The port is taken.', { fix: 'Close the other program.' }), 409);
  await tick();
  assert.deepEqual([on('phone-on'), /The port is taken\. Close the other program\./.test(text('phone-on'))], ['true', true]);
  await pick('phone-pick', 'Ethernet');
  assert.deepEqual(sent.at(-1)!.body, { on: true, address: '192.168.0.21' });
  await sent.pop()!.answer(phoneOn({ address: '192.168.0.21' }));
  await tick();
  assert.match(text('phone-address'), /no longer this PC's/);
  await press('phone-address', 'set.copy');
  assert.equal(board.text, 'http://192.168.0.20:48800');
  await press('phone-devices', 'set.phone.signOut');
  assert.equal(sent.pop()!.url, '/api/settings/phone/sign-out');
  end();
});

test('a second press of the same group while the first is on its way says so at its row and sends nothing', async () => {
  const { row, press, sent, end } = await open({ phone: phoneOn() });
  await press('phone-on', 'set.phone.on');
  await press('phone-devices', 'set.phone.signOut');
  await tick();
  assert.equal(sent.length, 1);
  assert.match(row('phone-devices').textContent!, /wayPoint is still at another change\./);
  end();
});

test('a phone without an address is told what to do, and away from the PC that it is done there', async () => {
  const problem = { code: 'example', message: 'Example reason.', fix: 'Switch phone access off and on again.' }, said = async (phone: Partial<ReturnType<typeof phoneOn>>, device: boolean) => {
    const { row, end } = await open({ phone: phoneOn({ url: null, ...phone }) }, { device }), text = row('phone-on').textContent!;
    end();
    return text;
  };
  const none = { address: null }, stopped = { listening: false, problem };
  assert.match(await said(none, false), /wayPoint found no address for your phone\. Connect this PC to your network, then switch this off and on again\./);
  assert.match(await said(none, true), /wayPoint found no address for your phone\. On the PC, connect to your network, then switch this off and on again\./);
  assert.doesNotMatch(await said(stopped, false), /on the PC/);
  assert.match(await said(stopped, true), /Example reason\. Switch phone access off and on again\. Do that on the PC\./);
});

/** The sentence and the presses of each state of the tablet's app. */
const tabletSays: Record<TabletView['state'], (v: TabletView) => [words: string, presses: string[]]> = {
  off: () => ["Show wayPoint in the tablet inside MSFS 2024. wayPoint adds one small app to your Community folder. An icon in the sim's toolbar comes with it.", ['Add to the tablet']],
  adds: ({ unsure }) => [unsure ? "wayPoint doesn't know if MSFS is running. wayPoint adds the app when MSFS is closed." : 'MSFS is running. wayPoint adds the app when MSFS is closed.', ['Stop']],
  updates: ({ unsure }) => [unsure ? "wayPoint doesn't know if MSFS is running. wayPoint updates the app when MSFS is closed." : 'MSFS is running. wayPoint updates the app when MSFS is closed.', ['Remove']],
  removes: ({ unsure }) => [unsure ? "wayPoint doesn't know if MSFS is running. wayPoint removes the app when MSFS is closed." : 'MSFS is running. wayPoint removes the app when MSFS is closed.', []],
  added: () => ['Added. MSFS shows it after its next start.', ['Remove']],
  notFound: ({ removing }) => [`wayPoint can't find your Community folder.${removing ? ' It removes the app once the folder is there.' : ''}`, ['Choose the folder']],
  foreign: ({ wanted }) => ["A folder named waypoint-efb is there and is not wayPoint's. wayPoint leaves it alone.", wanted ? ['Remove'] : []],
  failed: ({ wanted }) => ['Windows did not let wayPoint write there: Access is denied.', wanted ? ['Remove', 'Try again'] : ['Try again']],
  someLeft: () => ["Removed. Some files in that folder are not wayPoint's. They were left.", ['Add to the tablet']],
  leftOut: ({ wanted }) => ["This copy of wayPoint doesn't hold the app for the tablet.", wanted ? ['Remove'] : []],
};

test('risk 9: each state of the tablet has its sentence, letter for letter, and its presses', async () => {
  const states: TabletView[] = (Object.keys(tabletSays) as TabletView['state'][]).flatMap((state) => [true, false].flatMap((wanted) => [true, false].map((unsure) => (
    { state, wanted, unsure, removing: !wanted, reason: 'Access is denied.', folder: 'waypoint-efb' }))));
  for (const view of states) {
    const [words, presses] = tabletSays[view.state](view), { row, end } = await open({ tablet: view });
    assert.equal(tabletWords(view), words, view.state);
    assert.deepEqual([...row('tablet-app').querySelectorAll('button')].map((b) => b.textContent).sort(), presses, view.state);
    assert.ok(row('tablet-app').textContent!.includes(words), view.state);
    end();
  }
});

test('a press on the tablet goes to its route, and its answer is what stands', async () => {
  const { press, sent, text, end } = await open();
  await press('tablet-app', 'set.tablet.add');
  assert.equal(sent.at(-1)!.url, '/api/tablet/add');
  await sent.pop()!.answer({ state: 'added', wanted: true, unsure: false });
  await tick();
  assert.match(text('tablet-app'), /Added\. MSFS shows it after its next start\..*Remove it here before you uninstall wayPoint\./);
  end();
});

test('the backups: the words of today, Use it with the backup that was shown, and what came back', async () => {
  const at = '2026-01-02T10:00:00Z', notices: BackupNotice[] = [{ state: 'failed', why: 'noRoom', flight: 'XAMPLE1' }, { state: 'failed', why: 'cantWrite', flight: '' }, { state: 'failed', why: 'notWhole' }, { state: 'damaged', at, flights: 1 }, { state: 'replacing', at, flights: 12 }, { state: 'stuck', file: 'x.sqlite' }, { state: 'beside', file: 'x.sqlite' }];
  for (const n of notices) {
    const row = backupRows({ view: backupNow({ notice: n }), why: null, where: 'pc', back: null }).find((r) => r.key === 'backup-notice')!;
    assert.deepEqual({ title: row.label, body: row.note }, backupWords(n), n.state);
  }
  assert.match(backupWords(notices[4]).body, /^It is from .+\. The damaged file is kept\.$/);
  const { press, sent, text, control, end } = await open({ backup: backupNow({ notice: { state: 'damaged', at, flights: 12 } }) });
  assert.ok(control('backup-notice', 'set.backup.leave', 'Close'));
  await press('backup-notice', 'set.backup.use');
  assert.deepEqual([sent.at(-1)!.url, sent.at(-1)!.body], ['/api/backup/use', { at }]);
  await sent.pop()!.answer(backupNow());
  await tick();
  assert.match(text('backup-back'), /Your flights are back12 from the backup\. The damaged file is kept\./);
  await press('backup-on', 'set.backup.on');
  assert.deepEqual([sent.at(-1)!.url, sent.at(-1)!.body], ['/api/backup/switch', { on: false }]);
  end();
});

test('a notice of the core reads the backups again, and a PIN set elsewhere closes the open fields', async () => {
  const { page, press, holds, end } = await open(PIN), count = () => holds.reads.filter((r) => r === 'backup').length, before = count();
  await press('pin', 'set.pin.open', 'Change');
  const next = { ...settingsViews.top().snapshot, flight: null, backup: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } } as Parameters<typeof page.update>[0];
  page.update(next);
  await tick();
  assert.equal(count(), before + 1);
  page.update(next, false, { pinSet: false });
  await tick();
  assert.equal(page.all('.wl-pin-form').length, 0);
  end();
});

test('while a copy is made the page looks again until it is there, and then no more', async () => {
  const { holds, text, all, end } = await open({ backup: backupNow({ state: 'making' }) }), count = () => holds.reads.filter((r) => r === 'backup').length;
  const later = () => act(async () => { await new Promise((ok) => { setTimeout(ok, 1200); }); });
  await later();
  assert.equal(count(), 2);
  Object.assign(all, { backup: backupNow() });
  await later();
  assert.equal(count(), 3);
  await later();
  assert.equal(count(), 3);
  assert.match(text('backup-on'), /Last copy/);
  end();
});

test('risk 5: Erase everything needs the word and the second press; a refusal stands in the question', async () => {
  const { press, sent, end } = await open();
  await press('reset-everything', 'set.reset.open');
  assert.match(dialog().textContent!, /Goes.*Your settings.*Never touched.*nothing is cancelled/);
  assert.ok(!dialog().textContent!.includes('Stays'));
  assert.ok(dialog().textContent!.includes("wayPoint erases everything it keeps on this PC, and that can't be taken back. It goes back to its first start."));
  answer('Erase everything').click();
  assert.deepEqual([sent.length, answer('Erase everything').disabled], [0, true]);
  into(dialog().querySelector('input')!, 'eras');
  assert.ok(answer('Erase everything').disabled);
  into(dialog().querySelector('input')!, ' Erase ');
  act(() => dialog().querySelector<HTMLElement>('[role="switch"]')!.click());
  act(() => answer('Erase everything').click());
  assert.deepEqual([sent.at(-1)!.url, sent.at(-1)!.body], ['/api/reset', { kind: 'everything', word: ' Erase ', copy: true }]);
  await sent.pop()!.answer(refusal('copy', 'The copy could not be written.'), 409);
  await tick();
  assert.match(dialog().textContent!, /The copy could not be written\./);
  act(() => answer('Erase everything').click());
  await sent.pop()!.answer({ restarting: true, copy: null });
  await tick();
  assert.match(dialog().textContent!, /wayPoint restarts and opens its first start/);
  assert.ok(answer('Keep everything').disabled);
  end();
});

test('a reset is off in a flight, with the reason of the core', async () => {
  const { row, page, end } = await open({ reset: resetNow(false) });
  assert.ok(['reset-settings', 'reset-everything'].every((key) => row(key).querySelector('button')!.disabled));
  assert.match(page.app.textContent!, /Reset is off during a flight\./);
  end();
});

test('the version: a check that comes too early waits, an update is put in on the PC, and in flight it waits', async () => {
  const { press, sent, text, control, end } = await open({}, { update: { state: 'newer', version: '1.0.15', build: 1 } });
  assert.match(text('waypoint-version'), /wayPoint 1\.0\.15 is out/);
  await press('waypoint-version', 'update.press', 'Check now');
  assert.equal(sent.at(-1)!.url, '/api/update/check');
  await sent.pop()!.answer(refusal('too-early', 'Asked a moment ago.', { waitSeconds: 60 }), 429);
  await tick();
  assert.deepEqual([/Asked a moment ago\./.test(text('waypoint-version')), !!control('waypoint-version', 'update.press', 'Check now')], [true, false]);
  await press('waypoint-version', 'update.press', 'Update and restart');
  assert.equal(sent.pop()!.url, '/api/update/install');
  end();
  const flying = await open({}, { update: { state: 'newer', version: '1.0.15', build: 1 }, flying: true });
  assert.match(flying.text('waypoint-version'), /It can wait until after the flight\./);
  assert.equal(!!flying.control('waypoint-version', 'update.press', 'Update and restart'), false);
  // V1f.19: what can wait is not looked for again in flight; where no newer one is known, it can be. After the flight both are back.
  assert.equal(!!flying.control('waypoint-version', 'update.press', 'Check now'), false);
  flying.end();
  // At its end it waits until nothing of it is open, and then the update is there.
  const over = { ...load('on-stand').flight!, allOver: false }, newer = { state: 'newer', version: '1.0.15', build: 1 } as const;
  for (const [flight, finishing, says, install] of [[over, false, /It can wait until wayPoint has finished your flight\./, false], [{ ...over, closed: true }, true, /It can wait until wayPoint has finished your flight\./, false], [{ ...over, closed: true }, false, /is out/, true],
    [{ ...over, allOver: true }, true, /It can wait until wayPoint has finished your flight\./, false], [{ ...over, allOver: true }, false, /is out/, true]] as const) {
    const ended = await open({ reset: { ...resetNow(false), reason: 'wayPoint is still finishing your flight. Try again when it has.' } }, { update: newer, told: { flight, finishing } });
    assert.match(ended.text('waypoint-version'), says);
    assert.equal(!!ended.control('waypoint-version', 'update.press', 'Update and restart'), install);
    ended.end();
  }
  // What waits for the pilot is named with its place, also a flight that can't be saved.
  const report = { canSend: true, mayBeSent: false, afterRestart: true }, asks = load('vatsim-disconnect').flight!.asks, recorder = { ...load('on-stand').recorder, state: 'failed' as const };
  for (const [told, says] of [[{ flight: { ...over, report } }, 'Your flight report is still open. Answer it on Fly first.'], [{ flight: { ...over, report: { ...report, sends: 'works' as const } } }, 'It can wait until wayPoint has finished your flight.'],
    [{ flight: { ...over, asks } }, 'Your last flight still asks you something. Answer it on Fly first.'], [{ flight: over, recorder }, "wayPoint can't save your last flight. Press Fly on from here on Fly first."]] as const) {
    const ended = await open({}, { update: newer, told });
    assert.ok(ended.text('waypoint-version').includes(says), ended.text('waypoint-version'));
    ended.end();
  }
  for (const [state, build, newBuild, says] of [['installing', 4, true, /Getting wayPoint 1\.0\.22 build 4\./], ['ready', 4, true, /Version 1\.0\.22 build 4 is ready\./],
    ['installing', 1, false, /Getting wayPoint 1\.0\.22\./], ['ready', 1, false, /Version 1\.0\.22 is ready\./]] as const) {
    const again = await open({}, { update: { state, version: '1.0.22', build, newBuild } });
    assert.match(again.text('waypoint-version'), says);
    again.end();
  }
  const latest = await open({}, { update: { state: 'latest' }, flying: true });
  assert.ok(latest.control('waypoint-version', 'update.press', 'Check now'));
  latest.end();
});

test('what a reset waits for is read again as it changes, also with the page open', async () => {
  const over = load('on-stand').flight!;
  const waits = await open({ reset: resetNow(false) }, { told: { flight: { ...over, closed: true }, finishing: true } }), resets = () => waits.row('reset-settings').querySelector('button')!;
  assert.equal(resets().disabled, true);
  waits.all.reset = resetNow();
  waits.page.update({ ...waits.snapshot, finishing: false });
  await tick();
  assert.equal(resets().disabled, false);
  waits.end();
});

test('the newer versions of the apps: the day of the list, that it is too old, and no such line without a list', async () => {
  const { holds, press, sent, text, on, end } = await open();
  const told = async (appVersions: object) => {
    holds.view = { ...holds.view, appVersions: { on: true, ...appVersions } };
    await press('waypoint-appVersions', 'set.appVersions');
    await sent.pop()!.answer(holds.view);
    await tick();
    return text('waypoint-appVersions');
  };
  const says = 'Nothing about your apps is sent.';
  assert.ok((await told({})).includes(`Every 6 hours wayPoint fetches one list of version numbers from its GitHub project. It compares them on this PC. ${says}`));
  assert.doesNotMatch(await told({}), /List of/);
  assert.ok((await told({ made: '2026-12-26' })).includes(`${says}List of 26 Dec.`));
  assert.ok((await told({ made: '2026-12-01', tooOld: true })).includes(`${says}List of 1 Dec, too old to use.`));
  assert.ok((await told({ on: false, made: '2026-12-26' })).includes('List of 26 Dec.'));
  assert.equal(on('waypoint-appVersions'), 'false');
  end();
});

test('risk H2-R3: with a project saved the row says who is asked, and without one that nothing is sent', async () => {
  const { holds, press, sent, text, end } = await open();
  for (const [projects, says, not] of [[true, 'GitHub is asked only about the projects you named in Flows.', 'Nothing about your apps is sent.'], [undefined, 'Nothing about your apps is sent.', 'the projects you named'], [false, 'Nothing about your apps is sent.', 'the projects you named']] as const) {
    holds.view = { ...holds.view, appVersions: { on: true, projects } };
    await press('waypoint-appVersions', 'set.appVersions');
    await sent.pop()!.answer(holds.view);
    await tick();
    const told = text('waypoint-appVersions');
    assert.deepEqual([told.includes(says), told.includes(not)], [true, false], String(projects));
  }
  end();
});

test('K5-R2: a phone sees how the newer versions of the apps stand, and has no switch there', async () => {
  const { snapshot, view, catalogue, others: all } = settingsViews.waypointOnDevice();
  const { page, row, text, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others: all }, lock: { here: 'device', pinSet: true } });
  assert.match(text('waypoint-appVersions'), /^Tell me about newer versions of my appsOff.*List of 1 Jan\./);
  assert.ok(onlyOnPc(row('waypoint-appVersions')));
  assert.equal(page.all('[data-press="set.appVersions"]').length, 0);
  end();
});

test('what can\'t be read says so at its row with the reason, and Check again reads it', async () => {
  const failed = () => Response.json(refusal('x', 'The file is locked.'), { status: 500 }), fails: Record<string, Response> = Object.fromEntries(['phone', 'pin', 'backup', 'tablet', 'reset'].map((k) => [k, failed()]));
  const { text, press, on, end } = await open({}, { fails });
  for (const key of ['phone-on', 'pin', 'backup-on', 'tablet-app', 'reset']) assert.match(text(key), /Not read.*The file is locked\./, key);
  delete fails.backup;
  await press('backup-on', 'set.backup.read');
  await tick();
  assert.equal(on('backup-on'), 'true');
  end();
});

test('without the setup the phone, the backup, the report and the reset are there all the same', async () => {
  const { has, page, section, end } = await open({}, { fails: { setup: Response.json(refusal('x', 'Broken.'), { status: 500 }) } });
  assert.deepEqual([has('window-onTop'), has('phone-on'), has('backup-on'), has('reset-settings')], [false, true, true, true]);
  section('wayPoint');
  assert.ok(page.button('Report a problem') && page.button('Suggest an improvement'));
  end();
});
