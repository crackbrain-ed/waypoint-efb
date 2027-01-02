// The page of a flight: what the stage gives is drawn, an old reading with its age.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot, Value } from '../../state.ts';
import { act, close, document, media, pageTools, render, source, window, type Page } from '../../testing/dom.ts';
import { openLine, openWaiting, tick } from '../../testing/line.ts';
import { answers } from '../../testing/wire.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { load } from '../../testing/snapshots.ts';
import { calling, droppedOut, stageViews } from '../../testing/stageViews.ts';

after(close);
const { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
const { valueProps } = await source('/src/pages/stageParts.tsx') as typeof import('../stageParts.tsx');
const pause = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; return s; };

/** The words of the sentence, without the links under them. */
const said = (page: { find: (selector: string) => HTMLElement }) => { const words = page.find('.wl-sentence__words').cloneNode(true) as HTMLElement; words.querySelector('.wl-step-note__outs')?.remove(); return words.textContent; };

test('cruise: the sentence, the values, the line and the button', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'));
  assert.equal(page.find('.wl-lead-value').dataset.v, 'air.togo');
  assert.equal(page.text('.wl-lead-value__name'), 'To go');
  assert.deepEqual(page.all('.wl-value .wl-value__label .wl-value__name').map((e) => e.textContent), ['Level', 'IAS', 'Ground speed', 'Wind', 'Fuel, plan', 'Landing', 'Montevideo, likely']);
  assert.match(page.text('.wl-sentence__words'), /^Severe turbulence near XAAAC/);
  assert.equal(page.text('.wl-header__route'), 'XEXA to XEXB');
  assert.equal(page.find('svg.wl-line').getAttribute('aria-label'), 'The flight from XEXA to XEXB as one line, 107 NM to go');
  assert.ok(page.all('.wl-aircraft path').length > 0);
  // Each value with something behind it opens its list, and says so; none is open.
  const values = page.all('.wl-lead-value, .wl-value');
  assert.deepEqual([values.length, values.filter((e) => e.matches('button[aria-haspopup="dialog"][aria-expanded="false"]')).length, page.all('.wl-value__opens, .wl-lead-value__opens').length], [8, 5, 5]);
  assert.deepEqual(values.filter((e) => !e.matches('button')).map((e) => e.dataset.v), ['air.ias', 'air.gs', 'air.eta']);
  assert.equal(document.querySelector('.wl-more-list'), null);
  end();
});

const panel = () => document.querySelector<HTMLElement>('.wl-popover, .wl-bottom-sheet');
const valueOf = (page: Page, wire: string) => page.find(`[data-press="more.value"][data-v="${wire}"]`);
const rowsOf = () => [...panel()!.querySelectorAll('.wl-more-list__row')].map((r) => [r.querySelector('dt')!.textContent, r.querySelector('dd')!.textContent]);
const readable = (page: Page, wire: string) => { page.click(valueOf(page, wire)); return Object.fromEntries(rowsOf()) as Record<string, string>; };

test('the lists of cruise: each value of today that has no place on the screen is one press away', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'));
  const stage = readable(page, 'air.togo');
  assert.equal(panel()!.querySelector('h2')!.textContent, 'Cruise');
  assert.match(stage['To go'], /^in about \d+ (h|min)/);
  assert.match(stage.Autopilot, /^(On|Off|Not seen on yet in this flight\. It is off, or this aircraft doesn't report it\.|This aircraft doesn't report its autopilot\.)$/);
  assert.match(stage['Track, true'], /^\d{3}°$/);
  assert.match(stage['In the air'], /\d/);
  assert.match(stage['OAT'], /\d+ °C/);
  assert.deepEqual(Object.keys(stage).filter((label) => /^How /.test(label)), []);
  assert.equal(stage['Read from'], undefined);
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  assert.match(readable(page, 'air.fuel')['Landing fuel'], /^[\d,]+ kg plan$/);
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  const wind = readable(page, 'air.wind');
  assert.match(wind['Against the track'], /\d/);
  assert.match(wind['Direction, true'], /^\d{3}°$/);
  end();
  // Without a plan the way flown stands there.
  const free = await openLine(load('cruise')), lead = free.page.find('.wl-lead-value').dataset.v!;
  assert.match(readable(free.page, lead).Flown, /^[\d,]+ NM$/);
  free.end();
});

