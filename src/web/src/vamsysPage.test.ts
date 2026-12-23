import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, clipboard, close, render, type Page } from './testing/dom.ts';
import { askQueue } from './asks.ts';
import { field, input, openAccount, type as typeInto } from './testing/flows.ts';
import { load, loadSetup, vamsysNames } from './testing/snapshots.ts';

after(close);

const tick = () => act(async () => {});

function type(page: Page, selector: string, value: string) {
  const field = page.find<HTMLInputElement>(selector);
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, value);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

test('every vAMSYS state draws a page and an ask bar', () => {
  for (const name of vamsysNames) {
    const page = render(load(name));
    assert.ok(page.app.querySelector(':is(.ol-ask, .ol-step__ask)'), `${name} has an ask`);
    page.unmount();
  }
});

test('the booking ask leads to vAMSYS, with nothing to copy and no route before the plan is there', () => {
  const page = render(load('vamsys-book'));
  page.click(page.button('Other ways'));
  assert.ok(page.button('Open vAMSYS'));
  assert.equal(page.all('.ol-ask__copy button').length, 0);
  assert.doesNotMatch(page.text(), /wayPoint books|within 15 s|when you come back/);
  page.unmount();
});

test('the booking buttons post the open and the read', async () => {
  const page = render(load('vamsys-book'));
  page.click(page.button('Other ways'));
  page.click(page.button('Open vAMSYS'));
  await tick();
  page.click(page.button("I've booked it"));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'open' }, { type: 'read' }]);
  page.unmount();
});

test('a mismatched start of Pegasus takes the bar back in amber', () => {
  const page = render(load('vamsys-pegasus-amber'));
  const bar = page.find('.ol-ask');
  assert.match(bar.className + (bar.getAttribute('data-tone') ?? ''), /warning/);
  assert.ok(page.button('Open Pegasus'));
  page.unmount();
});

test('amber takes the bar back from an ask brought forward by hand', () => {
  // With a second open ask behind the one of Pegasus, to be brought forward.
  const withLater = (name: 'vamsys-pegasus-start' | 'vamsys-pegasus-amber') => {
    const snapshot = load(name);
    const asks = snapshot.flight!.asks!;
    asks.push({ ...asks.find((a) => a.id === 'startPegasus')!, id: 'connect', title: 'Connect to VATSIM in vPilot', state: 'waiting', amber: false });
    return snapshot;
  };
  const calm = withLater('vamsys-pegasus-start');
  const page = render(calm);
  const later = page.all('.wp-ask-queue__item[data-state="later"] button')[0];
  assert.ok(later, 'the calm flight has an ask behind the open one');
  page.click(later);
  assert.doesNotMatch(page.find(':is(.ol-ask, .ol-step__ask)').getAttribute('data-tone') ?? '', /warning/);
  assert.notEqual(page.find(':is(.ol-ask__title, .ol-step__title)').textContent, 'Start the flight in Pegasus');
  page.update(withLater('vamsys-pegasus-amber'));
  assert.equal(page.find(':is(.ol-ask, .ol-step__ask)').getAttribute('data-tone'), 'warning');
  assert.equal(page.find(':is(.ol-ask__title, .ol-step__title)').textContent, 'Start the flight in Pegasus');
  // Chosen again by hand after it turned amber, the other ask stays in front.
  page.click(page.all('.wp-ask-queue__item[data-state="later"] button')[0]);
  const chosen = page.find(':is(.ol-ask__title, .ol-step__title)').textContent;
  assert.notEqual(chosen, 'Start the flight in Pegasus');
  page.update(withLater('vamsys-pegasus-amber'));
  assert.equal(page.find(':is(.ol-ask__title, .ol-step__title)').textContent, chosen);
  page.unmount();
});

test('the last ask can be closed by hand when the log does not say', async () => {
  const page = render(load('vamsys-complete'));
  page.click(page.button('Done'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'done', ask: 'completePegasus' }]);
  page.unmount();
});

test('the airline flight asks for no callsign: the chain books, and nothing asks for a callsign', () => {
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, airline: 'saved', featured: 'vamsysOffline' };
  const page = render(snapshot);
  assert.equal(page.find('.fx-chain__name').textContent, 'Book');
  assert.equal(page.all('#fly-callsign').length, 0);
  assert.equal(page.all('[data-row="callsign"]').length, 0);
  page.unmount();
});

const SITE = "Your airline's site address";

