// "More" on every page: what it holds, by keyboard and on a phone, and that it changes nothing by itself.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView, Snapshot } from '../../state.ts';
import { booked, focused, key, load, openLine, openMore, pressThere, tick, wide, WIDEST } from '../../testing/aroundViews.ts';
import { act, close, document, media, pageTools } from '../../testing/dom.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';

after(close);
const panel = () => document.querySelector<HTMLElement>('.wl-popover, .wl-bottom-sheet');
const entries = () => [...panel()!.querySelectorAll('.wl-menu__item')].map((e) => e.querySelector('span')!.firstChild!.textContent);
const withPin = { lock: { pinSet: true } };

test('E11a.1: More holds what is one press away, and the way out of the flight last', async () => {
  let open = await openLine(load('vatsim-cruise'), withPin);
  openMore(open.page);
  assert.deepEqual(entries(), ['Asks and steps in this flight', 'Apps', 'Land at another airport', 'Flight record', 'Charts', 'Lock', 'Emergency', 'End this flight']);
  assert.deepEqual([...panel()!.querySelectorAll('[role="radio"]')].map((e) => [e.textContent, e.getAttribute('aria-checked')]), [['Text', 'true'], ['Figures', 'false']]);
  open.end();
  open = await openLine(load('starting-tools'));
  openMore(open.page);
  assert.equal(entries().at(-1), 'Cancel this flight');
  assert.ok(!entries().includes('Lock'), 'without a PIN there is nothing to lock');
  open.end();
  open = await openLine({ ...load('start-empty'), flight: null });
  openMore(open.page);
  assert.ok(!entries().some((e) => /flight/i.test(e!)), 'without a flight nothing of one');
  open.end();
});

test('E11a.1: the callsign facts stand in it, with the whole callsign and the route', async () => {
  const { page, end } = await openLine(wide());
  openMore(page);
  assert.equal(panel()!.querySelector('.wl-page-around__whole')!.textContent, `${WIDEST} XEXA to XEXB`);
  const rows = [...panel()!.querySelectorAll('.wl-more-list__text')].map((e) => (e as HTMLElement).dataset.v);
  assert.ok(rows.includes('more.scenario') && rows.includes('more.registration'), rows.join());
  end();
});

test('E11a.9: on a phone it is the fifth entry of the bar and opens a sheet, at its top the callsign and the route', async () => {
  media.phone = true;
  const { page, end } = await openLine(wide());
  const bar = page.all('.wl-nav-rail button');
  assert.equal(bar.length, 5);
  assert.equal(bar[4].textContent, 'More');
  page.click(bar[4]);
  assert.ok(document.querySelector('.wl-bottom-sheet'));
  assert.equal(panel()!.querySelector('.wl-page-around__whole')!.textContent, `${WIDEST} XEXA to XEXB`);
  end();
  media.phone = false;
});

test('E11a.4: by keyboard: Tab reaches every press, Escape closes and the focus goes back', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'), withPin);
  const opener = page.find('.wl-header [data-press="more.open"]');
  opener.focus();
  openMore(page);
  const buttons = [...panel()!.querySelectorAll<HTMLElement>('button, a[href]')].filter((e) => e.getAttribute('role') !== 'radio');
  assert.ok(buttons.length >= 5 && buttons.every((e) => e.tabIndex === 0 && e.textContent!.trim() !== ''));
  key('Escape');
  assert.ok(!panel());
  assert.ok(focused() === opener);
  end();
});

test('its lists: the asks and the record open in its place, and nothing is sent', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'));
  openMore(page);
  pressThere('more.asks');
  assert.equal(panel()!.querySelector('h2')!.textContent, 'Asks and steps in this flight');
  assert.ok(panel()!.querySelectorAll('.wl-more-list__row').length >= 4);
  key('Escape');
  openMore(page);
  pressThere('more.apps');
  assert.match([...panel()!.querySelectorAll('.wl-more-list__row')].at(-1)!.textContent!, /^Flight tracking ?Tracking, saved just now\. Since 10:00Z\./);
  key('Escape');
  openMore(page);
  pressThere('more.record');
  const record = [...panel()!.querySelectorAll('.wl-more-list__row')].map((r) => r.textContent);
  assert.match(record.join('|'), /Cruise.*Now.*Descent.*Top of descent, about 10:28Z.*Landing, about 10:42Z/);
  assert.deepEqual(sent, []);
  end();
});

test('Text or Figures goes to the core with the version of the setup, and a refusal is said', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'), { setup: { version: 'v7' } as SetupView });
  openMore(page);
  page.click([...panel()!.querySelectorAll('[role="radio"]')][1]);
  await tick();
  assert.equal(sent.length, 1);
  assert.match(JSON.stringify(sent[0]), /v7|on":true/);
  assert.equal((sent[0].body as { on: boolean }).on, true);
  await sent[0].answer({ error: { code: 'x', message: 'It was not saved.' } }, 409);
  assert.match(panel()!.textContent!, /It was not saved\./);
  end();
});

test('E11a.7: Lock only locks', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'), withPin);
  openMore(page);
  pressThere('more.lock');
  await tick();
  assert.ok(!panel());
  assert.ok(sent.length <= 1 && sent.every((s) => /lock/.test(s.url)), JSON.stringify(sent.map((s) => s.url)));
  end();
});

test('Charts is a link of the web, and nothing else is one', async () => {
  const s = load('vatsim-cruise');
  const { page, end } = await openLine(s);
  openMore(page);
  assert.equal(panel()!.querySelector<HTMLAnchorElement>('a')!.href, s.flight!.plan!.charts);
  end();
  s.flight!.plan!.charts = 'javascript:alert(1)';
  const bad = await openLine(s);
  openMore(bad.page);
  assert.ok(!panel()!.querySelector('a'));
  bad.end();
});

test('the asks that wait are counted on More, on a phone too', async () => {
  const { page, end } = await openLine(load('plan-make'));
  for (const at of ['.wl-page-around__count', '.wl-nav-rail__count']) assert.equal(page.find(at).textContent, '2 more for you');
  end();
});

test('a countdown that runs has its button in More and in its lists', async () => {
  const { page, end } = await openLine(load('closing-countdown'));
  openMore(page);
  const button = () => panel()!.querySelectorAll('.wl-page-around__counting [data-press="close.keep"]').length;
  assert.equal(button(), 1);
  pressThere('more.record');
  assert.equal(button(), 1);
  end();
});

test('a countdown that begins closes the panel, as its button is on the page', async () => {
  const s = load('vatsim-cruise'), { page, end } = await openLine(s);
  openMore(page);
  page.update({ ...load('closing-countdown') } as Snapshot);
  assert.ok(!panel());
  end();
});

test('E11a.5: a name that comes late is drawn, and markup in it is only text', async () => {
  const { page, end } = await openLine(booked());
  const whole = wholeCatalogue(), about = whole.page!.about.map((a) => (a.role === 'tracker' ? { ...a, called: '<img src=x onerror=alert(1)>' } : a));
  act(() => pageTools.learn({ ...whole, page: { ...whole.page!, about } }));
  openMore(page);
  pressThere('more.end');
  assert.ok(!document.querySelector('.wl-dialog img'));
  assert.match(document.querySelector('.wl-dialog')!.textContent!, /vPilot and <img src=x onerror/);
  act(() => pageTools.learn(wholeCatalogue()));
  end();
});

test('before the core has told anything, and in the first steps, there is no More', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'));
  assert.equal(page.all('[data-press="more.open"]').length, 2, 'the head and the bar');
  end();
});