test('a list closes by Escape, by a press beside it and by its own value, and the focus is back on the value; its readings go on', async () => {
  const s = load('vatsim-cruise'), { page, end } = await openLine(s), value = valueOf(page, 'air.fuel');
  for (const close of [() => page.key('Escape'), () => page.click(document.querySelector<HTMLElement>('.wl-scrim')!)]) {
    value.focus();
    page.click(value);
    assert.equal(value.getAttribute('aria-expanded'), 'true');
    close();
    assert.equal(panel(), null);
    assert.equal(document.activeElement, value);
  }
  page.click(valueOf(page, 'air.wind'));
  const box = panel(), next = structuredClone(s);
  next.values.windFrom!.value = 123;
  page.update(next);
  await tick();
  assert.equal(panel(), box, 'it stays open while it is read anew');
  assert.equal(Object.fromEntries(rowsOf())['Direction, true'], '123°');
  end();
});

test('risk 11: an open list closes when its value is gone or the stage is another, and does not come back by itself', async () => {
  const s = load('vatsim-cruise'), { page, end } = await openLine(s), without = structuredClone(s);
  Object.assign(without.values.windFrom!, { state: 'unavailable', value: null });
  page.click(valueOf(page, 'air.wind'));
  for (const now of [without, s]) {
    page.update(now);
    await tick();
    assert.equal(panel(), null);
  }
  assert.equal(document.querySelector('[inert]'), null, 'the page is in reach again');
  page.click(valueOf(page, 'air.wind'));
  for (const now of [load('climb'), s]) {
    page.update(now);
    await tick();
    assert.equal(panel(), null);
  }
  end();
});

test('a value that is read again closes its list, which had only its age, and opens none', async () => {
  const s = load('vatsim-cruise'), old = structuredClone(s), { page, end } = await openLine(s);
  old.values.groundSpeed!.state = 'stale';
  page.update(old);
  await tick();
  page.click(valueOf(page, 'air.gs'));
  assert.match(rowsOf().join(), /^Read from,the sim, last read \d\d:\d\dZ$/);
  page.update(s);
  await tick();
  assert.equal(panel(), null);
  assert.equal(document.querySelector('[inert]'), null);
  assert.equal(page.all('[data-press="more.value"][data-v="air.gs"]').length, 0);
  end();
});

test('risk 11: the caution stays in the page while a list is open, and on a phone the list is a sheet with its title and Close', async () => {
  media.phone = true;
  const { page, end } = await openLine(load('vatsim-cruise'));
  page.click(valueOf(page, 'air.fuel'));
  assert.ok(panel()!.matches('.wl-bottom-sheet'));
  assert.equal(panel()!.querySelector('h2')!.textContent, 'Fuel');
  assert.match(page.text('.wl-sentence[data-tone="caution"]'), /^Severe turbulence/);
  page.click(panel()!.querySelector<HTMLElement>('[data-press="overlay.close"]')!);
  assert.equal(panel(), null);
  media.phone = false;
  end();
});

test('an old reading always has its age: its own, or in the sentence once for all, in every pinned answer that is drawn', async () => {
  let seen = 0;
  for (const [name, answer] of answers().live) for (const lost of [true, false]) {
    const s = structuredClone(answer) as Snapshot;
    if (!lost) pause(s);
    const m = stageModel(s, { lost });
    if (!m.built) continue;
    // The sentence has the age when a value leaves it to it; a sentence of the core's refusal has none, so each has its own again.
    const said = [m.sentence?.text, m.sentence?.second].join(' ');
    for (const v of m.values) if (v.state === 'stale') {
      const old = valueProps(v, s.now, lost).old;
      if (old === true) assert.match(said, / The values (are .* old|were read at \d\d:\d\dZ)\.|^No reading from MSFS for .* min\./, `${name}: ${v.label}`);
      else assert.match(old!, / old$|^read \d\d:\d\dZ$|^old reading$/, `${name}: ${v.label}`);
      assert.equal(typeof valueProps(v, s.now, lost, false).old, 'string', `${name}: ${v.label}`);
      seen++;
    }
  }
  assert.ok(seen >= 40, `${seen}`);
});