test('the vAMSYS account saves the airline site from where it is', async () => {
  const page = render(load('start-empty'), { setup: loadSetup('vamsys-connections') });
  await openAccount(page, 'vAMSYS');
  assert.match(input(page, SITE).value, /airline\.example/);
  typeInto(input(page, SITE), 'https://other.example');
  page.click(page.button(`Save: ${SITE}`));
  await tick();
  assert.deepEqual(page.setupPosts, [['airline', { value: 'https://other.example' }]]);
  page.unmount();
});

test('the ticket names both aircraft while the filing is asked for', () => {
  const snapshot = load('vamsys-submit');
  const flight = snapshot.flight!;
  flight.checks = flight.checks!.map((c) => (c.id === 'aircraft' ? { ...c, state: 'differs', note: 'plan has XTWN, you picked XEXB' } : c));
  const page = render(snapshot);
  assert.ok(page.text('.ol-tk').includes('plan has XTWN, you picked XEXB'));
  page.unmount();
});

test('Connections and the end of first run survive an address that is not a URL', async () => {
  const { siteHost } = await import('./setup.ts');
  assert.equal(siteHost('https://site.1'), 'https://site.1');
  assert.equal(siteHost('https://va.example.com/crew'), 'va.example.com');
  assert.equal(siteHost(null), undefined);
});

/** What the ask bar says: title, line, closing words and buttons. */
const line = (page: Page) => page.text(':is(.ol-ask__line, .ol-step__now)');
/** The ask's own words: the card's when there is one, else the step's. */
const bar = (page: Page) => [page.text(page.all('.ol-ask').length ? '.ol-ask__title' : '.ol-step__title'), page.text(page.all('.ol-ask').length ? '.ol-ask__line' : '.ol-step__now'), page.all(page.all('.ol-ask').length ? '.ol-ask .ol-ask__see' : '.ol-ask__see').at(-1)!.textContent,
  page.all(`${page.all('.ol-ask').length ? '.ol-ask ' : ''}.ol-ask__actions button:not([aria-controls])`).map((b) => b.textContent!.trim()).join(', ')];

const pegasus = 'In Pegasus press Next, then Start Flight.';

test('each airline ask says its own words', () => {
  const booking = (network: string) => ['Book your flight in vAMSYS',
    `Pick your flight in your browser, set network ${network} and SimBrief on, then press Create Booking. Come back and press I've booked it: wayPoint then reads the plan.`,
    'Nothing is read until you press', "Open vAMSYS, Skip booking, I've booked it"];
  const table: [Parameters<typeof load>[0], string[]][] = [
    ['vamsys-jumpseat', ['Jumpseat to XEXA first', 'wayPoint last saw you arrive at XEXB. This flight starts at XEXA.',
      'Press Done, or it closes when your booking is seen', 'Not this time, Done']],
    ['vamsys-book', booking('VATSIM')],
    ['vamsys-book-offline', booking('Offline')],
    ['vamsys-submit', ['Submit the filing', "Your airline's site opens, and Send to VATSIM on your booking files the plan.",
      'wayPoint will see it, about 2 min after Submit', 'Skip filing, File it myself']],
    ['vamsys-refresh', ['Refresh Pegasus, your booking is ready', 'In Pegasus press refresh, so your booking shows.',
      "wayPoint can't see it: press Done", 'Not this time, Done']],
    ['vamsys-pegasus-start', ['Start the flight in Pegasus', pegasus, 'wayPoint will see it', 'Not this time, Done']],
    ['vamsys-pegasus-amber', ['Start the flight in Pegasus', 'Parking brake released. wayPoint needs you: start the flight in Pegasus now, or tap Done if it already tracks.',
      'wayPoint will see it', 'Done, Not this time, Open Pegasus']],
    ['vamsys-complete', ['Complete the flight in Pegasus', 'In Pegasus press Complete Flight, then Submit. wayPoint never files it for you.',
      'wayPoint will see it', 'Not this time, Done']],
  ];
  for (const [name, words] of table) {
    const page = render(load(name));
    assert.deepEqual(bar(page), words, name);
    if (name === 'vamsys-jumpseat') assert.doesNotMatch(page.text(':is(.ol-ask, .ol-step__ask)'), /can't see/);
    page.unmount();
  }
});

test('a Pegasus ask that names Done has the button, before Open Pegasus was pressed too', () => {
  const doubted = load('vamsys-pegasus-start');
  doubted.flight!.asks!.find((a) => a.id === 'startPegasus')!.line = "Pegasus hasn't started the flight. Start it there, or tap Done again to close this.";
  for (const snapshot of [load('vamsys-pegasus-amber'), doubted]) {
    const page = render(snapshot);
    assert.match(page.text(':is(.ol-ask__line, .ol-step__now)'), /tap Done/);
    if (snapshot !== doubted) page.click(page.button('Other ways'));
    page.click(page.button('Done'));
    assert.deepEqual(page.planned, [{ type: 'done', ask: 'startPegasus' }]);
    page.unmount();
  }
});

test("without the log the Pegasus asks say wayPoint can't see them", () => {
  for (const [name, words] of [['vamsys-pegasus-start', "wayPoint can't see it: press Done"],
    ['vamsys-pegasus-amber', "wayPoint can't see this"], ['vamsys-complete', "wayPoint can't see it: press Done"]] as const) {
    const snapshot = load(name);
    for (const ask of snapshot.flight!.asks!) if (ask.id.endsWith('Pegasus')) ask.kind = 'done';
    const page = render(snapshot);
    assert.equal(page.text('.ol-ask__see'), words, name);
    page.unmount();
  }
});

test('the airline filing opens the site, or only says where', async () => {
  const page = render(load('vamsys-submit'));
  page.click(page.button('File it myself'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'filingOpen' }]);
  const none = load('vamsys-submit');
  none.flight!.network!.filing.canOpen = false;
  page.update(none);
  assert.equal(line(page), "Press Send to VATSIM on your booking at your airline's site.");
  assert.deepEqual(page.all('.ol-ask__actions button').map((b) => b.textContent!.trim()), ['Skip filing']);
  page.unmount();
});

