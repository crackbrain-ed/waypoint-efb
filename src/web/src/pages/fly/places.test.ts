// Where every press of the flight stands, in every stage: on the PC, on a narrow page beside it and on a phone.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import type { StageButton } from '../../stage/model.ts';
import { stageViews } from '../../testing/stageViews.ts';
import { act, close, document, media, source } from '../../testing/dom.ts';
import { load, openLine, tick } from '../../testing/aroundViews.ts';
import { caseViews } from '../../testing/beforeViews.ts';
import { openBefore } from '../../testing/openBefore.ts';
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
const FILLED = '.wl-button:not(.wl-button--quiet, .wl-button--link)', ENDS = ['Stop Dispatch', 'Stop for tonight'];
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
    assert.ok(drawn.filter((b) => b.matches(FILLED)).length <= 1, `${at}: ${drawn.map((b) => b.dataset.press)}`);
    for (const { key, press, stops } of all) {
      if (on === 'phone' && (NOT_ON_A_PHONE as readonly string[]).includes(press)) continue;
      const its = drawn.filter((b) => b.dataset.press === press), wants = all.filter((b) => b.press === press).length;
      assert.equal(its.length, wants, `${at}: ${press}`);
      const place = press === 'away.leave' ? 'edge' : stops ? 'row' : m.stop === undefined || key === 'planGone' || key === 'standing' ? 'under' : null;
      // A step of Dispatch has its button at the edge, or beside its words where several are asked. Its links stand under the words, on a phone with the button.
      const asks = (m.step?.questions ?? []).filter((q) => !(q.key === 'tracker' && q.quiet)).length;
      if (!place && m.sentence) for (const b of its) {
        const of = b.matches('.wl-button--link') ? (on === 'phone' ? ['edge', 'under'] : ['under', 'edge']) : [asks > 1 ? (on === 'phone' ? 'under' : 'beside') : 'edge'];
        assert.ok(of.includes(placeOf(b)), `${at}: ${press} ${placeOf(b)}, not ${of}`);
        seen.dispatch = (seen.dispatch ?? 0) + 1;
      }
      if (place && (m.sentence || m.step?.questions)) for (const b of its) { assert.equal(placeOf(b), place, `${at}: ${press}`); seen[place] = (seen[place] ?? 0) + 1; }
    }
    // The way to stop it all is there once wherever the stage has one.
    assert.equal(page.all('.wl-app-shell__top [data-press]').filter((b) => ENDS.includes(b.textContent!.trim())).length, m.stop ? 1 : 0, `${at}: Stop Dispatch`);
    end();
  }
  for (const place of ['edge', 'row', 'under', 'dispatch']) assert.ok(seen[place] > 5, `${place}: ${seen[place]}`);
});

test('before a flight what the last one left has its presses under its words, and Dispatch stands at the edge', async () => {
  let under = 0;
  for (const phone of [false, true]) for (const name of ['unsent', 'unsentSeveral', 'unsentElsewhere', 'unsentOff', 'unsentOwn', 'parked', 'connected'] as const) {
    media.phone = phone;
    const b = await openBefore(caseViews[name]()), drawn = b.page.all<HTMLElement>('.wl-app-shell__top :is(.wl-app-shell__said, .wl-app-shell__side) [data-press]'), ids = drawn.map((e) => e.dataset.press!), at = `${name}, phone ${phone}: ${ids}`;
    assert.equal(new Set(ids).size, ids.length, at);
    assert.ok(drawn.filter((e) => e.matches(FILLED)).length <= 1, at);
    const its = name === 'parked' ? 2 : name === 'connected' ? 0 : name === 'unsentOff' ? 2 : 3, left = drawn.filter((e) => placeOf(e) === 'under');
    assert.equal(left.length, its, at);
    assert.ok(drawn.filter((e) => !left.includes(e)).every((e) => placeOf(e) === 'edge'), at);
    assert.equal(drawn.filter((e) => e.textContent === 'Dispatch' && placeOf(e) === 'edge').length, 1, at);
    under += left.length;
    b.end();
  }
  assert.ok(under > 20, `${under}`);
});

