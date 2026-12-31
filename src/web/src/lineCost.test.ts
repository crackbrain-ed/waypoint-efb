// The cap on what the page of a flight draws, without a browser: the scenes of scripts/lineCost.mjs under a screen of the test's. The page may draw
// at most 30 times a second, asks for no frame while nothing is at work and no reading came, and writes the sky once for one colour. What a style
// moves is held by the style: in steps, so that nothing is drawn between two of them. The script measures the same in the real program.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, beforeEach, test } from 'node:test';
import type { Snapshot } from './state.ts';
import { costScenes, costView, costWeathers, later } from './testing/costViews.ts';
import { debriefViews, whole } from './testing/debriefViews.ts';
import { stageViews } from './testing/stageViews.ts';
import { act, close, document, source, window } from './testing/dom.ts';
import { openLine } from './testing/line.ts';
import { parse } from '../../../design-system/line/tools/css.mjs';
import { STOPPED_AT } from '../scripts/pictures.mjs';

after(close);
const { FRAMES, ladder, LATE } = await source('/src/ui/line/lineClock.ts') as typeof import('./ui/line/lineClock.ts');
Object.defineProperty(document, 'hasFocus', { value: () => true });

/** A screen whose frames the test gives. */
const screen = { now: 0, wait: new Map<number, (now: number) => void>(), asked: 0 };
Object.assign(globalThis, { requestAnimationFrame: (f: (now: number) => void) => { screen.wait.set(++screen.asked, f); return screen.asked; }, cancelAnimationFrame: (id: number) => { screen.wait.delete(id); } });
Object.defineProperty(performance, 'now', { value: () => screen.now });
beforeEach(() => { screen.wait.clear(); ladder.reset(); });

interface Cost { seconds: number; drawn: number; most: number; asked: number; sky: string[] }
/** Plays so many seconds, on a screen of so many hertz, with a reading each second where `reading` gives one. */
function play(page: { update: (s: Snapshot) => void }, seconds: number, hz: number, reading?: (second: number) => Snapshot): Cost {
  const cost: Cost = { seconds, drawn: 0, most: 0, asked: 0, sky: [] }, asked = screen.asked;
  const seen = new window.MutationObserver(() => {});
  seen.observe(document.body, { subtree: true, childList: true, attributes: true, characterData: true, attributeOldValue: true });
  const look = () => { const all = seen.takeRecords(); for (const r of all) if (r.attributeName === 'style' && (r.target as Element).classList.contains('wl-sky-ground')) cost.sky.push((r.target as Element).getAttribute('style') === r.oldValue ? 'same' : 'new'); return all.length > 0; };
  for (let s = 0; s < seconds; s++) {
    if (reading) act(() => page.update(reading(s + 1)));
    look();
    let drawn = 0;
    for (let i = 0; i < hz; i++) {
      screen.now += 1000 / hz;
      const all = [...screen.wait.values()];
      screen.wait.clear();
      act(() => { for (const f of all) f(screen.now); });
      if (look()) drawn++;
    }
    cost.drawn += drawn;
    cost.most = Math.max(cost.most, drawn);
  }
  seen.disconnect();
  cost.asked = screen.asked - asked;
  return cost;
}
/** What is over the cap. `quiet`: nothing is at work and no reading came. */
const over = (c: Cost, quiet: boolean) => [c.most > FRAMES && `${c.most} drawings in a second`, quiet && c.asked > 0 && `${c.asked} frames asked for at rest`, quiet && c.drawn > 0 && `${c.drawn} drawings at rest`, c.sky.includes('same') && 'the sky written again in the same colour'].filter(Boolean);

test('risk 1: no scene asks for a frame without a reading, and none draws more than the cap with one a second', async () => {
  for (const scene of costScenes) for (const weather of costWeathers) {
    const told = costView(scene, weather), { page, end } = await openLine(told, { still: false });
    play(page, 1, 60);
    assert.deepEqual(over(play(page, 3, 60), true), [], `${scene} ${weather} at rest`);
    // As it is flown, and so fast that the aircraft glides with every reading.
    for (const [fast, hz] of [[1, 60], [60, 60], [60, 144]] as const) assert.deepEqual(over(play(page, 4, hz, (s) => later(told, s * fast)), false), [], `${scene} ${weather}, ${fast} times as fast on ${hz} Hz`);
    end();
  }
});

test('risk 1: another stage is one move of the whole page: the words are read out once, and then nothing runs', async () => {
  const { page, end } = await openLine(stageViews.stages.linedUp()[0], { still: false });
  play(page, 1, 60);
  act(() => page.update(stageViews.stages.climb()[0]));
  const said = [...document.querySelectorAll('main .wl-sentence [role="status"]')].map((e) => e.textContent);
  assert.deepEqual([said.length, document.querySelectorAll('.wl-app-shell__was[inert]').length], [1, 1]);
  const cost = play(page, 2, 60);
  assert.ok(cost.drawn > 20 && cost.most <= FRAMES, JSON.stringify(cost));
  assert.equal(document.querySelector('.wl-app-shell__was'), null);
  assert.deepEqual(over(play(page, 2, 60), true), []);
  end();
});