test('an airline whose bookings have no button for it is filed as a flight without one', () => {
  const snapshot = load('vamsys-submit');
  snapshot.flight!.network!.filing.onBooking = false;
  snapshot.flight!.asks!.find((a) => a.id === 'submitFiling')!.line = 'Press File it myself: myVATSIM opens, filled in from your plan, and Submit there files it.';
  const page = render(snapshot);
  assert.match(line(page), /myVATSIM opens, filled in from your plan, and Submit there files it\.$/);
  const none = structuredClone(snapshot);
  none.flight!.network!.filing.canOpen = false;
  page.update(none);
  assert.equal(line(page), 'Submit the filing at myVATSIM.');
  page.unmount();
});

test('no amber ask shows in a critical phase', () => {
  const snapshot = load('vamsys-pegasus-amber');
  snapshot.flight!.quiet = true;
  assert.equal(askQueue(snapshot, null).current, null);
  assert.equal(askQueue(snapshot, null, 'startPegasus').current, null);
  const page = render(snapshot);
  assert.equal(page.all(':is(.ol-ask, .ol-step__ask)').length, 0);
  page.unmount();
});

test('the booking is told before the jumpseat', () => {
  const page = render(load('vamsys-jumpseat'));
  const after = load('vamsys-jumpseat');
  for (const ask of after.flight!.asks!) {
    if (ask.id === 'jumpseat' || ask.id === 'makePlan') Object.assign(ask, { state: 'seen', closedAt: after.now, fact: `${ask.id} is seen.` });
  }
  page.update(after);
  assert.match(page.text('.wp-toast'), /makePlan is seen\./);
  assert.doesNotMatch(page.text('.wp-toast'), /jumpseat is seen/);
  page.unmount();
});

test("on the stand only the stand's asks are open", () => {
  const snapshot = load('vamsys-complete');
  const queue = askQueue(snapshot, null);
  assert.equal(queue.current!.id, 'completePegasus');
  assert.deepEqual(queue.later, []);
  const page = render(snapshot);
  assert.equal(page.all('.wp-ask-queue__item[data-state="later"]').length, 0);
  page.more('Flight record');
  const waiting = page.all('.wp-stage--ask').filter((row) => row.textContent!.includes('Waiting'));
  assert.deepEqual(waiting.map((row) => row.querySelector('.wp-stage__name')!.textContent), ['Ask · Complete the flight in Pegasus']);
  page.unmount();
});

test('the vAMSYS account asks for a missing airline site and keeps a refused one in view', async () => {
  const view = { ...loadSetup('vamsys-connections'), airline: 'none' as const, airlineSite: null };
  const page = render(load('start-empty'), { setup: view, postSetup: async () => { throw new Error('That is not a site address.'); } });
  await openAccount(page, 'vAMSYS');
  assert.match(field(page, SITE).querySelector('.wp-field__help')!.textContent!, /If you fly for several airlines, wayPoint lists them here once you are signed in\.$/);
  typeInto(input(page, SITE), 'nonsense');
  page.click(page.button(`Save: ${SITE}`));
  await tick();
  assert.match(field(page, SITE).querySelector('.wp-field__error')!.textContent!, /That is not a site address\./);
  assert.equal(input(page, SITE).value, 'nonsense');
  page.unmount();
});