const through = (counts: boolean): Snapshot => { const [s] = stageViews.starting.through() as [Snapshot, boolean]; if (counts) s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 }; return s; };
test('a countdown that comes and goes leaves every press of Dispatch where it stands, and the focus on it', async () => {
  const cases: [string, () => Snapshot, () => Snapshot][] = [
    ['beside one question', () => load('vatsim-submit'), () => stageViews.dispatch.count()[0]], ['beside two', () => load('vatsim-differs'), () => stageViews.dispatch.three()[0]],
    ['beside the start of the apps', () => stageViews.starting.start()[0], () => { const s = stageViews.starting.start()[0]; s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 }; return s; }], ['of the question itself', () => load('vatsim-connect'), () => load('vatsim-connect-countdown')],
  ];
  const own = (page: Page) => new Map(page.all<HTMLElement>(DRAWN).filter((b) => b.textContent !== 'Stop' && !/^atc\./.test(b.dataset.press!)).map((b) => [b.dataset.press!, b]));
  for (const phone of [false, true]) for (const [name, calm, counts] of cases) for (const press of ['more.cancel', 'dis.skip']) {
    media.phone = phone;
    const { page, sent, end } = await openLine(calm()), was = own(page), places = new Map([...was].map(([id, b]) => [id, placeOf(b)])), at = `${name}, phone ${phone}, ${press}`;
    const held = was.get(press);
    let last = was;
    act(() => held?.focus());
    const alone = name !== 'of the question itself';
    const same = (when: string, all: boolean) => {
      // Nothing of Dispatch moves for the Stop on a phone: it stands beside words that have its height, or under all of them.
      for (const stop of phone ? page.all('.wl-app-shell__ask > .wl-app-shell__presses > *') : []) assert.ok(stop.closest('.wl-app-shell__said') ? stop.closest('[data-steady][data-one]')?.querySelector('.wl-step-note__said') : [...own(page).values()].every((b) => b.compareDocumentPosition(stop) & 4), `${at}, ${when}: the Stop takes a row over them`);
      if (phone) assert.ok(page.all('.wl-app-shell__ask .wl-sentence').every((e) => e.closest('.wl-step-note__said, .wl-page-around__held-was')), `${at}, ${when}: the height`);
      const now = own(page), both = [...now].filter(([id]) => was.has(id));
      assert.ok(was.size > 0 && (!alone || now.has('more.cancel')), `${at}, ${when}`);
      if (all) assert.deepEqual([...now.keys()], [...was.keys()], `${at}, ${when}`);
      for (const [id, b] of both) { assert.equal(placeOf(b), places.get(id), `${at}, ${when}: ${id}`); assert.ok(!last.has(id) || last.get(id) === b, `${at}, ${when}: ${id} is put there anew`); }
      if (held && alone) assert.ok(document.activeElement === held, `${at}, ${when}: the focus`);
      last = now;
    };
    page.update(counts());
    await tick();
    assert.ok(page.all('.wl-app-shell__ask > .wl-app-shell__presses button').length === 1, at);
    same('it counts', alone);
    page.update(calm());
    await tick();
    assert.equal(page.all('[data-gone]').length, 1, at);
    same('it has ended', alone);
    await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
    assert.equal(page.all('[data-gone]').length, 0, at);
    same('its place is free', alone);
    assert.equal(sent.length, 0, at);
    end();
  }
});

test('on a phone the place of a countdown stays under the presses when a new question comes as it ends', async () => {
  media.phone = true;
  const { page, end } = await openLine(stageViews.dispatch.count()[0]), under = (b: Element) => !b.closest('.wl-app-shell__said');
  assert.ok(under(page.find('[data-press="deb.leave"]')));
  page.update(load('vatsim-differs'));
  await tick();
  assert.ok(page.all('.wl-app-shell__ask').length > 1 && under(page.find('[data-gone]')));
  end();
});

/** The rows, each with its buttons, or "-" where only the place of one is kept. */
const rows = (page: Page) => page.all('.wl-app-shell__ask').map((row) => [...row.querySelectorAll(':scope > .wl-app-shell__presses > *')].map((b) => (b.hasAttribute('data-gone') ? '-' : b.getAttribute('data-press'))).join(' '));
const late = { count: () => load('vatsim-submit'), counts: () => load('vatsim-connect-countdown'), three: () => load('vatsim-differs') };
test('risk 1: a Stop that ends leaves its place empty for two seconds, and no other press comes there', async () => {

  const cases: [string, () => Snapshot, () => Snapshot][] = [...Object.entries(late).map(([name, then]): [string, () => Snapshot, () => Snapshot] => [name, () => stageViews.dispatch[name as keyof typeof late]()[0], then]), ['alone', () => through(true), () => through(false)], ['alone, then asked', () => through(true), () => load('vatsim-submit')], ['to connect', () => load('vatsim-connect-countdown'), () => load('vatsim-connect')]];
  for (const phone of [false, true]) for (const [name, first, then] of cases) {
    media.phone = phone;
    const { page, sent, end } = await openLine(first()), was = rows(page), at = `${name}, phone ${phone}`, i = was.indexOf(name === 'to connect' ? 'dis.stop' : 'deb.leave');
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
    assert.equal(page.all('[data-gone]').length, 0, at);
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
