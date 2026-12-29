// The page in the tablet's version: every press that opens a window asks first, in one dialog, and says how it went.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';

process.env.WAYPOINT_PAGE = 'tablet';
const { hold, key, load, openLine, openMore, pressThere, refusedKey, shownNow, tick, reportPress } = await import('./testing/aroundViews.ts');
const { act, close, document, window } = await import('./testing/dom.ts');
const { newer } = await import('./testing/standingViews.ts');
const { beforeViews } = await import('./testing/beforeViews.ts');
const { openBefore } = await import('./testing/openBefore.ts');
const { presses } = await import('./wire/presses/index.ts');
after(close);

const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
const answer = (press: string) => dialog()!.querySelector<HTMLButtonElement>(`[data-press="${press}"]`)!;
const press = async (id: string) => { act(() => answer(id).click()); await tick(); };
const toast = () => document.querySelector('.wl-toast__text')?.textContent ?? null;
const opened = () => openLine(load('vatsim-cruise'), { lock: { here: 'device', pinSet: true } });
const charts = async () => {
  const all = await opened();
  openMore(all.page);
  pressThere('more.charts');
  await tick();
  return all;
};

test('risk 4: Charts asks first, in the words of today, and nothing is sent before the answer', async () => {
  const { sent, end } = await charts();
  assert.equal(dialog()!.querySelector('h2')!.textContent, 'Open on the PC?');
  assert.match(dialog()!.textContent!, /This opens on your PC's screen\. It can cover the sim\./);
  assert.deepEqual([...dialog()!.querySelectorAll('.wl-button')].map((e) => [e.textContent, !e.classList.contains('wl-button--quiet')]), [['Not now', false], ['Open on the PC', true]]);
  assert.deepEqual(sent, []);
  await press('pc.open');
  assert.ok(!dialog());
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/pc/open', { name: 'charts', id: load('vatsim-cruise').flight!.id }]]);
  await sent[0].answer({ opened: true });
  assert.equal(toast(), "Opened on your PC's screen.");
  end();
});

test('risk 4: Not now, Escape and a lock send nothing and say nothing', async () => {
  for (const no of [() => press('pc.notNow'), async () => { key('Escape'); await tick(); }]) {
    const { sent, end } = await charts();
    await no();
    assert.ok(!dialog());
    assert.deepEqual([sent.length, toast()], [0, null]);
    end();
  }
  const { page, sent, end } = await charts();
  page.update(load('vatsim-cruise'), false, { locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'device' });
  await tick();
  assert.deepEqual([!dialog(), sent.length], [true, 0]);
  end();
});

test('the PC refuses: its words are the message', async () => {
  const { sent, end } = await charts();
  await press('pc.open');
  await sent[0].answer({ error: { code: 'x', message: 'Your PC has no browser for this.' } }, 409);
  assert.match(toast()!, /Your PC has no browser for this\./);
  end();
});

test('risk 4: every press that opens a window or leads out asks first', async () => {
  const { page, actions, sent, end } = await opened();
  const rows = Object.entries(presses).filter(([, r]) => ('leads' in r && r.leads) || ('opens' in r && r.opens)) as [string, { who?: string }][];
  assert.ok(rows.length >= 5, 'the marked presses are found');
  for (const [id, row] of rows) {
    if (row.who === 'pc') continue;
    void (actions.press as (id: string, args: unknown) => Promise<unknown>)(id, { flight: 'x', kind: 'problem', page: 'x', id: 'x', name: 'x', leg: 'x', ask: 'x', field: 'x', from: 'XEXA', to: 'XEXB', save: { route: '/api/sessions/vatsim/sign-in' } });
    await tick();
    if (sent.length) assert.fail(`${id} was sent without a question`);
    assert.ok(dialog(), id);
    await press('pc.notNow');
    assert.deepEqual(sent, [], id);
  }
  assert.ok(page.app);
  end();
});

test('the report of the tablet: the empty form, after the question', async () => {
  const { page, sent, end } = await openLine(load('start-empty'), { lock: { here: 'device' } });
  page.click(page.all('.wl-nav-rail__place').find((e) => e.textContent === 'Settings')!);
  await tick();
  page.click(await reportPress(page));
  await tick();
  const report = shownNow();
  assert.match(dialog()!.textContent!, /You write it on GitHub, in your PC's browser\. The form opens empty\./);
  await press('report.site');
  const over = [...document.querySelectorAll('.wl-dialog')].at(-1)!;
  assert.match(over.textContent!, /Open on the PC\?/);
  act(() => over.querySelector<HTMLElement>('[data-press="pc.open"]')!.click());
  await tick();
  assert.deepEqual(sent.map((s) => s.body), [{ name: 'report-problem' }]);
  await sent[0].answer({ opened: true });
  assert.equal(toast(), "Opened on your PC's screen.");
  await press('report.close');
  assert.ok(!dialog());
  end();
  const ask = await charts(), question = shownNow();
  ask.end();
  hold('around-tablet', { question, 'report-tablet': report });
});

test('E14 risk 2: a refused key is entered on the PC: the tablet says so and has no press, whatever place it is told', async () => {
  for (const here of ['device', 'pc'] as const) {
    const { page, end } = await openLine(refusedKey(), { lock: { here } });
    openMore(page);
    const list = document.querySelector('.wl-popover')!;
    assert.match(list.textContent!, /did not accept your key\. Paste a new key on the PC\./);
    assert.ok(!list.querySelector('[data-press="more.key"]'));
    end();
  }
});

test('risk 5: the printed plan is no link in the tablet: the PC opens it, by the flight and never by an address, once the pilot has said so', async () => {
  const s = load('vatsim-ready'), { page, sent, end } = await openLine(s, { lock: { here: 'device' } });
  for (const open of ['.wl-lead-value[data-press="more.value"], .wl-lead-value [data-press="more.value"]', '[data-press="wx.more"]']) {
    page.click(document.querySelector<HTMLElement>(open)!);
    const link = document.querySelector<HTMLElement>('[data-press="out.ofp"]')!;
    assert.equal(link.tagName, 'BUTTON');
    act(() => link.click());
    await tick();
    assert.equal(dialog()!.querySelector('h2')!.textContent, 'Open on the PC?');
    assert.deepEqual(sent, []);
    await press('pc.open');
    const [one, ...more] = sent.splice(0);
    assert.deepEqual([one.url, one.body, more.length], ['/api/pc/open', { name: 'ofp', id: s.flight!.id }, 0]);
    await one.answer({ opened: true });
    const scrim = document.querySelector<HTMLElement>('.wl-scrim');
    if (scrim) page.click(scrim);
  }
  end();
});

test('P1-R1, P1-R4: the tablet has the line about the apps also while a newer wayPoint is out, with "Not now" alone and no link', async (t) => {
  for (const device of [undefined, true] as const) for (const update of [{}, newer]) {
    const view = beforeViews.apps();
    Object.assign(view.snapshot, update);
    const { page, sent, end } = await openBefore({ ...view, device });
    // What a failed test leaves open would hold the whole run.
    let open = true;
    const shut = () => { if (open) end(); open = false; };
    t.after(shut);
    const lines = page.all('.wl-banner');
    assert.deepEqual(lines.map((l) => l.querySelector('[role="status"]')!.textContent), ['Newer versions are out: Example Tracker 1.4.2 and Example Weather 4.1.4.']);
    assert.deepEqual([...lines[0].querySelectorAll('a, button')].map((e) => [e.tagName, e.textContent]), [['BUTTON', 'Not now']]);
    assert.equal(lines[0].querySelectorAll('[href^="http"]').length, 0);
    page.click(page.find('[data-press="fly.apps.later"]'));
    await tick();
    assert.deepEqual([sent.at(-1)!.url, sent.at(-1)!.body], ['/api/apps/updates/later', { scenario: 'vamsysVatsim' }]);
    shut();
  }
});

test('the look after the bookings were opened asks nothing by itself, and "Fly this booking" asks first', async () => {
  const b = await openBefore({ ...beforeViews.stays(), device: true });
  act(() => { window.dispatchEvent(new window.Event('focus')); });
  await tick();
  assert.ok(!dialog());
  b.page.click(b.page.find('.wl-app-shell__stage [data-press="found.fly"]'));
  await tick();
  assert.match(dialog()!.textContent!, /Open on the PC\?/);
  await press('pc.open');
  assert.deepEqual(b.sent.filter((x) => x.url.startsWith('/api/found/')).map((x) => [x.url, x.body]), [['/api/found/fly', { scenario: 'vamsysVatsim', from: 'XEXA', to: 'XEXB' }]]);
  b.end();
});