const copied = async (page: Page) => {
  page.click(page.all('.ol-ask__more')[0]);
  const values: string[] = [];
  for (const fact of page.all('.ol-ask__copy button')) {
    page.click(fact);
    await tick();
    values.push(clipboard.text);
  }
  return values;
};

test('the stopped ask hands over the departure time and Create Booking', async () => {
  clipboard.refuse = false;
  const page = render(load('vamsys-window-stopped'));
  assert.deepEqual(await copied(page), ['XEXA', 'XEXB', 'X-EXMP', 'XTWN', '11:00', 'VATSIM', 'Create Booking']);
  assert.deepEqual(page.all('.ol-ask__copy button').map((f) => f.firstChild!.textContent!.trim()),
    ['From', 'To', 'Reg', 'Type', 'Departure', 'Network', 'Then press']);
  assert.equal(line(page), 'You are not signed in to vAMSYS. wayPoint goes on by itself after that.');
  assert.ok(page.button('Sign in to vAMSYS'));
  assert.throws(() => page.button('Open booking page'));
  page.unmount();
});

test('the window states have their title and line', () => {
  for (const [name, title] of [
    ['vamsys-window-working', 'Booking on vAMSYS'],
    ['vamsys-window-stopped', 'Book XEXA to XEXB in vAMSYS'],
    ['vamsys-window-booked', 'Making the plan'],
  ] as const) {
    const snapshot = load(name);
    const page = render(snapshot);
    assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), title);
    assert.ok(snapshot.flight!.asks!.some((a) => a.line.startsWith(line(page).slice(0, 12))), name);
    page.unmount();
  }
});

test('offline the copied network says Offline', async () => {
  const offline = load('vamsys-window-stopped');
  offline.flight!.start!.scenario = 'vamsysOffline';
  const page = render(offline);
  assert.equal((await copied(page))[5], 'Offline');
  page.unmount();
});

test('no press is asked for while the booking may exist', () => {
  for (const name of ['vamsys-window-booked', 'vamsys-window-stopped']) {
    const snapshot = load(name);
    snapshot.flight!.asks!.find((a) => a.id === 'makePlan')!.mayBeBooked = true;
    const page = render(snapshot);
    for (const more of page.all('.ol-ask__more')) page.click(more);
    // What to type is handed over only where the pilot may still have to type it: not once it is booked.
    assert.equal(/Departure/.test(page.all('.ol-ask__copy').map((c) => c.textContent).join()), name === 'vamsys-window-stopped', name);
    assert.doesNotMatch(page.text('.ol-step'), /Then press/);
    page.unmount();
  }
});

test('markup in a line from the booking page stays text', () => {
  const snapshot = load('vamsys-window-stopped');
  snapshot.flight!.asks![0].line = 'vAMSYS says <img src=x onerror=1>';
  const page = render(snapshot);
  assert.equal(line(page), 'vAMSYS says <img src=x onerror=1>');
  assert.equal(page.app.querySelector('.ol-page img'), null);
  page.unmount();
});

test('a stop takes the bar back from an ask brought forward by hand', () => {
  const page = render(load('vamsys-window-working'));
  page.click(page.all('.wp-ask-queue__item[data-state="later"] button')[0]);
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Load the aircraft at XEXA');
  page.update(load('vamsys-window-stopped'));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Book XEXA to XEXB in vAMSYS');
  // Brought forward again while it stays stopped, the other ask stays in front.
  page.click(page.all('.wp-ask-queue__item[data-state="later"] button')[0]);
  page.update(load('vamsys-window-stopped'));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Load the aircraft at XEXA');
  page.unmount();
});

test('behind a start ask, a booking ask brought forward by hand stays in front when it stops', () => {
  const behindStart = (name: 'vamsys-window-working' | 'vamsys-window-stopped') => {
    const snapshot = load(name);
    const asks = snapshot.flight!.asks!;
    Object.assign(asks.find((a) => a.id === 'makePlan')!, { state: 'waiting' });
    asks.unshift({ id: 'startActiveSky', state: 'current', kind: 'seen', title: 'Start Active Sky', line: 'Start it.',
      raisedAt: snapshot.now, closedAt: null, fact: null, canDone: true, amber: false });
    return snapshot;
  };
  const page = render(behindStart('vamsys-window-working'));
  page.click(page.all('.wp-ask-queue__item[data-state="later"] button').find((b) => b.textContent!.includes('Booking your flight'))!);
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Booking on vAMSYS');
  page.update(behindStart('vamsys-window-stopped'));
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'Book XEXA to XEXB in vAMSYS');
  page.unmount();
});
