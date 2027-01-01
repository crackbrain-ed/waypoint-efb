// The question at the end of a flight on the pages: what each answer sends, and that it stays while the core refuses.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, media, type Page } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { debriefViews } from '../../testing/debriefViews.ts';
import { openLine, tick } from '../../testing/line.ts';
import { elsewhere, stageViews } from '../../testing/stageViews.ts';
import { openBefore } from '../../testing/openBefore.ts';
import { beforeViews } from '../../testing/beforeViews.ts';

after(close);
const press = (page: Page, id: string) => page.all(`[data-press="${id}"]`);

test('each answer goes out once, from the PC and the phone, parked elsewhere and in the debrief', async () => {
  const ways: [open: () => Promise<{ page: Page; sent: { url: string }[]; end: () => void }>, id: string, route: string][] = [
    ...(['sendIt', 'noReport', 'later', 'disconnect'] as const).flatMap((id) => [() => openLine(elsewhere()), () => openDebrief(debriefViews.asked())].map((open): typeof ways[number] => [open, `end.${id}`, `end-question/${id === 'noReport' ? 'no-report' : id === 'sendIt' ? 'send' : id}`])),
    [() => openLine(elsewhere({ asksReport: false })), 'more.end', 'end-now'], [() => openDebrief(debriefViews.submit()), 'fly.reportSent', 'report/sent'], [() => openDebrief(debriefViews.submit()), 'dis.skip', 'asks/completePegasus/skip'],
    [() => openDebrief(debriefViews.submit()), 'fly.openTracker', 'pegasus/open'],
  ];
  for (const phone of [false, true]) for (const [open, id, route] of ways) {
    media.phone = phone;
    const { page, sent, end } = await open(), there = press(page, id);
    assert.equal(there.length, 1, `${id}, phone ${phone}`);
    page.click(there[0]);
    page.click(there[0]);
    await tick();
    assert.deepEqual(sent.map((s) => s.url), [`/api/flights/example/${route}`], `phone ${phone}`);
    end();
  }
  media.phone = false;
});

test('"Stay connected" and "Disconnect vPilot now" go out once from every page the warning stands on, on the PC and the phone', async () => {
  const pages: [open: () => Promise<{ page: Page; sent: { url: string }[]; end: () => void }>, flight: string][] = [
    [() => openLine(stageViews.ending.parked()[0]), 'example'], [() => openDebrief(debriefViews.parked()), 'example'], [() => openDebrief(debriefViews['parked, asked']()), 'example'], [() => openBefore(beforeViews.parked()), 'example-9'],
  ];
  for (const phone of [false, true]) for (const [open, flight] of pages) for (const [id, route] of [['end.stay', 'vpilot/stay'], ['end.disconnect', 'end-question/disconnect']]) {
    media.phone = phone;
    const { page, sent, end } = await open(), there = press(page, id);
    assert.equal(there.length, 1, `${id}, ${flight}, phone ${phone}`);
    page.click(there[0]);
    page.click(there[0]);
    await tick();
    assert.deepEqual(sent.map((s) => s.url).filter((url) => url.startsWith('/api/flights/')), [`/api/flights/${flight}/${route}`], `phone ${phone}`);
    end();
  }
  media.phone = false;
});

test('on the form an unsent report stands with the warning, and what was done is a line there', async () => {
  const view = beforeViews.parked(), said = (b: Awaited<ReturnType<typeof openBefore>>) => b.page.find('.wl-app-shell').textContent!;
  Object.assign(view.snapshot, { unsentReport: 'XAMPLE9', unsentReportFlight: 'example-8', unsentReportTracker: 'pegasus' });
  const b = await openBefore(view);
  for (const words of [/wayPoint disconnects vPilot at 09:52Z\. ?Parked with engines off since 09:22Z\./, /The report for XAMPLE9 was not seen as sent\./, /Open Pegasus/, /It's sent/]) assert.match(said(b), words);
  assert.deepEqual(b.page.all('.wl-button:not([class*="--"])').map((e) => e.dataset.press), ['end.stay']);
  b.end();
  const done = beforeViews.parked();
  Object.assign(done.snapshot, { stillConnected: undefined, parkedDisconnect: { ...done.snapshot.parkedDisconnect, at: undefined, doneAt: '2026-06-10T10:02:00Z' } });
  const after = await openBefore(done);
  assert.match(said(after), /wayPoint disconnected vPilot at 10:02Z\./);
  assert.equal(press(after.page, 'end.stay').length, 0);
  after.end();
});

test('an app that is not there is said over the question, and gone with the answer', async () => {
  const { page, sent, end } = await openDebrief(debriefViews.asked());
  page.click(press(page, 'end.sendIt')[0]);
  await tick();
  await sent[0].answer({ error: { message: 'Pegasus was not found.', code: 'tool-not-found' } }, 409);
  const said = page.find('.wl-app-shell__said').textContent!;
  assert.match(said, /Pegasus was not found\..*Send the report\?/);
  page.update(debriefViews.done().told);
  assert.equal(page.all('[data-press^="end."]').length, 0);
  end();
});
