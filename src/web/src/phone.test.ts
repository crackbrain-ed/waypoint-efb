import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError, type PhoneView } from './answer.ts';
import { act, clipboard, close, render, window, type Page } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { differentPin, newPin } from './testing/pins.ts';
import { qrModules } from './qr.ts';
import { modulesFromPath } from './testing/qrRead.ts';

const PIN = newPin();
after(close);
const tick = () => act(async () => {});
const unlocked = { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0 };
const onDevice = { ...unlocked, here: 'device' as const };

const view = (change: Partial<PhoneView> = {}): PhoneView => ({
  on: false, listening: false, pinSet: true, here: 'pc', port: 9317,
  addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }], address: null, url: null,
  firewall: null, fix: null, devices: 0, problem: null, cantTell: false, ...change,
});
const listening = (change: Partial<PhoneView> = {}) => view({
  on: true, listening: true, address: '192.168.0.20', url: 'http://192.168.0.20:9317/', firewall: 'open', ...change,
});

function type(page: Page, selector: string, value: string) {
  const input = page.find<HTMLInputElement>(selector);
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

async function phoneTab(page: Page) {
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Settings')!);
  await tick();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Phone and tablet')!);
  await tick();
}

const open = async (options: Parameters<typeof render>[1] = {}) => {
  const setup = { ...loadSetup('connections'), wallpaper: { picture: 'dusk-city', strength: 45, tint: 'theme' as const, plainInFlight: false, own: [] } };
  const page = render(load('start-empty'), { lock: unlocked, setup, ...options });
  await phoneTab(page);
  return page;
};

const card = (page: Page) => page.find('[aria-label="Phone and tablet"]');
const mySwitch = (page: Page) => page.find<HTMLButtonElement>('[role="switch"][aria-label="Open wayPoint on my phone or tablet"]');

test('the Phone and tablet tab shows the switch off by default', async () => {
  const page = await open({ phone: { get: async () => view() } });
  assert.equal(mySwitch(page).getAttribute('aria-checked'), 'false');
  assert.equal(page.all('.wp-qr').length, 0);
  page.unmount();
});

test('without a PIN the switch offers to set one and then turns on', async () => {
  const calls: string[] = [];
  let state = view({ pinSet: false });
  const page = await open({
    lock: { ...unlocked, pinSet: false },
    phone: {
      get: async () => state,
      set: async (on) => { calls.push(`phone ${on}`); state = listening(); return state; },
    },
    pin: { set: async (pin) => { calls.push(`pin ${pin}`); } },
  });
  assert.equal(mySwitch(page).disabled, true);
  assert.match(card(page).textContent!, /Set a PIN first: phones and tablets need it\./);
  page.click(page.button('Set PIN'));
  type(page, '#phone-pin-new', PIN);
  type(page, '#phone-pin-repeat', differentPin(PIN));
  page.click(page.button('Save PIN and turn on'));
  assert.deepEqual(calls, []);
  type(page, '#phone-pin-repeat', PIN);
  page.click(page.button('Save PIN and turn on'));
  await tick();
  assert.deepEqual(calls, [`pin ${PIN}`, 'phone true']);
  assert.equal(mySwitch(page).getAttribute('aria-checked'), 'true');
  page.unmount();
});

test('on shows the address, its QR code and Copy', async () => {
  const fetched: unknown[][] = [];
  const real = globalThis.fetch;
  globalThis.fetch = ((...args: unknown[]) => { fetched.push(args); return real(...(args as Parameters<typeof fetch>)); }) as typeof fetch;
  const page = await open({ phone: { get: async () => listening() } });
  assert.equal(page.text('.wp-phone__address'), 'http://192.168.0.20:9317/');
  assert.equal(page.find('.wp-qr').getAttribute('aria-label'), 'QR code for http://192.168.0.20:9317/');
  page.click(page.button('Copy the address'));
  await tick();
  assert.equal(clipboard.text, 'http://192.168.0.20:9317/');
  // The card below it asks wayPoint about the sim's tablet; the QR code asks nobody.
  assert.deepEqual(fetched.filter(([address]) => address !== '/api/tablet'), []);
  globalThis.fetch = real;
  page.unmount();
});

test('several addresses offer a choice that posts the address', async () => {
  const posted: [boolean, string | undefined][] = [];
  const two = listening({ addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }, { address: '10.0.0.20', name: 'Ethernet', preferred: false }] });
  const page = await open({ phone: { get: async () => two, set: async (on, address) => { posted.push([on, address]); return two; } } });
  page.click(page.find('#phone-address'));
  const options = page.all('[role="option"]');
  assert.deepEqual(options.map((o) => o.textContent), ['Wi-Fi — 192.168.0.20', 'Ethernet — 10.0.0.20']);
  page.click(options[1]);
  await tick();
  assert.deepEqual(posted, [[true, '10.0.0.20']]);
  page.unmount();
});

