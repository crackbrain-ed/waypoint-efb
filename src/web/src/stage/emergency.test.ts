// An emergency on the page: what stands there, what does not, and that nothing is claimed that nobody read.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { close, document, media, source } from '../testing/dom.ts';
import { emergency, near } from '../testing/emergencyViews.ts';
import { openLine } from '../testing/line.ts';
import { load } from '../testing/snapshots.ts';
import { calling, droppedOut } from '../testing/stageViews.ts';

after(close);
const { stageModel } = await source('/src/stage/model.ts') as typeof import('./model.ts');
const { moreOf } = await source('/src/stage/dialogs.ts') as typeof import('./dialogs.ts');
const { linesOf } = await source('/src/stage/around.ts') as typeof import('./around.ts');
const { emergencyLines } = await source('/src/stage/debrief/sim.ts') as typeof import('./debrief/sim.ts');
const { signOf } = await source('/src/stage/emergency.ts') as typeof import('./emergency.ts');
const SENT = 'Nothing is sent, closed or disconnected.';
const drawn = (s: Snapshot, page: object = {}) => { const m = stageModel(s, { lost: false, ...page }); assert.ok(m.built); return m; };
const cruise = () => emergency(load('vatsim-cruise'));
const told = (m: ReturnType<typeof drawn>) => m.values.map((v) => (v.state === 'sign' ? v.sign : [v.figure, v.unit, v.wire === "emg.runway" && v.under?.text].filter(Boolean).join(" ")));
const ways = (m: ReturnType<typeof drawn>) => m.step!.ways.map((w) => w.label);

test('risk 1: whatever asks, counts or calls, only the line and the ways to the other view stand there, also with everything shown', () => {
  const s = load('vatsim-cruise'), cases = { cruise: s, call: calling(load('vatsim-cruise')), dropped: droppedOut(load('vatsim-cruise')), away: load('vatsim-away'), taxi: load('vamsys-pegasus-amber'), ready: load('closing-countdown') };
  for (const [name, one] of Object.entries(cases)) for (const everything of [null, one.flight!.id]) {
    // A message is no ask: it stands there, as it was sent.
    if (name === 'call') {
      const { questions, ways: none } = drawn(emergency(one), { everything }).step!, [first, second] = questions!;
      assert.deepEqual([questions!.length, none, first.sentence.text, first.ways.at(-1)!.press], [2, [], SENT, 'emg.all']);
      assert.deepEqual([second.sentence.second, second.filled, second.quiet, second.ways.map((w) => w.press)], ['XAMPLE1, contact me on 126.700 please.', null, null, ['atc.clear']]);
      continue;
    }
    const m = stageModel(emergency(one), { lost: false, everything });
    if (!m.built) continue;
    assert.equal(m.sentence!.text, SENT, name);
    assert.deepEqual([m.buttons, m.over, m.stop, m.apps, m.calls, m.clear, m.ways.menu, m.step!.questions], [{ filled: null, quiet: null, link: null }, undefined, undefined, undefined, false, null, [], undefined], name);
    assert.deepEqual([...new Set(m.step!.ways.map((w) => w.press))].filter((p) => !['emg.next', 'emg.all'].includes(p)), [], name);
  }
  const c = emergency(load('closing-countdown')), at = { lost: false, place: 'pc', page: 'logbook' } as const;
  assert.ok(linesOf(load('closing-countdown'), at).length > 0);
  assert.deepEqual(linesOf(c, at), []);
  assert.deepEqual([moreOf(c, false).count, moreOf(cruise(), false).asks?.why], [null, 'Asks wait until the emergency ends.']);
  const over = load('vatsim-cruise');
  Object.assign(over.flight!, { quiet: true, afterEmergency: true });
  assert.equal(moreOf(over, false).asks!.why, 'Asks wait for 5 minutes after an emergency.');
});

test('risk 2 and 4: a length and a wind that nobody read say so, the wind says how old it is, and no airport is called suitable', () => {
  const s = cruise();
  assert.deepEqual(told(drawn(s)), ['XEXA 8 NM', '16/34 3,200 m', '8 kt from 250°']);
  assert.equal(drawn(s).values[2].under!.text, '24 min ago');
  assert.deepEqual(told(drawn(s, { near: 'XEXC' })), ['XEXC 21 NM', 'length not known', 'not known']);
  assert.deepEqual(told(drawn(s, { near: 'XEXD' }))[2], '3 kt gusts 14, variable');
  assert.deepEqual([ways(drawn(s)), ways(drawn(s, { near: 'XEXD' }))], [['Next nearest, XEXC', 'Show everything'], ['Nearest, XEXA', 'Show everything']]);
  // One that is not near any more gives way to the nearest.
  assert.equal(told(drawn(s, { near: 'XEXE' }))[0], 'XEXA 8 NM');
  const none = (why: 'noneNear' | 'noList' | 'noPlace') => { const m = drawn(emergency(load('vatsim-cruise'), { nearest: [], none: why })); return [told(m)[0], m.sentence!.second, ways(m).join(), m.line.nodes.length]; };
  assert.deepEqual([none('noneNear'), none('noList'), none('noPlace')], [
    ['None within 500 NM', undefined, 'Show everything', 0], ['Not known', 'wayPoint has no list of airports.', 'Show everything', 0], ['Not known', "wayPoint doesn't know where the aircraft is.", 'Show everything', 0],
  ]);
  assert.ok(!/suitable|divert|land at/i.test(JSON.stringify([drawn(s), signOf(s)])));
  assert.equal(told(drawn(emergency(load('vatsim-cruise'), { nearest: [near('XEXA', 0.3)] })))[0], 'XEXA under 1 NM');
});