test('paused: the page says it once with the age of all, and a value that was old before keeps its own', async () => {
  const s = pause(load('vatsim-cruise')), at = (ago: number) => new Date(Date.parse(s.now) - ago * 1000).toISOString();
  s.sim.lastSampleAt = at(150);
  for (const v of Object.values(s.values) as Value[]) if (v.at) v.at = at(150);
  const { page, end } = await openLine(s);
  assert.equal(page.find('.wl-sentence').dataset.tone, 'caution', 'the warning keeps its place');
  assert.match(page.text('.wl-sentence__words'), /^Severe turbulence near XAAAC\. Sim paused\. The values are 2 min old\.$/);
  const values = page.all('.wl-lead-value, .wl-value');
  assert.deepEqual([values.length, values.filter((e) => e.dataset.state === 'stale').length, values.filter((e) => /old/.test(e.textContent!)).length], [8, 7, 0]);
  const calm = structuredClone(s);
  calm.flight!.warning = null;
  calm.values.indicatedSpeed!.at = at(900);
  page.update(calm);
  await tick();
  assert.equal(page.text('.wl-sentence__words'), 'Sim paused. The values are 2 min old.');
  assert.deepEqual(page.all('.wl-value').filter((e) => /old/.test(e.textContent!)).map((e) => [e.dataset.v, /15 min old$/.test(e.textContent!)]), [['air.ias', true]]);
  end();
});

test('while the core\'s refusal stands in the sentence, each old value has its age again', async () => {
  const s = pause(load('vatsim-cruise')), { page, sent, end } = await openLine(s);
  assert.equal(page.all('.wl-value').filter((e) => /old/.test(e.textContent!)).length, 0);
  page.click(page.button('Step away'));
  await tick();
  await sent[0].answer({ error: { message: 'The network does not answer.', code: 'x' } }, 409);
  assert.equal(page.all('.wl-lead-value, .wl-value').filter((e) => / old$/.test(e.textContent!)).length, 7);
  end();
});

test('the sim\'s state stands under the places while the page is on its way', async () => {
  for (const [state, says] of [['paused', 'Paused'], ['running', 'Running'], ['off', 'connected']] as const) {
    // In a flight a sim that is off is "Not connected".
    const s = load('vatsim-cruise');
    s.sim.state = state;
    const { page, end } = await openWaiting(s, 'flight');
    assert.equal(page.text('.wl-page-around__nav [data-v="sim.state"]').replace(/.* /, ''), says);
    end();
  }
});

test('the page has a hidden heading, and the header names the type; what else is known waits in the list of the callsign', async () => {
  const s = load('vatsim-cruise'), { page, end } = await openLine(s);
  assert.deepEqual([page.text('main h1.wl-said'), page.find('main h1').tabIndex], ['Cruise', -1]);
  assert.equal(page.text('.wl-header__meta'), 'Example flight, XTWN');
  end();
  const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
  assert.deepEqual(headOf(s).more.rows.map((r) => r.wire), ['more.example', 'more.scenario', 'more.airline', 'more.registration']);
  assert.equal(headOf({ ...s, source: 'live' } as Snapshot).meta, 'XTWN');
  const flown = structuredClone(s);
  flown.source = 'live' as Snapshot['source'];
  flown.flight!.start!.scenario = 'vamsysVatsim';
  flown.lists = { version: '1', at: null, airline: { name: 'Example Air' } as NonNullable<Snapshot['lists']>['airline'] };
  assert.equal(headOf(flown).meta, 'Example Air, XTWN');
});

test('without the core the page says so once, keeps its figures as old, and presses nothing', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'), { lost: true });
  assert.equal(page.text('.wl-sentence__words'), "wayPoint isn't answering. The values were read at 10:24Z.");
  assert.equal(page.all('.wl-value[data-state="ok"], .wl-lead-value[data-state="ok"]').length, 0);
  assert.equal(page.find('.wl-header__clock').dataset.state, 'stale');
  assert.equal(page.find('.wl-net-state').dataset.old, 'true', 'nobody knows whether it is still online');
  assert.equal(page.button('Step away').disabled, true);
  end();
});