test('the debrief takes the move over from the page of the flight: the old words go in its place', async () => {
  const { page, end } = await openLine(stageViews.stages.taxiIn()[0], { still: false, debrief: async () => whole() });
  play(page, 1, 60);
  act(() => page.update(debriefViews.done().told));
  assert.deepEqual([document.querySelectorAll('[data-v="deb.say"]').length, document.querySelectorAll('.wl-app-shell__was[inert]').length], [1, 1]);
  play(page, 2, 60);
  assert.equal(document.querySelector('.wl-app-shell__was'), null);
  end();
});

test('the aircraft does glide in these scenes, so the cap is tried', async () => {
  const told = costView('cruise', 'none'), { page, end } = await openLine(told, { still: false }), cost = play(page, 4, 144, (s) => later(told, s * 60));
  end();
  assert.ok(cost.drawn > 20 && cost.asked > cost.drawn, JSON.stringify(cost));
});

test('planted: a loop of frames, a drawing in each of them, and a sky written twice are all seen', async () => {
  const told = costView('cruise', 'none'), { page, end } = await openLine(told, { still: false }), line = document.querySelector('.wl-line')!, sky = document.querySelector('.wl-sky-ground')!;
  play(page, 1, 60);
  let on = true;
  const loop = () => { if (on) requestAnimationFrame(loop); };
  loop();
  assert.deepEqual(over(play(page, 1, 60), true), ['60 frames asked for at rest']);
  on = false;
  play(page, 1, 60);
  let n = 0;
  const draws = () => { line.setAttribute('data-planted', String(n++)); if (n < 100) requestAnimationFrame(draws); };
  draws();
  assert.match(String(over(play(page, 1, 60), false)), /^60 drawings in a second$/);
  play(page, 1, 60);
  sky.setAttribute('style', sky.getAttribute('style')!);
  assert.deepEqual(over(play(page, 1, 60, () => { sky.setAttribute('style', sky.getAttribute('style')!); return later(told, 1); }), false), ['the sky written again in the same colour']);
  end();
});

test('D3.6: in still mode a reading asks for no frame, and one that shows the same writes nothing', async () => {
  const told = costView('cruise', 'wind'), { page, end } = await openLine(told, { still: true });
  play(page, 1, 60);
  const cost = play(page, 5, 60, () => structuredClone(told));
  assert.deepEqual([cost.asked, cost.drawn, cost.sky], [0, 0, []]);
  // A minute of cruise: the aircraft and what lies ahead are drawn by whole pixels, and the figures when they change.
  const seen = new window.MutationObserver(() => {});
  seen.observe(document.body, { subtree: true, childList: true, attributes: true, characterData: true });
  let drawn = 0;
  for (let s = 1; s <= 60; s++) { act(() => page.update(later(told, s))); if (seen.takeRecords().length) drawn++; }
  seen.disconnect();
  end();
  assert.ok(drawn >= 5 && drawn <= 45, `${drawn} drawings in 60 readings`);
});

type Rule = { sel: string; at: string[]; decls: [string, string][] };
const parts = new URL('../../../design-system/line/components/', import.meta.url), read = (file: string) => readFileSync(new URL(file, parts), 'utf8');
const time = Object.fromEntries([...readFileSync(new URL('../tokens.css', parts), 'utf8').matchAll(/(--wl-motion-(?:work|drift|fall)): ([\d.]+)s;/g)].map(([, name, s]) => [name, Number(s)]));
/** How often a second each movement without an end is drawn; Infinity where it is not in steps. */
function rates(css: string): { on: string; rate: number }[] {
  const { rules } = parse(css) as { rules: Rule[] };
  return rules.flatMap(({ sel, at, decls }) => (at.some((a) => a.startsWith('@keyframes')) ? [] : decls.filter(([p]) => p === 'animation').flatMap(([, v]) => v.split(/, (?=wl-)/)).filter((v) => /infinite/.test(v))).map((v) => {
    const [, name, of] = /^([\w-]+) var\((--wl-motion-\w+)\)/.exec(v)!, steps = Number(/steps\((\d+)\)/.exec(v)?.[1] ?? Infinity);
    const frames = rules.filter((r) => r.at.some((a) => a === `@keyframes ${name}`)), stops = new Set(['0%', '100%', ...frames.flatMap((r) => r.sel.split(',').map((s) => s.trim().replace(/^from$/, '0%').replace(/^to$/, '100%')))]);
    // Every stop has every property the others have: else one of them goes in steps of another length.
    const whole = frames.length === 1 || frames.every((r) => r.decls.length === frames[0].decls.length);
    return { on: sel, rate: whole ? (steps * (stops.size - 1)) / time[of] : Infinity };
  }));
}