test('a small airfield leads only where no other is near, and "nearest" stands only over what is it', () => {
  const small = (icao: string, nm: number) => near(icao, nm, { small: true }), of = (nearest: ReturnType<typeof near>[]) => emergency(load('vatsim-cruise'), { nearest });
  const seen = (s: Snapshot, page: object = {}) => { const m = drawn(s, page); return [m.values[0].label, m.values[0].figure, ...ways(m).slice(0, -1)]; };
  const mixed = of([small('XEXE', 4), near('XEXA', 8), small('XEXB', 12), near('XEXC', 21), near('XEXD', 64)]);
  assert.deepEqual(seen(mixed), ['Nearest larger airport', 'XEXA', 'Next, XEXC']);
  assert.deepEqual(seen(mixed, { near: 'XEXC' }), ['Airport', 'XEXC', 'Next, XEXD']);
  assert.deepEqual(seen(mixed, { near: 'XEXD' }), ['Airport', 'XEXD', 'Nearest larger, XEXA']);
  assert.deepEqual(seen(mixed, { near: 'XEXB' })[1], 'XEXA');
  assert.deepEqual(ways(drawn(mixed, { everything: mixed.flight!.id })), ['Nearest larger airport']);
  const rows = drawn(mixed).list.rows.filter((r) => r.wire === 'emg.near');
  assert.deepEqual(rows.map((r) => [r.label, String(r.text).includes('small airfield')]), [['XEXE', true], ['XEXA', false], ['XEXB', true], ['XEXC', false], ['XEXD', false]]);
  assert.deepEqual(seen(of([near('XEXA', 8), small('XEXB', 12), near('XEXC', 21)])), ['Nearest airport', 'XEXA', 'Next, XEXC']);
  assert.deepEqual(seen(of([small('XEXE', 4), small('XEXB', 12)])), ['Nearest airport', 'XEXE']);
});

test('the press stands under More while the core takes it, and the one that ends it also behind the sign, on a phone and on every page', async () => {
  assert.equal(moreOf({ ...load('vatsim-ready') }, false).emergency, null);
  assert.equal(moreOf(cruise(), true).emergency, null);
  const press = (id: string, text?: string) => { const b = [...document.querySelectorAll<HTMLElement>(`[data-press="${id}"]`)].find((e) => !text || e.textContent === text); assert.ok(b, `${id} ${text}`); return b; };
  const flying = load('vatsim-cruise'), id = flying.flight!.id;
  for (const phone of [false, true]) {
    media.phone = phone;
    const first = await openLine(flying);
    first.page.click(press('more.open'));
    first.page.click(press('emg.turn', 'Emergency'));
    assert.deepEqual(first.sent.map((x) => x.url), [`/api/flights/${id}/emergency/on`]);
    first.end();
    const { page, sent, end } = await openLine(cruise());
    page.click(press('emg.all', 'Show everything'));
    assert.ok(document.querySelector('.wl-app-shell__foot'));
    page.click(press('emg.all', 'Nearest airport'));
    assert.equal(document.querySelector('.wl-app-shell__foot'), null);
    page.click(press('emg.next'));
    assert.equal(page.text('.wl-lead-value__word'), 'XEXC');
    page.click(press('emg.sign'));
    page.click(press('emg.turn', 'End emergency'));
    assert.deepEqual(sent.map((x) => x.url), [`/api/flights/${id}/emergency/off`]);
    // What was looked at belongs to that emergency: the next one begins with the nearest airport.
    page.click(press('emg.all', 'Show everything'));
    page.update(structuredClone(flying));
    const again = emergency(load('vatsim-cruise'));
    again.flight!.emergency!.from = again.now;
    page.update(again);
    assert.deepEqual([page.text('.wl-lead-value__word'), document.querySelector('.wl-app-shell__foot')], ['XEXA', null]);
    page.click(press('emg.next'));
    page.update(cruise());
    assert.equal(page.text('.wl-lead-value__word'), 'XEXA');
    end();
  }
  media.phone = false;
});

test('the sign says who said it and when, and the debrief tells it as a fact', () => {
  const text = (s: Snapshot) => signOf(s)!.list.rows[0];
  assert.deepEqual([text(cruise()).label, text(emergency(load('vatsim-cruise'), { by: 'network' })).label], ['You said it', 'VATSIM showed squawk 7700']);
  const span = { from: '2026-01-10T10:26:00Z', to: '2026-01-10T10:41:00Z', by: 'pilot' as const };
  assert.deepEqual(emergencyLines({ emergencies: [span, { ...span, to: null }] } as never).map((l) => l.text), ['Emergency from 10:26Z to 10:41Z.', 'Emergency from 10:26Z. wayPoint did not see its end.']);
});