test('Step away goes through the presses to the core once, and its ask is shown', async () => {
  const s = load('vatsim-cruise'), { page, sent, end } = await openLine(s);
  page.click(page.button('Step away'));
  await tick();
  assert.deepEqual(sent.map(({ url, body }) => [url, body]), [[`/api/flights/${s.flight!.id}/away/leave`, null]]);
  assert.equal(page.button('Step away').getAttribute('aria-busy'), 'true');
  page.click(page.button('Step away'));
  await tick();
  assert.equal(sent.length, 1, 'a second press sends nothing');
  // The core's ask comes into the same drawing.
  const asks = structuredClone(s);
  asks.flight!.asks = [{ ...structuredClone(load('vatsim-connect').flight!.asks!.find((a) => a.id === 'connect')!), state: 'current' }];
  await sent[0].answer(asks);
  page.update(asks);
  await tick();
  assert.equal(page.text('.wl-sentence .wl-tag'), 'Your turn');
  assert.match(said(page), /then press Connect\. wayPoint will see it\.$/);
  end();
});

test('what the core refused stands in the sentence, with what to do', async () => {
  const { page, sent, end } = await openLine(load('vatsim-cruise'));
  page.click(page.button('Step away'));
  await tick();
  await sent[0].answer({ error: { message: 'The network does not answer.', code: 'x' }, fix: 'Try again in a minute.' }, 409);
  assert.equal(page.find('.wl-sentence').dataset.tone, 'failed');
  assert.equal(page.text('.wl-sentence__words'), 'The network does not answer. Try again in a minute.');
  assert.equal(page.button('Step away').disabled, false);
  end();
});

test('an aircraft that cannot be placed any more stands where it was last, and dim', async () => {
  const s = load('vatsim-cruise'), { page, end } = await openLine(s);
  // Its share of the way between the two tops: another part of the line is in the picture then.
  const x = (id: string) => parseFloat(page.find(`[data-stop="${id}"]`).style.left), at = () => ((Number(/translate\(([\d.]+)/.exec(page.find('.wl-aircraft').getAttribute('transform')!)![1]) - x('toc')) / (x('tod') - x('toc'))).toFixed(2), was = at();
  const off = structuredClone(s);
  off.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' };
  page.update(off);
  await tick();
  assert.equal(at(), was);
  assert.equal(page.find('.wl-aircraft').dataset.dim, 'true');
  end();
});

test('risk 5: a product\'s name is text on the page, whatever is in it', async () => {
  const bad = structuredClone(wholeCatalogue()), id = bad.page!.about.find((a) => a.role === 'handling')!.id;
  for (const one of [...bad.plugins, ...bad.page!.tiles, ...bad.page!.about]) if (one.id === id) Object.assign(one, { name: '<img onerror=alert(1)>', called: '<img onerror=alert(1)>' });
  const { page, end } = await openLine(stageViews.stages.stand()[0]);
  act(() => pageTools.learn(bad));
  assert.match(page.text('.wl-sentence')!, /If <img onerror=alert\(1\)> asks/);
  assert.equal(document.querySelectorAll('img[onerror]').length, 0);
  act(() => pageTools.learn(wholeCatalogue()));
  end();
});

test('risk 2: a caution lies over the wind arrows and the marks of the line', async () => {
  const { page, end } = await openLine(stageViews.stages.warned()[0]);
  const svg = page.find('svg.wl-line'), nodes = [...svg.querySelectorAll('*')], first = (of: string) => nodes.findIndex((n) => n.matches(of)), last = (of: string) => nodes.findLastIndex((n) => n.matches(of));
  const caution = first('.wl-stretch[data-kind="turbulence"]');
  assert.ok(caution > 0 && last('.wl-wind-arrow') >= 0 && last('.wl-line__point') >= 0);
  assert.ok(caution > last('.wl-wind-arrow *') && caution > last('.wl-line__point'), 'drawn after them');
  assert.ok([...svg.querySelectorAll('text')].some((t) => t.textContent === 'turbulence'));
  end();
});

const key = (k: string, from: Element = document.activeElement!) => act(() => { from.dispatchEvent(new window.KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true })); });
const menuItems = () => [...document.querySelectorAll<HTMLElement>('[role="menuitem"]')];

