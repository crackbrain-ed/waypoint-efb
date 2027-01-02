// Where every press of the flight stands, in every stage: on the PC, on a narrow page beside it and on a phone.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import type { StageButton } from '../../stage/model.ts';
import { stageViews } from '../../testing/stageViews.ts';
import { act, close, media, source } from '../../testing/dom.ts';
import { load, openLine, tick } from '../../testing/aroundViews.ts';
import { activities } from '../../wire/activities.ts';
import { NOT_ON_A_PHONE } from './steps.ts';

after(close);
afterEach(() => { media.phone = false; media.width = Infinity; });
const { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
const { flown } = await source('/src/stage/going.ts') as typeof import('../../stage/going.ts');
const { HELD } = await source('/src/stage/debrief/held.ts') as typeof import('../../stage/debrief/held.ts');
type Page = Awaited<ReturnType<typeof openLine>>['page'];
const STOPS = ['deb.leave', 'dis.stop'], every = Object.entries(stageViews).flatMap(([scene, views]) => Object.entries(views).map(([name, view]) => [`${scene} ${name}`, view as () => [Snapshot, boolean]] as const));
const idOf = (b: { press: string; args: object }) => `${b.press} ${JSON.stringify(b.args)}`;
/** What the stage has to press, with the question it belongs to. */
function offered(told: Snapshot, lost: boolean) {
  const m = stageModel(flown(told), { lost, acts: activities });
  assert.ok(m.built);
  const { buttons: { filled, quiet, link }, step } = m, its = step?.questions ?? [{ key: step?.key ?? 'stage', filled, quiet, answers: [], ways: step?.ways ?? [] }];
  const all = [...its.flatMap((q) => [q.filled, q.quiet, ...(q.answers ?? []), ...q.ways].map((b) => [q.key, b] as const)), ...[filled, quiet, link].map((b) => ['stage', b] as const)].filter((x): x is readonly [string, StageButton] => !!x[1]);
  return { m, all: [...new Map(all.map(([key, b]) => [idOf(b), { key, press: b.press as string, stops: STOPS.includes(b.press) && b.label === 'Stop' }])).values()] };
}
const DRAWN = '.wl-app-shell__stage :is(.wl-app-shell__side, .wl-app-shell__said, .wl-app-shell__ask) [data-press]';
const placeOf = (b: Element) => (b.closest('.wl-app-shell__side') ? 'edge' : b.closest('.wl-app-shell__ask > .wl-app-shell__presses') ? 'row' : b.closest('.wl-score-parts, .wl-step-note__outs, .wl-page-fly__answers') || (media.phone && b.closest('.wl-step-note__presses')) ? 'under' : 'beside');

test('in every stage what counts down has its Stop', () => {
  for (const [name, view] of every) {
    const [s, lost] = view(), { m, all } = offered(s, lost), says = (m.step?.questions?.map((q) => q.sentence) ?? [m.sentence]).filter((x) => / in \d+ s\./.test(x?.text ?? '')).length;
    if (!lost) assert.equal(all.filter((b) => b.stops).length, says, name);
  }
});

test('risk 2, 3: in every stage each press stands once in its place and one button at most is filled, on a PC, a narrow page and a phone', async () => {
  const seen: Record<string, number> = {};
  for (const [name, view] of every) for (const on of ['pc', 'narrow', 'phone'] as const) {
    media.phone = on === 'phone';
    media.width = on === 'pc' ? Infinity : on === 'narrow' ? 800 : 390;
    const [s, lost] = view(), { m, all } = offered(s, lost), { page, end } = await openLine(s, { lost }), drawn = page.all<HTMLElement>(DRAWN), at = `${name}, ${on}`;
    assert.ok(drawn.filter((b) => b.matches('.wl-button:not(.wl-button--quiet, .wl-button--link)')).length <= 1, `${at}: ${drawn.map((b) => b.dataset.press)}`);
    for (const { key, press, stops } of all) {
      if (on === 'phone' && (NOT_ON_A_PHONE as readonly string[]).includes(press)) continue;
      const its = drawn.filter((b) => b.dataset.press === press), wants = all.filter((b) => b.press === press).length;
      assert.equal(its.length, wants, `${at}: ${press}`);
      const place = press === 'away.leave' ? 'edge' : stops ? 'row' : m.stop === undefined || key === 'planGone' || key === 'standing' ? 'under' : null;
      if (place && (m.sentence || m.step?.questions)) for (const b of its) { assert.equal(placeOf(b), place, `${at}: ${press}`); seen[place] = (seen[place] ?? 0) + 1; }
    }
    end();
  }
  for (const place of ['edge', 'row', 'under']) assert.ok(seen[place] > 5, `${place}: ${seen[place]}`);
});

/** The rows, each with its buttons, or "-" where only the place of one is kept. */
const rows = (page: Page) => page.all('.wl-app-shell__ask').map((row) => [...row.querySelectorAll(':scope > .wl-app-shell__presses > *')].map((b) => (b.hasAttribute('data-gone') ? '-' : b.getAttribute('data-press'))).join(' '));
const late = { count: () => load('vatsim-submit'), counts: () => load('vatsim-connect-countdown'), three: () => load('vatsim-differs') };
test('risk 1: a Stop that ends leaves its place empty for two seconds, and no other press comes there', async () => {
  const alone = (ends: boolean): Snapshot => { const [s] = stageViews.starting.through() as [Snapshot, boolean]; if (!ends) s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 }; return s; };
  const cases: [string, () => Snapshot, () => Snapshot][] = [...Object.entries(late).map(([name, then]): [string, () => Snapshot, () => Snapshot] => [name, () => stageViews.dispatch[name as keyof typeof late]()[0], then]), ['alone', () => alone(false), () => alone(true)], ['alone, then asked', () => alone(false), () => load('vatsim-submit')]];
  for (const phone of [false, true]) for (const [name, first, then] of cases) {
    media.phone = phone;
    const { page, sent, end } = await openLine(first()), was = rows(page), at = `${name}, phone ${phone}`, i = was.indexOf('deb.leave');
    assert.ok(i >= 0, `${at}: ${was}`);
    page.update(then());
    await tick();
    const held = was.map((row, n) => (n === i ? '-' : row));
    assert.deepEqual(rows(page), held, at);
    page.click(page.find('[data-gone]'));
    await tick();
    assert.equal(sent.length, 0, at);
    page.update(then());
    assert.deepEqual(rows(page), held, at);
    await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
    assert.equal(page.all('[data-gone]').length, name === 'counts' ? 1 : 0, at);
    end();
  }
});

test('a press that is refused keeps the words and the way back to the network', async () => {
  for (const [view, press] of [[stageViews.atc.dropped, 'net.reconnect'], [stageViews.away.away, 'away.back']] as const) {
    const { page, sent, end } = await openLine(view()[0]);
    page.click(page.find(`[data-press="${press}"]`));
    await tick();
    await sent[0].answer({ error: { code: 'x', message: 'Not now.' } }, 409);
    assert.match(page.text('.wl-app-shell__said'), /Not now\./);
    assert.equal(page.all(`[data-press="${press}"]`).length, 1);
    end();
  }
});
