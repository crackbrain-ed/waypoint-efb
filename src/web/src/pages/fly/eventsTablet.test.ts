// The page of the events as the tablet in the sim has it: what would open on the PC asks first, and no link leads out of the page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { act, close, document } = await import('../../testing/dom.ts');
const { tick } = await import('../../testing/line.ts');
const { eventsViews } = await import('../../testing/eventsViews.ts');
const { eventsView, own } = await import('../../testing/eventsViews.ts');
const { openLine } = await import('../../testing/line.ts');
const { load } = await import('../../testing/snapshots.ts');
const { openEvents } = await import('../../testing/openEvents.ts');

after(close);
const dialog = () => document.querySelector('.wl-dialog');
const answer = async (n: number) => { const all = [...dialog()!.querySelectorAll<HTMLButtonElement>('.wl-dialog__actions button')]; act(() => { all.at(n)!.click(); }); await tick(); };

test("the tablet: each event's name opens the page that today's panel opens, on the PC; under a chosen flight as well", async () => {
  const p = await openEvents(eventsViews.full(), { lock: { here: 'device' }, opened: false }), sent = () => p.sent.filter((x) => !/events|sessions\/check|airline\/read/.test(x.url)).map((x) => [x.url, x.body]);
  try {
    assert.equal(p.page.all('a[href^="http"]').length, 0, 'its browser follows no link');
    const press = async (names: string[]) => { for (const name of names) { const at = p.page.all('[data-press="evt.site"]').find((e) => (e.getAttribute('aria-label') ?? e.textContent!).includes(name)); assert.ok(at, name); p.page.click(at); await tick(); await answer([...dialog()!.querySelectorAll('.wl-dialog__actions button')].findIndex((b) => b.textContent !== 'Not now')); await p.sent.at(-1)!.answer({}, 202); await tick(); } };
    await press(['Example Summer Tour', 'Example Morning']);
    await p.press('evt.open', 'Event at');
    await press(['Example Bonus Field', 'Example Summer Tour', 'Example Morning']);
    // By its name, as components/EventsPanel.tsx has the PC open it (onThePc.test.ts): never by an address.
    const page = (name: string, id: string) => ['/api/pc/open', { name, id }], tour = page('airline-event', 'e2'), morning = page('vatsim-event', '7');
    assert.deepEqual(sent(), [tour, morning, page('airline-event', 'e1'), tour, morning]);
  } finally { p.end(); }
});

test("the tablet: an event's page and the sign-in open on the PC, once the question is answered", async () => {
  const p = await openEvents(eventsViews.failed(), { lock: { here: 'device' } }), posts = () => p.posts().filter((url) => !/events|sessions\/check|airline\/read/.test(url));
  try {
    assert.equal(p.page.all('.wl-page-events a').length, 0);
    for (const press of ['fly.signIn', 'evt.site']) {
      const was = posts().length;
      await p.press(press);
      assert.ok(dialog(), `${press} asks`);
      assert.equal(posts().length, was, `${press}: nothing before the answer`);
      const labels = [...dialog()!.querySelectorAll('.wl-dialog__actions button')].map((b) => b.textContent!), no = labels.indexOf('Not now'), yes = 1 - no;
      assert.ok(no >= 0 && labels.length === 2, labels.join());
      await answer(no);
      assert.deepEqual([posts().length, !!dialog()], [was, false], press);
      await p.press(press);
      await answer(yes);
      assert.equal(p.posts().length > was && !dialog(), true, press);
    }
    assert.ok(p.posts().some((url) => /sign-in/.test(url)) && p.posts().some((url) => /pages|open/.test(url)), p.posts().join());
  } finally { p.end(); }
});

test("the tablet: while Dispatch runs an event's page is a press that asks first, and opens it on the PC by its name", async () => {
  const s = load('vatsim-file-working'), start = s.flight!.start! as { to: string };
  const p = await openLine(s, { lock: { here: 'device' }, lists: { view: () => new Promise(() => {}), profiles: () => new Promise(() => {}), events: async () => eventsView({ now: s.now, network: [], airline: { events: [own('e9', 'Example Bonus Field', { airports: [start.to], start: '2026-01-01T00:00:00Z', end: '2026-12-31T00:00:00Z' })] } }) } });
  try {
    await tick();
    assert.equal(p.page.all('.wl-app-shell__notes a').length, 0);
    p.page.click(p.page.find('.wl-app-shell__notes [data-press="evt.site"]'));
    await tick();
    assert.deepEqual([p.sent.length, !!dialog()], [0, true]);
    await answer([...dialog()!.querySelectorAll('.wl-dialog__actions button')].findIndex((b) => b.textContent !== 'Not now'));
    assert.deepEqual(p.sent.map((x) => [x.url, x.body]), [['/api/pc/open', { name: 'airline-event', id: 'e9' }]]);
  } finally { p.end(); }
});

test("the tablet: with the core gone an event's page can't be pressed", async () => {
  const s = load('vatsim-file-working'), start = s.flight!.start! as { to: string };
  const p = await openLine(s, { lock: { here: 'device' }, lost: true, lists: { view: () => new Promise(() => {}), profiles: () => new Promise(() => {}), events: async () => eventsView({ now: s.now, network: [], airline: { events: [own('e9', 'Example Bonus Field', { airports: [start.to], start: '2026-01-01T00:00:00Z', end: '2026-12-31T00:00:00Z' })] } }) } });
  try {
    await tick();
    const presses = p.page.all('.wl-app-shell__notes [data-press="evt.site"]') as unknown as HTMLButtonElement[];
    assert.ok(presses.length);
    assert.equal(presses.every((b) => b.disabled), true);
  } finally { p.end(); }
});

test("the tablet: on the page of the events, too, no event can be pressed while the core is gone", async () => {
  for (const lost of [false, true]) {
    const p = await openEvents(eventsViews.flight(), { lock: { here: 'device' }, lost });
    try {
      const names = p.page.all('.wl-page-events [data-press="evt.site"]') as unknown as HTMLButtonElement[];
      assert.ok(names.length > 0);
      assert.deepEqual([...new Set(names.map((b) => b.disabled))], [lost]);
    } finally { p.end(); }
  }
});