test('risk 10: the online state opens its menu, arrows and Enter use it, and Escape gives the focus back', async (t) => {
  media.width = 1000;
  t.after(() => { media.width = Infinity; });
  const { page, sent, end } = await openLine(stageViews.cruise.flying()[0]), state = page.find('[data-press="net.menu"]');
  state.focus();
  page.click(state);
  assert.equal(state.getAttribute('aria-expanded'), 'true');
  assert.deepEqual(menuItems().map((e) => e.dataset.press), ['out.charts', 'net.track']);
  key('ArrowDown');
  const second = document.activeElement;
  key('ArrowUp');
  assert.ok(menuItems().includes(document.activeElement as HTMLElement) && document.activeElement !== second);
  page.key('Escape');
  assert.deepEqual([menuItems().length, document.activeElement], [0, state]);
  page.click(state);
  page.click(menuItems()[1]);
  await tick();
  assert.match(sent[0].url, /\/network\/track$/);
  end();
});

test('each way out is there once at 1000 and at 1001 px, says where it leads, and with nothing in its menu the online state is no button', async (t) => {
  t.after(() => { media.width = Infinity; });
  for (const [width, view, menu] of [[1000, stageViews.cruise.flying, true], [1001, stageViews.cruise.flying, false], [1000, stageViews.stages.taxiOut, true], [1001, stageViews.stages.taxiOut, false], [1000, stageViews.atc.call, true]] as const) {
    media.width = width;
    const { page, end } = await openLine(view()[0]), opens = page.all('[data-press="net.menu"]'), at = `${view.name} at ${width}`;
    assert.equal(opens.length > 0, menu, at);
    assert.ok(page.find('[data-v="head.net"]').textContent, at);
    if (menu) page.click(opens[0]);
    for (const [press, words, leads] of [['out.charts', 'Charts', 'Opens in Navigraph Charts'], ['net.track', 'Radar', 'Opens VATSIM Radar']]) {
      const all = [...document.querySelectorAll(`[data-press="${press}"]`)];
      assert.deepEqual(all.map((e) => [e.textContent, e.querySelector('svg[role="img"]')?.getAttribute('aria-label')]), [[words, leads]], `${press}, ${at}`);
    }
    // While a controller waits the page has no button for it.
    assert.deepEqual([document.querySelectorAll('[data-press="away.leave"]').length, menuItems().filter((e) => e.dataset.press === 'away.leave').length], view === stageViews.atc.call ? [1, 1] : view === stageViews.cruise.flying ? [1, 0] : [0, 0], `Step away, ${at}`);
    end();
  }
});

test('the open menu that loses its last entry gives the focus to the online state, and a closed one takes it from nobody', async (t) => {
  media.width = 1000;
  t.after(() => { media.width = Infinity; });
  const s = stageViews.cruise.flying()[0], none = structuredClone(s);
  none.setup!.chartsButton = false;
  none.flight!.network!.canTrack = undefined;
  for (const opened of [true, false]) {
    const { page, end } = await openLine(s), button = page.find('[data-press="net.menu"]');
    button.focus();
    if (opened) page.click(button);
    assert.equal(menuItems().includes(document.activeElement as HTMLElement), opened);
    page.update(none);
    await tick();
    const state = page.find('[data-v="head.net"]');
    assert.deepEqual([menuItems().length, state.tagName, document.activeElement === state], [0, 'SPAN', opened]);
    end();
  }
});