test('risk 1: what a style moves without an end is drawn at most 30 times a second', () => {
  const all = readdirSync(parts).filter((f) => f.endsWith('.css')).flatMap((f) => rates(read(f)));
  assert.ok(all.length >= 13, `${all.length}`);
  assert.deepEqual(all.filter((r) => r.rate > FRAMES + 0.001), []);
  // Planted: one without steps, one with too many, one whose parts go in other steps.
  const on = '.wl-x[data-work="on"] { animation: wl-x var(--wl-motion-work)', frames = '@keyframes wl-x { to { opacity: 0; } }';
  for (const css of [`${on} linear infinite; } ${frames}`, `${on} steps(60) infinite; } ${frames}`, `${on} steps(18) infinite; } @keyframes wl-x { 0% { opacity: 0; transform: none; } 50% { opacity: 1; } 100% { opacity: 0; transform: none; } }`]) assert.ok(rates(css)[0].rate > FRAMES, css);
});

test('the pictures of the page stop what repeats in the middle of a step, where a rounding changes nothing', () => {
  const near = (ms: number, rate: number) => { const steps = (ms * rate) / 1000; return Math.abs(steps - Math.round(steps)); }, all = readdirSync(parts).filter((f) => f.endsWith('.css')).flatMap((f) => rates(read(f)));
  for (const { on, rate } of all) assert.ok(near(STOPPED_AT, rate) > 0.4, `${on}: ${near(STOPPED_AT, rate)}`);
  assert.ok(all.some(({ rate }) => near(400, rate) < 0.001), 'planted: 400 is where steps change');
});

test('what stands is seen whole: nothing is paused on its way, where it may be faint or gone', () => {
  const files = readdirSync(parts).filter((f) => f.endsWith('.css')), paused = (css: string) => /\bpaused\b|play-state/.test(css);
  assert.deepEqual(files.filter((f) => paused(read(f))), []);
  // All that repeats does so only while it is told to; without the mark there is no animation, so the drawing has its own full strength.
  for (const f of files) for (const { on } of rates(read(f))) assert.match(on, /\[data-(move|work)="on"\]/, f);
  assert.ok(paused('.wl-x[data-held] { animation-play-state: paused; }'), 'planted');
});

test('every reading, and every style that begins to move, puts what repeats into the beat of the clock', async () => {
  const told = costView('cruise', 'rain'), TICK = 1000 / FRAMES, { page, end } = await openLine(told, { still: false });
  const rain = { playState: 'running', startTime: 0, effect: { getComputedTiming: () => ({ iterations: Infinity }) } }, doc = document as unknown as { getAnimations?: () => unknown[] };
  doc.getAnimations = () => [rain];
  const after = (what: () => void) => { rain.startTime = TICK * 7 + 9; act(what); return Math.abs(rain.startTime - TICK * 7) < 0.01; };
  try {
    assert.equal(after(() => page.update(later(told, 1))), true, 'a reading');
    for (const name of ['animationstart', 'transitionstart']) assert.equal(after(() => { page.find('.wl-line').dispatchEvent(new window.Event(name, { bubbles: true })); }), true, name);
    assert.equal(after(() => {}), false, 'planted: nothing happened');
  } finally { delete doc.getAnimations; }
  end();
});

test('D3.4 and D3.5: each step of the ladder is on the page, another flight goes back to all movement, and Movement: Less keeps the sky', async () => {
  const told = costView('cruise', 'rain'), root = document.documentElement, { page, end } = await openLine(told, { still: false });
  const weather = () => page.all('.wl-conditions').map((c) => !c.hasAttribute('data-move')), sky = () => page.find('.wl-sky-ground').getAttribute('data-sky'), step = () => act(() => { for (let t = 0; t <= 5; t++) ladder.took(LATE * 2, (screen.now += 1000)); });
  assert.deepEqual([root.getAttribute('data-wl-motion'), weather().includes(true), sky()], [null, false, null]);
  const seen: unknown[] = [];
  for (let i = 0; i < 6; i++) { step(); seen.push([root.getAttribute('data-wl-motion'), weather().every(Boolean), sky()]); }
  assert.deepEqual(seen, [[null, true, null], ['quiet', true, null], ['plain', true, null], ['plain', true, null], ['plain', true, null], ['plain', true, 'none']]);
  const next = later(told, 5);
  next.flight!.id = 'another-flight';
  act(() => page.update(next));
  assert.deepEqual([ladder.step(), root.getAttribute('data-wl-motion'), sky()], [0, null, null]);
  end();
  const less = await openLine(Object.assign(costView('cruise', 'rain'), { look: { panelOpacity: 100, showTips: true, reduceMotion: true } }), { still: false });
  assert.deepEqual([root.getAttribute('data-wl-motion'), less.page.all('.wl-conditions[data-move], .wl-wind-arrow[data-move]').length, less.page.find('.wl-sky-ground').getAttribute('data-sky')], ['still', 0, null]);
  // The pilot's own press goes back up.
  step();
  assert.equal(ladder.step(), 1);
  act(() => less.page.update(costView('cruise', 'rain')));
  assert.deepEqual([ladder.step(), root.getAttribute('data-wl-motion')], [0, null]);
  less.end();
});