test("a likely blocked firewall shows the command to run; can't tell says so", async () => {
  const fix = 'netsh advfirewall firewall add rule name="wayPoint" dir=in action=allow protocol=TCP localport=9317 profile=private';
  const blocked = await open({ phone: { get: async () => listening({ firewall: 'likely-blocked', fix }) } });
  assert.match(blocked.text('.wp-phone__firewall'), /Windows Firewall will probably stop phones\. In an administrator terminal, run:/);
  assert.equal(blocked.text('.wp-phone__command code'), fix);
  assert.ok(blocked.button('Copy the command'));
  blocked.unmount();
  const unsure = await open({ phone: { get: async () => listening({ firewall: 'cant-tell', fix }) } });
  assert.match(unsure.text('.wp-phone__firewall'), /wayPoint can't tell whether Windows Firewall lets phones in/);
  unsure.unmount();
  const fine = await open({ phone: { get: async () => listening() } });
  assert.equal(fine.all('.wp-phone__firewall').length, 0);
  fine.unmount();
});

test('a bind problem is shown in plain words', async () => {
  const message = "wayPoint can't listen on 192.168.0.20:9317: another program uses port 9317.";
  const page = await open({ phone: { get: async () => view({ on: true, problem: { code: 'phone-unavailable', message, fix: null } }) } });
  assert.match(card(page).textContent!, /another program uses port 9317/);
  assert.equal(page.all('.wp-qr').length, 0);
  page.unmount();
});

test('a refusal leaves the switch as it was, with its words and fix', async () => {
  const page = await open({
    phone: {
      get: async () => view(),
      set: async () => { throw new CoreError("wayPoint can't listen on 192.168.0.20:9317: another program uses port 9317.", 503, 'phone-unavailable', 0, 'Start wayPoint with another --port.'); },
    },
  });
  page.click(mySwitch(page));
  await tick();
  assert.equal(mySwitch(page).getAttribute('aria-checked'), 'false');
  assert.match(page.text('[role="alert"]'), /another program uses port 9317\. Start wayPoint with another --port\./);
  page.unmount();
});

test('on a device the switch says it is changed on the PC, and the address stays', async () => {
  const page = await open({ lock: onDevice, phone: { get: async () => listening({ here: 'device', devices: 2 }) } });
  assert.equal(mySwitch(page).disabled, true);
  assert.match(card(page).textContent!, /Turned on and off on the PC\./);
  assert.equal(page.all('.wp-qr').length, 1);
  assert.equal(page.all('button').filter((b) => b.textContent === 'Sign out all').length, 0);
  page.unmount();
});

test('on the PC Sign out all asks the core', async () => {
  let signedOut = 0;
  const page = await open({ phone: { get: async () => listening({ devices: 2 }), signOut: async () => { signedOut++; return listening({ devices: 0 }); } } });
  assert.match(page.text('.wp-phone__devices'), /Signed-in phones and tablets: 2/);
  page.click(page.button('Sign out all'));
  await tick();
  assert.equal(signedOut, 1);
  assert.match(page.text('.wp-phone__devices'), /Signed-in phones and tablets: 0/);
  page.unmount();
});

test('on a device the PC-only controls say on the PC', async () => {
  // The PIN card.
  const page = await open({ lock: onDevice, phone: { get: async () => view({ here: 'device' }) }, pin: { get: async () => ({ pinSet: true, lockAfterMinutes: 5 }) } });
  assert.match(page.text('[aria-label="PIN"]'), /The PIN is changed on the PC\./);
  assert.deepEqual(page.all('[aria-label="PIN"] button:not(.wp-tip__trigger)').map((b) => b.textContent), []);
  assert.equal(page.all('.wp-list-row__meta').some((m) => m.textContent === '5 minutes'), true);
  // The window card.
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Window')!);
  await tick();
  assert.match(page.text('[aria-label="The window"]'), /Window settings are changed on the PC\./);
  assert.equal(page.find<HTMLButtonElement>('[aria-label="Keep wayPoint on top"]').disabled, true);
  page.unmount();
});

test('on a device the wallpaper has no "Add your own" and says where to do it', async () => {
  const page = await open({ lock: onDevice, phone: { get: async () => view({ here: 'device' }) } });
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Appearance')!);
  await tick();
  assert.equal(page.all('.wp-wall__grid input[type="file"]').length, 0);
  assert.match(page.text('[aria-label="Wallpaper"]'), /Add your own pictures on the PC\./);
  page.unmount();
  const pc = await open({ phone: { get: async () => view() } });
  pc.click(pc.all('.wp-tab').find((a) => a.textContent!.trim() === 'Appearance')!);
  await tick();
  assert.equal(pc.all('.wp-wall__grid input[type="file"]').length, 1);
  pc.unmount();
});

test("on a device vPilot's Stop is pressed and sent", () => {
  const s = load('vatsim-connect');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'connect')!, {
    state: 'current', title: 'Connecting as XAMPLE1', line: 'Press Stop to connect yourself.', said: true, countdown: { round: 2, secondsLeft: 7 },
  });
  const page = render(s, { lock: onDevice });
  page.click(page.button('Stop'));
  assert.deepEqual(page.stops, [[s.flight!.id, 2]]);
  page.unmount();
});