test('a speed that is read again keeps the focus that was on it or in its list, and takes it from nobody', async (t) => {
  t.after(() => { media.phone = false; });
  const places = { button: 'its own', list: 'its own', another: 'another', taken: 'another', nobody: 'nobody' };
  for (const [scene, wire] of [['vatsim-cruise', 'air.ias'], ['vatsim-cruise', 'air.gs'], ['vatsim-climb', 'air.vs']]) for (const phone of [false, true]) for (const [from, then] of Object.entries(places)) {
    media.phone = phone;
    const { page, end } = await openLine(pause(load(scene))), button = valueOf(page, wire), at = `${wire}, ${from}${phone ? ', phone' : ''}`;
    if (from === 'another') valueOf(page, 'air.wind').focus(); else if (from !== 'nobody') button.focus();
    if (from === 'list' || from === 'taken') { page.click(button); assert.ok(panel()!.contains(document.activeElement), at); }
    // Something else takes the focus while the list is open.
    if (from === 'taken') valueOf(page, 'air.wind').focus();
    page.update(load(scene));
    await tick();
    const value = page.find(`[data-v="${wire}"]`), has = document.activeElement;
    assert.ok(!value.matches('button') && !panel(), at);
    assert.equal(has === value ? 'its own' : has === document.body ? 'nobody' : has === valueOf(page, 'air.wind') ? 'another' : 'lost', then, at);
    // Old once more, it is the same button for the keyboard.
    page.update(pause(load(scene)));
    await tick();
    assert.ok(then !== 'its own' || (document.activeElement === valueOf(page, wire) && valueOf(page, wire).tabIndex === 0), at);
    end();
  }
});

test('off the network by itself there is one way back in the window, wide, narrow and on a phone, on the PC and on another device', async (t) => {
  t.after(() => { media.width = Infinity; media.phone = false; });
  const views = { taxiOut: stageViews.stages.taxiOut, flying: stageViews.cruise.flying, nosim: stageViews.missing.nosim, stand: stageViews.dispatch.off } as Record<string, () => [Snapshot, boolean]>;
  for (const [name, make] of Object.entries(views)) for (const quiet of [false, true]) for (const width of [1280, 1000, 390]) for (const here of ['pc', 'device'] as const) for (const lost of [false, true]) {
    const s = droppedOut(make()[0]), at = `${name}, ${width}, ${here}${quiet ? ', stays off' : ''}${lost ? ', the core lost' : ''}`;
    s.flight!.away!.quiet = quiet;
    Object.assign(media, { width, phone: width < 700 });
    const { page, end } = await openLine(s, { lock: { here }, lost }), opens = page.all('[data-press="net.menu"]')[0];
    if (opens) page.click(opens);
    const all = [...document.querySelectorAll<HTMLButtonElement>('[data-press="net.reconnect"], [data-press="away.back"]')];
    assert.deepEqual(all.map((b) => [b.textContent, b.disabled]), [['Reconnect', lost]], at);
    end();
  }
});

test('risk 9: nothing is opened without a press, Charts is a plain link, and what the core refuses is said', async () => {
  const { page, sent, end } = await openLine(stageViews.cruise.flying()[0]);
  await tick();
  assert.deepEqual(sent, []);
  const [charts, radar] = page.all('.wl-header__outs > *');
  assert.ok(charts.matches('a[href^="https://"][data-press="out.charts"]') && radar.matches('button[data-press="net.track"]'));
  page.click(radar);
  await tick();
  assert.deepEqual(sent.map((x) => x.url.replace(/.*flights\/[^/]+/, '')), ['/network/track']);
  await sent[0].answer({ error: { message: 'The network does not show you online.', code: 'x' } }, 409);
  assert.equal(page.text('.wl-sentence__words'), 'The network does not show you online.');
  end();
});

test('risk 3: a name and a message with markup stand as they were typed', async () => {
  const bad = '<script>alert(1)</script>', s = calling(stageViews.cruise.flying()[0], { text: bad });
  s.flight!.atc!.here[0].name = bad;
  const { page, end } = await openLine(s);
  assert.equal(said(page), `${bad} wants to talk to you. ${bad}`);
  page.click(valueOf(page, 'atc.calls'));
  assert.ok(panel()!.textContent!.includes(bad));
  assert.equal(document.querySelectorAll('.wl-root script').length, 0);
  end();
});

test('a call: rings leave the aircraft, not in still mode, and Clear sends once and takes it away', async () => {
  const { page, sent, end } = await openLine(calling(stageViews.cruise.flying()[0]));
  assert.ok(page.find('.wl-tag').textContent === 'Your turn' && page.all('.wl-app-shell__side--atc .wl-value').length === 0);
  assert.equal(page.all('.wl-line-activity').length, 1);
  assert.match(page.text('.wl-sentence__second')!, /^XAMPLE1, contact me/, 'the message stands there at once');
  page.click(page.button('Clear'));
  await tick();
  assert.equal(sent.length, 1);
  page.update(stageViews.cruise.flying()[0]);
  await tick();
  assert.deepEqual([page.all('.wl-line-activity').length, page.find('.wl-lead-value').dataset.v], [0, 'air.togo']);
  end();
  const quiet = await openLine(calling(stageViews.cruise.flying()[0]), { still: true });
  assert.equal(quiet.page.all('.wl-line-activity__ring').length, 0);
  quiet.end();
});

