// A time away on the page itself: what a press sends, what asks once more on a phone, the values to copy, and the small steps under the aircraft.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { awayOthers, awayViews } from '../../testing/awayViews.ts';
import { act, close, document, media, render, type Page } from '../../testing/dom.ts';
import { openLine, tick, type Sent } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const all = { ...awayViews, ...awayOthers };
const open = (view: keyof typeof all, more: Parameters<typeof openLine>[1] = {}) => { const [s, lost] = all[view](); return openLine(s, { lost, ...more }); };
const button = (page: Page, id: string) => page.find(`button[data-press="${id}"]`);
const FILLED = '.wl-button:not(.wl-button--quiet, .wl-button--link)';
/** What was sent, each by the end of the route `/api/flights/{id}/away/{press}`. */
const posted = (sent: Sent[]) => sent.map((x) => /^\/api\/flights\/[^/]+\/away\/(\w+)$/.exec(x.url)?.[1] ?? x.url);
const over = () => document.querySelector<HTMLElement>('.wl-popover, .wl-bottom-sheet');

test('risk 2: each press goes out once, with its value, to the route of today', async () => {
  const rows: [keyof typeof all, string, string][] = [
    ['leave', 'away.now', 'now'], ['leave', 'away.stay', 'stay'], ['away', 'away.back', 'back'], ['stayOff', 'away.back', 'back'], ['taken', 'away.connect', 'connect'], ['taken', 'away.cancel', 'cancel'], ['connectedAs', 'away.connect', 'connect'],
    ['coordinate', 'away.connect', 'connect'], ['planChanged', 'away.keep', 'keep'], ['planChanged', 'away.file', 'file'], ['planGone', 'away.end', 'end'],
  ];
  for (const [view, id, value] of rows) {
    const { page, sent, end } = await open(view);
    assert.equal(sent.length, 0, `${view}: nothing goes out by itself`);
    page.click(button(page, id));
    page.click(button(page, id));
    await tick();
    assert.deepEqual(posted(sent), [value], `${view}: ${id}`);
    end();
  }
});

test('risk 4: the first press opens the ask, it does not leave', async () => {
  const s = load('vatsim-cruise');
  s.flight!.canStepAway = true;
  const { page, sent, end } = await openLine(s);
  assert.equal(page.all('[data-press="away.now"]').length, 0);
  page.click(button(page, 'away.leave'));
  await tick();
  assert.deepEqual(posted(sent), ['leave']);
  end();
});

test('E5.6: "Look again" stops the return and begins it anew, one after the other', async () => {
  const { page, sent, end } = await open('taken');
  page.click(button(page, 'away.back'));
  await tick();
  assert.deepEqual(posted(sent), ['cancel']);
  await act(() => sent[0].answer(awayViews.away()[0]));
  assert.deepEqual(posted(sent), ['cancel', 'back']);
  end();
});

test('risk 5: one filled button in every step', async () => {
  for (const view of Object.keys(all) as (keyof typeof all)[]) {
    const { page, end } = await open(view);
    assert.ok(page.all(FILLED).length <= 1, view);
    if (['taken', 'coordinate', 'leave', 'away'].includes(view)) assert.equal(page.all(FILLED).length, 1, view);
    end();
  }
});

test('on a phone what cannot be taken back asks once more', async () => {
  media.phone = true;
  try {
    const { page, sent, end } = await open('planGone');
    page.click(button(page, 'away.end'));
    assert.match(over()!.textContent!, /Carry on without it\?.*It can't be taken back\./);
    page.click(over()!.querySelector<HTMLElement>('[data-press="dis.again"]')!);
    await tick();
    assert.ok(over() === null && sent.length === 0);
    page.click(button(page, 'away.end'));
    page.click(over()!.querySelector<HTMLElement>('[data-press="away.end"]')!);
    await tick();
    assert.deepEqual(posted(sent), ['end']);
    end();
  } finally { media.phone = false; }
});

test('E5.8: connecting by hand has the callsign and the type to copy', async () => {
  const { page, sent, end } = await open('connectByHand');
  page.click(button(page, 'dis.values'));
  assert.deepEqual([...over()!.querySelectorAll('[data-press="dis.copy"]')].map((e) => e.textContent), ['CallsignXAMPLE1', 'TypeXTWN']);
  assert.equal(sent.length, 0);
  end();
});

test('E5.3: the offline part and the place to be back by are on the line, the steps under the aircraft', async () => {
  const away = await open('away');
  assert.equal(away.page.all('.wl-line__path--away').length, 1);
  assert.match(away.page.text('.wl-away-mark'), /be back here/);
  assert.match(away.page.text('svg.wl-line'), /offline/);
  away.end();
  const back = await open('connecting');
  assert.equal(back.page.app.parentElement!.querySelector('[data-act]')!.getAttribute('data-act'), 'act.back');
  assert.match(back.page.text(), /Look who is online.*Connect.*Flight plan found/);
  back.end();
});

test('without the look of the line the page of today has the time away', () => {
  const page = render(awayViews.taken()[0] as Snapshot);
  assert.equal(page.all('[class*="wl-"]').length, 0);
  assert.equal(page.all('#away').length, 1);
  page.unmount();
});

test('on a phone a step that waits for the pilot takes the page, and the weather is back with the answer', async () => {
  const seen = async (view: keyof typeof all) => { const { page, end } = await open(view), n = page.all('.wl-weather-block').length; end(); return n > 0; };
  assert.deepEqual([await seen('taken'), await seen('away')], [true, true]);
  media.phone = true;
  try { assert.deepEqual([await seen('taken'), await seen('connectByHand'), await seen('checking'), await seen('away')], [false, false, true, true]); } finally { media.phone = false; }
});

test('E5.6: a stop the core refuses sends no second press', async () => {
  const { page, sent, end } = await open('taken');
  page.click(button(page, 'away.back'));
  page.click(button(page, 'away.back'));
  await tick();
  await act(() => sent[0].answer({ error: { code: 'x', message: 'Not now.' } }, 409));
  assert.deepEqual(posted(sent), ['cancel']);
  end();
});
