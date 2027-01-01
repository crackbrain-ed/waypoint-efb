// The flight plan that is no longer on the network: one question with one filled button, and every figure of the loading stays.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { openLine, tick } from '../../testing/aroundViews.ts';
import { planGone, standing } from '../../testing/dispatchViews.ts';
import { close, document, media } from '../../testing/dom.ts';

after(close);
afterEach(() => { media.phone = false; });
const all = (selector: string) => [...document.querySelectorAll<HTMLButtonElement>(selector)];
const there = (press: string) => all(`[data-press="${press}"]`)[0];
const filled = () => all('.wl-app-shell__stage .wl-button').filter((b) => !/wl-button--(quiet|link)/.test(b.className)).map((b) => b.textContent);
const said = () => document.querySelector('.wl-app-shell__stage')!.textContent!;
const figures = () => ['std.pax', 'std.fuel', 'std.cargo', 'std.rwy'].filter((wire) => document.querySelector(`[data-v="${wire}"]`));
const QUESTION = /Your flight plan is no longer on VATSIM\..*Without it, controllers see no plan for you\./;
const answered = (s: Snapshot): Snapshot => { const now = structuredClone(s); delete now.flight!.planGone; return now; };

test('the question has one filled button, goes as the core takes it back, and the figures of the loading stay', async () => {
  for (const phone of [false, true]) for (const [s, first, others] of [
    [planGone(), 'File it again', ['dis.filingOpen', 'dis.withoutFiling']], [planGone({ presses: ['fileMyself', 'goOn'] }), 'File it myself', ['dis.withoutFiling']],
  ] as const) {
    media.phone = phone;
    const { page, end } = await openLine(s), before = figures();
    assert.match(said(), QUESTION);
    assert.deepEqual(filled(), [first]);
    for (const press of others) assert.ok(there(press), press);
    assert.equal(!!there('dis.fileAgain'), first === 'File it again');
    assert.ok(before.length > 2);
    page.update(answered(s));
    await tick();
    assert.doesNotMatch(said(), QUESTION);
    assert.deepEqual(figures(), before);
    end();
  }
});

test('with the booking gone too that is asked first, and the plan once it is answered', async () => {
  const both = standing('gone'), s = { ...both, flight: { ...both.flight!, planGone: planGone().flight!.planGone } }, { page, end } = await openLine(s);
  assert.match(said(), /no longer has your booking/);
  assert.doesNotMatch(said(), QUESTION);
  assert.deepEqual(filled(), ['Book again']);
  const next = structuredClone(s);
  delete next.flight!.bookingStanding;
  page.update(next);
  await tick();
  assert.match(said(), QUESTION);
  assert.doesNotMatch(said(), /no longer has your booking/);
  assert.deepEqual(filled(), ['File it again']);
  end();
});

test('risk 1: each press goes out once, and what is refused goes with its question', async () => {
  for (const [press, path, body] of [['dis.fileAgain', 'again', null], ['dis.filingOpen', 'open', { site: true }], ['dis.withoutFiling', 'without', null]] as const) {
    const s = planGone(), { page, sent, end } = await openLine(s);
    for (let i = 0; i < 2; i++) { page.click(there(press)); await tick(); }
    assert.deepEqual(sent.map((x) => [x.url, x.body]), [[`/api/flights/${s.flight!.id}/filing/${path}`, body]], press);
    await sent[0].answer({ error: { message: 'What this answer does has changed.', code: 'question-changed' } }, 409);
    assert.match(said(), /What this answer does has changed\./);
    page.update(answered(s));
    await tick();
    assert.doesNotMatch(said(), /What this answer does has changed\./);
    end();
  }
});