test('risk 4: the lost connection stands in the sentence and beside the callsign, and Reconnect asks the core once', async () => {
  const { page, sent, end } = await openLine(stageViews.atc.dropped()[0]);
  assert.deepEqual([page.find('.wl-sentence').dataset.tone, said(page)], ['caution', 'You are off VATSIM.Reconnect']);
  assert.match(page.find('.wl-net-state').outerHTML, /data-state="lost"/);
  page.click(page.button('Reconnect'));
  await tick();
  assert.equal(sent.length, 1);
  assert.match(sent[0].url, /\/away\//);
  end();
});

test('risk 2: the page stands still where the address or the setting says so, and nothing of it is kept', async () => {
  const root = document.documentElement;
  for (const [still, reduceMotion, says] of [[true, false, 'still'], [false, true, 'still'], [false, false, null]] as const) {
    const s = load('vatsim-cruise');
    s.look = { panelOpacity: 100, showTips: true, reduceMotion };
    const { sent, end } = await openLine(s, { still });
    assert.equal(root.getAttribute('data-wl-motion'), says);
    assert.deepEqual(sent, []);
    end();
  }
});

const view = (page: Page, id: 'phase' | 'leg') => page.find(`[data-press="line.whole"][value="${id}"]`), stopsOf = (page: Page) => page.all('.wl-line__press').map((e) => e.dataset.stop), open = (page: Page) => [page.text('[data-press="line.whole"][aria-checked="true"]'), stopsOf(page).includes('off')];
const PHASE = ['Phase', false], LEG = ['Leg', true];
const whole = (page: Page) => view(page, page.find('[data-press="line.whole"][aria-checked="true"]').getAttribute('value') === 'leg' ? 'phase' : 'leg');

test('the whole flight for a look: chosen for 20 s or until the phase is chosen, also with readings on the way, and nothing is sent', async (t) => {
  const s = stageViews.cruise.flying()[0], { page, sent, end } = await openLine(s);
  t.mock.timers.enable({ apis: ['setTimeout'] });
  assert.deepEqual(open(page), PHASE);
  page.click(whole(page));
  assert.deepEqual(open(page), LEG);
  act(() => t.mock.timers.tick(19000));
  page.update({ ...structuredClone(s) });
  assert.deepEqual(open(page), LEG);
  act(() => t.mock.timers.tick(1000));
  assert.deepEqual(open(page), PHASE);
  page.click(whole(page));
  page.click(whole(page));
  assert.deepEqual(open(page), PHASE);
  // The time of the one that was closed does not end the next.
  page.click(whole(page));
  act(() => t.mock.timers.tick(15000));
  page.click(whole(page)); page.click(whole(page));
  act(() => t.mock.timers.tick(15000));
  assert.deepEqual(open(page), LEG);
  // An arrow takes the one beside it, and the one that is chosen does nothing.
  key('ArrowLeft', view(page, 'leg'));
  assert.deepEqual([open(page), document.activeElement?.textContent], [PHASE, 'Phase']);
  page.click(view(page, 'phase'));
  assert.deepEqual(open(page), PHASE);
  assert.deepEqual(sent, []);
  end();
  act(() => t.mock.timers.tick(60000));
  t.mock.timers.reset();
  const later = await openLine(s);
  assert.deepEqual(open(later.page), PHASE, 'a page that is opened anew begins with the phase');
  later.end();
});

test('a new warning, a station to call, a call, another leg, another flight, a new airport and the question about it end the look at once; one that was there does not', async () => {
  const s = () => stageViews.cruise.flying()[0], change = (how: (s: Snapshot) => void) => { const now = s(); how(now); return now; };
  const calm = change((n) => { n.flight!.warning = null; }), soon = (n: Snapshot, minutes: number) => { const { atc } = n.flight!; atc!.next = [{ ...(atc!.next[0] ?? atc!.here[0]), callsign: 'XEXD_CTR', distanceNm: 40, minutes }]; };
  const gone = () => stageViews.going.afterElsewhere()[0], other = gone(); other.flight!.goingTo!.airport = 'XEXD';
  const approaching = stageViews.stages.descent()[0]; approaching.stage.id = 'approach';
  const warned = change((n) => { n.flight!.warning!.near = 'XAAAD'; });
  const far = change((n) => soon(n, 30)), near = change((n) => soon(n, 4));
  for (const [name, was, now] of [['warning', calm, s()], ['station', far, near], ['call', s(), calling(s())], ['leg', s(), stageViews.stages.descent()[0]], ['flight', s(), change((n) => { n.flight!.id = 'another'; })],
    ['the warning comes near another place', s(), warned], ['new airport', gone(), other], ['going question', calm, stageViews.going.elsewhere()[0]],
    ['descent to approach', stageViews.stages.descent()[0], approaching], ['a question', stageViews.away.away()[0], stageViews.away.planChanged()[0]], ['two questions', stageViews.away.away()[0], stageViews.away.called()[0]]] as const) {
    const { page, end } = await openLine(was);
    page.click(whole(page));
    assert.deepEqual(open(page), LEG, name);
    page.update(structuredClone(was)); await tick();
    assert.deepEqual(open(page), LEG, name);
    page.update(now); await tick();
    assert.deepEqual(open(page), PHASE, name);
    page.update(was); await tick();
    assert.deepEqual(open(page), PHASE, `${name}: it does not open by itself`);
    end();
  }
});

test('the choice is there where a phase hides a part of the flight, over the line on every width and beside several questions, and a list that is open keeps its stop', async (t) => {
  for (const [name, s, there] of [['stand', stageViews.stages.stand()[0], 'no'], ['taxi', stageViews.stages.taxiOut()[0], 'press'], ['not placed', stageViews.cruise.offroute()[0], 'no'], ['no plan', stageViews.cruise.free()[0], 'no'], ['emergency', stageViews.emergency.small()[0], 'no']] as const) {
    const { page, end } = await openLine(s);
    assert.equal(page.all('[data-press="line.whole"]').length ? 'press' : 'no', there, name);
    end();
  }
  for (const phone of [false, true]) {
    media.phone = phone;
    const { page, end } = await openLine(stageViews.cruise.flying()[0]);
    assert.equal(page.find('.wl-line__views [role="radiogroup"]').getAttribute('aria-label'), 'Line as');
    assert.deepEqual(page.all('.wl-line__views button').map((b) => b.textContent), ['Phase', 'Leg']);
    end();
  }
  media.phone = false;
  const { page, end } = await openLine(stageViews.cruise.flying()[0]);
  t.mock.timers.enable({ apis: ['setTimeout'] });
  page.click(whole(page));
  page.click(page.find('[data-stop="off"]'));
  act(() => t.mock.timers.tick(60000));
  assert.ok(panel() && stopsOf(page).includes('off'));
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  act(() => t.mock.timers.tick(20000));
  assert.deepEqual(open(page), PHASE);
  t.mock.timers.reset();
  end();
});

test('the focus goes from a stop that has left to the choice, and from a choice that goes to the heading of the page', async () => {
  const s = () => stageViews.cruise.flying()[0], { page, end } = await openLine(s());
  page.click(view(page, 'leg'));
  page.click(page.find('[data-stop="off"]'));
  page.update(calling(s())); await tick();
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!); await tick();
  assert.ok(document.activeElement === view(page, 'phase'), document.activeElement?.outerHTML);
  end();
  for (const [name, now] of [['emergency', stageViews.emergency.small()[0]], ['no place', stageViews.cruise.offroute()[0]]] as const) {
    const { page, end } = await openLine(s());
    view(page, 'phase').focus();
    page.update(now); await tick();
    assert.ok(document.activeElement === page.find('main h1'), `${name}: ${document.activeElement?.outerHTML.slice(0, 200)}`);
    end();
  }
  // Nobody was at the choice: the focus stays where it is.
  const other = await openLine(s());
  other.page.update(stageViews.emergency.small()[0]); await tick();
  assert.ok(document.activeElement === document.body);
  other.end();
});