test('the core\'s one-line fix reaches the error the page throws', async () => {
  const real = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({ error: { code: 'phone-unavailable', message: 'Port in use.' }, fix: 'Start wayPoint with another --port.' }), { status: 503 })) as typeof fetch;
  try {
    const { postPhone } = await import('./answer.ts');
    await assert.rejects(postPhone(true), (e: { code: string; fix: string | null }) => e.code === 'phone-unavailable' && e.fix === 'Start wayPoint with another --port.');
  } finally { globalThis.fetch = real; }
});

test('the QR encodes exactly the address shown', async () => {
  const page = await open({ phone: { get: async () => listening() } });
  await phoneTab(page);
  const shown = page.text('.wp-phone__address');
  assert.match(shown, /^http:\/\/(\d{1,3}\.){3}\d{1,3}:\d+\/$/);
  const d = page.find('.wp-qr__ink').getAttribute('d')!;
  assert.deepEqual(modulesFromPath(d, 4), qrModules(shown));
  page.unmount();
});

test("no LAN address says so and no QR", async () => {
  const page = await open({ phone: { get: async () => view({ on: true, addresses: [], cantTell: true }) } });
  await phoneTab(page);
  assert.equal(page.all('.wp-qr').length, 0);
  assert.equal(page.all('.wp-phone__address').length, 0);
  assert.match(page.text('.wp-phone__cant-tell'), /wayPoint found no address for your phone\. Is this PC on your network\?/);
  page.unmount();
});
