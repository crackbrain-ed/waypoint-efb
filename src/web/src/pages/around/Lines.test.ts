// The lines over the head and the clock's list, as they are drawn and pressed.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, document, media } from '../../testing/dom.ts';
import { openLine, shown } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';
import { changed, closing, crashed, damaged, newer, noBackup, openStanding, standing, start, working } from '../../testing/standing.ts';

after(close);
const texts = (all: HTMLElement[]) => all.map((e) => e.textContent!);
/** How often it stands on the page. What a sentence has for a screen reader is the same one. */
const count = (text: string) => {
  const seen = document.body.cloneNode(true) as HTMLElement;
  seen.querySelectorAll('.wl-said').forEach((e) => e.remove());
  return seen.textContent!.split(text).length - 1;
};

test('one line at a time; the others are one press behind it, with their own presses', async () => {
  const { find, all, press, sent, end } = await openStanding(standing.several);
  assert.equal(all('.wl-banner').length, 1);
  assert.equal(find('[data-press="line.more"]').textContent, '4 more');
  assert.equal(find('[data-press="line.more"]').getAttribute('aria-expanded'), 'false');
  await press('line.more');
  assert.equal(find('[data-press="line.more"]').getAttribute('aria-expanded'), 'true');
  assert.deepEqual(texts(all('.wl-popover .wl-banner [role="status"]')).map((t) => t.split('.')[0]), ['The backup after XAMPLE1 could not be made', 'MSFS closed', 'wayPoint 1', 'wayPoint stopped unexpectedly last time']);
  await press('update.press');
  assert.deepEqual([sent[0].url, all('[data-press="update.press"]').length], ['/api/update/later', 2]);
  end();
});

test('the countdown: what ticks is not read out, and Keep them open sends its round', async () => {
  const { find, press, sent, again, end } = await openStanding(standing.count);
  assert.equal(find('.wl-banner [role="status"]').textContent, 'MSFS closed. Closing your apps');
  assert.equal(find('.wl-banner [aria-hidden="true"]:not(svg)').textContent, ' in 30 s');
  await press('close.keep');
  assert.deepEqual([sent[0].url, sent[0].body], ['/api/closing/keep', { round: 3 }]);
  await sent[0].answer({ error: { code: 'too-late', message: 'The apps are closing already.' } }, 409);
  again(start(closing('closing', working)));
  assert.match(find('.wl-banner').textContent!, /The apps are closing already\./);
  end();
});

test('risk 2: the notice of an app is answered on the PC, and shows no press on a phone', async () => {
  const pc = await openStanding({ told: start(changed) });
  await pc.press('app.answer');
  assert.deepEqual([pc.sent[0].url, pc.sent[0].body], ['/api/apps/notices/n1', { start: false }]);
  pc.end();
  const phone = await openStanding({ told: start({ ...changed, ...noBackup, ...newer }), place: 'device' });
  assert.match(phone.find('.wl-banner').textContent!, /Answer on the PC\./);
  assert.equal(phone.all('[data-press="app.answer"], [data-press^="set.backup"], [data-press="update.press"]').length, 0);
  await phone.press('line.more');
  assert.equal(phone.all('[data-press="app.answer"], [data-press^="set.backup"], [data-press="update.press"]').length, 0);
  phone.end();
});

test('risk 4: a name is text', async () => {
  const nasty = structuredClone(changed);
  nasty.appNotices![0].name = '<img onerror=x>';
  const { find, end } = await openStanding({ told: start(nasty) });
  assert.match(find('.wl-banner').textContent!, /<img onerror=x>/);
  assert.equal(document.querySelector('img'), null);
  end();
});

test('a backup put back is told once it is done', async () => {
  const { press, sent, toasts, end } = await openStanding({ told: start(damaged) });
  await press('set.backup.use');
  assert.equal(toasts.length, 0);
  await sent[0].answer({});
  assert.equal((toasts[0] as { title: string }).title, 'Your flights are back');
  end();
});

test('the crash question: Report it opens the report about the run before, and either answer takes it away', async () => {
  const { all, press, sent, reports, end } = await openStanding({ told: start(crashed) });
  await press('report.crash');
  assert.deepEqual([reports, sent.map((s) => s.url), all('.wl-banner').length], [[['problem', true]], ['/api/report/crash/seen'], 0]);
  // It did not arrive: it is asked again.
  await sent[0].answer({ error: { code: 'x', message: 'x' } }, 500);
  assert.equal(all('.wl-banner').length, 1);
  end();
});

test('E11b.10: the clock opens the time, date and offset of this device, on a phone too, and follows them', async () => {
  const zone = process.env.TZ;
  process.env.TZ = 'America/New_York';
  for (const phone of [false, true]) {
    media.phone = phone;
    const { find, all, press, again, end } = await openStanding({ told: { ...start(), now: '2026-03-08T04:59:30Z' } });
    await press('head.time');
    const rows = () => texts(all(`${phone ? '.wl-bottom-sheet' : '.wl-popover'} [data-v="head.local"]`));
    assert.deepEqual(rows(), ['23:59', 'Saturday 7 March', 'UTC-5']);
    again({ ...start(), now: '2026-03-08T05:00:00Z' });
    assert.deepEqual(rows(), ['00:00', 'Sunday 8 March', 'UTC-5']);
    again({ ...start(), now: '2026-03-08T07:00:00Z' });
    assert.deepEqual(rows(), ['03:00', 'Sunday 8 March', 'UTC-4']);
    // Without the core the time stands, and is said to be an old one.
    again({ ...start(), now: '2026-03-08T07:00:00Z' }, true);
    assert.equal(rows()[0], '03:00 old');
    assert.equal(find('.wl-header__clock').dataset.state, 'stale');
    end();
  }
  media.phone = false;
  if (zone === undefined) delete process.env.TZ; else process.env.TZ = zone;
});

test('on every page a lost core is said once, the clock is old, and the sim is not told as of now', async () => {
  for (const [name, place] of [['vatsim-cruise', 'Fly'], ['vatsim-cruise', 'Settings'], ['vatsim-cruise', 'Logbook'], ['vatsim-cruise', 'Flows'], ['start-empty', 'Fly']] as const) {
    const { page, end } = await openLine(load(name));
    if (place !== 'Fly') page.click(page.all('.wl-nav-rail__place').find((b) => b.textContent!.includes(place))!);
    page.update(load(name), true);
    await shown(page);
    // Settings of today and Flows of today name the loss a second time where their own content could not be read.
    assert.equal(count("wayPoint isn't answering") - count("wayPoint isn't answering. Your settings are read"), 1, `${name} ${place}: ${document.body.textContent}`);
    assert.equal(page.find('.wl-header__clock').dataset.state, 'stale');
    for (const sim of page.all('.wl-page-around__sim')) assert.equal(sim.dataset.state, 'stale');
    assert.equal(page.all('[data-press="head.time"]').length, 1);
    end();
  }
});

test('the lines are on each new page and never twice where a page of today stands', async () => {
  const said = 'Still open: Example Weather';
  const told = () => ({ ...load('vatsim-cruise'), closing: standing.left.told.closing });
  for (const place of ['Fly', 'Settings', 'Logbook', 'Flows']) {
    const { page, end } = await openLine(told());
    if (place !== 'Fly') page.click(page.all('.wl-nav-rail__place').find((b) => b.textContent!.includes(place))!);
    await shown(page);
    assert.equal(count(said), 1, place);
    end();
  }
});
