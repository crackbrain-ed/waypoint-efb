// The page of a flight in the new look: what the stage gives is drawn, an old reading with its age, and every other stage is today's page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot, Value } from '../../state.ts';
import { close, document, render, source } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';
import { answers } from '../../testing/wire.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
const { valueProps } = await source('/src/pages/fly/FlyPage.tsx') as typeof import('./FlyPage.tsx');
const pause = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; return s; };

test('risk 1: without the address the page is as it was, and nothing of the new one is in it', () => {
  const page = render(load('vatsim-cruise'));
  assert.equal(page.all('.wp-app').length, 1);
  assert.equal(page.all('[class*="wl-"]').length, 0);
  page.unmount();
});

test('cruise: the sentence, the values, the line and the button', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'));
  assert.equal(page.all('.wp-app, .wp-wallpaper').length, 0);
  assert.equal(page.find('.wl-lead-value').dataset.v, 'air.togo');
  assert.equal(page.text('.wl-lead-value__name'), 'To go');
  assert.deepEqual(page.all('.wl-value .wl-value__label .wl-value__name').map((e) => e.textContent), ['Level', 'IAS', 'Ground speed', 'Wind', 'Fuel, plan', 'Landing']);
  assert.match(page.text('.wl-sentence__words'), /^Severe turbulence near XAAAC/);
  assert.equal(page.text('.wl-header__route'), 'XEXA to XEXB');
  assert.equal(page.find('svg.wl-line').getAttribute('aria-label'), 'The flight from XEXA to XEXB as one line, 107 nm to go');
  assert.ok(page.all('.wl-aircraft path').length > 0);
  // The lists open with a later part: no value is a button, and none has the arrow of one.
  assert.equal(page.all('.wl-value button, button.wl-value, button.wl-lead-value, .wl-value__opens, .wl-lead-value__opens, .wl-more-list').length, 0);
  end();
});

test('an old reading always has its age, in every pinned answer that is drawn', async () => {
  let seen = 0;
  for (const [name, answer] of answers().live) for (const lost of [true, false]) {
    const s = structuredClone(answer) as Snapshot;
    if (!lost) pause(s);
    const m = stageModel(s, { lost });
    if (!m.built) continue;
    for (const v of m.values) if (v.state === 'stale') { assert.match(valueProps(v, s.now, lost).old!, / old$|^read \d\d:\d\dZ$|^old reading$/, `${name}: ${v.label}`); seen++; }
  }
  assert.ok(seen >= 40, `${seen}`);

  const s = pause(load('vatsim-cruise'));
  const { page, end } = await openLine(s);
  const figures = page.all('.wl-lead-value, .wl-value').filter((e) => e.dataset.state !== 'sign');
  assert.equal(figures.length, 7);
  for (const e of figures) assert.match(e.textContent!, /( min old|old reading)$/, e.textContent!);
  end();
});

test('without the core the page says so once, keeps its figures as old, and presses nothing', async () => {
  const { page, end } = await openLine(load('vatsim-cruise'), { lost: true });
  assert.equal(page.text('.wl-sentence__words'), "wayPoint isn't answering.");
  assert.equal(page.all('.wl-value[data-state="ok"], .wl-lead-value[data-state="ok"]').length, 0);
  assert.equal(page.find('.wl-header__clock').dataset.state, 'stale');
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
  // The core's ask has no place in the new drawing yet: the page of today shows it, in the new frame.
  const asks = structuredClone(s);
  asks.flight!.asks = [{ ...structuredClone(load('vatsim-connect').flight!.asks![0]), state: 'current' }];
  await sent[0].answer(asks);
  page.update(asks);
  await tick();
  assert.equal(page.all('.wl-page-around__today .wp-app').length, 1);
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
  const at = () => /translate\(([\d.]+)/.exec(page.find('.wl-aircraft').getAttribute('transform')!)![1], was = at();
  const off = structuredClone(s);
  off.flight!.place = { cantTell: 'The aircraft is more than 50 nm from the plan route.' };
  page.update(off);
  await tick();
  assert.equal(at(), was);
  assert.equal(page.find('.wl-aircraft').dataset.dim, 'true');
  end();
});

test('every other stage is the page of today in the new frame', async () => {
  for (const name of ['climb', 'start-empty'] as const) {
    const { page, end } = await openLine(load(name));
    assert.equal(page.all('.wl-page-around__today .wp-app').length, 1, name);
    assert.equal(page.all('.wl-nav-rail').length, 1, name);
    end();
  }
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
