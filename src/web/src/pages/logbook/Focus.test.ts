// For the next flight on Insights, and the page that sets the goals.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, document, media, source, window, type Page } from '../../testing/dom.ts';
import { answer, pageFor, withOne } from '../../testing/answerViews.ts';
import { FEW_SINCE, focusViews, GOES, newer, SINCE } from '../../testing/focusViews.ts';
import { flightCalls, flightViews } from '../../testing/flightViews.ts';
import { formViews } from '../../testing/formViews.ts';
import { coached, counted, measured, named, since } from '../../testing/goals.ts';
import { latest } from '../../testing/homeViews.ts';
import { tick } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';
import type { Coaching, GoalView, Insights } from '../../state.ts';

after(close);
afterEach(() => { media.phone = false; window.history.replaceState(null, '', '/'); });
const { focusSay } = await source('/src/stage/insights/focus.ts') as typeof import('../../stage/insights/focus.ts');
const open = (view: Insights, options = {}) => openLogbook({ told: load('vatsim-cruise'), insights: view, history: historyAt() }, 'Insights', options);
const words = (page: Page) => page.all('[data-v="ins.focus"] :is(h3, p)').map((p) => p.textContent);
const one = (id: string, n = 0) => document.querySelectorAll<HTMLButtonElement>(`[data-press="${id}"]`)[n];
const press = (id: string, n = 0) => act(() => one(id, n).click());
const sheet = () => document.querySelector('[data-v="ins.focus.form"]');
const wait = async (there: () => boolean) => { for (const by = Date.now() + 20_000; Date.now() < by && !there();) await settle(); await settle(); };
const toGoals = async () => { one('ins.focus.change').focus(); press('ins.focus.change'); await wait(() => !!sheet()); };
const back = () => wait(() => !sheet() && !!one('ins.focus.change'));
const first = (id: string) => act(() => document.querySelector<HTMLElement>(`[data-press="ins.goals.first"][value="${id}"]`)!.click());
const pick = (id: string, text: string) => { press(id); act(() => [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.trim() === text)!.click()); };
const chosen = () => document.querySelector('[data-press="ins.goals.first"][aria-checked="true"]')!.getAttribute('value');
const boxes = () => [...sheet()!.querySelectorAll('.wl-select-box__value')].map((v) => v.textContent);
const said = () => document.querySelector('[data-v="ins.focus.form"] .wl-sentence__words')?.textContent;
const REFUSED = { error: { code: 'coaching-changed', message: 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.' } };
const withGoals = (choices: Parameters<typeof counted>[1][], more: Partial<Coaching> = {}) => { const view = measured(latest(), true); return coached(view, choices.map((c) => counted(view, c)), more); };
const drawnTwice = (view: Insights) => { let reads = 0; return { reads: () => reads, insights: async () => structuredClone(reads++ ? { ...view, coaching: newer(view) } : view) }; };

test('every state has its words: what is named, what is a goal, and why there is none', async () => {
  const cases: [Insights, string[], change: boolean][] = [
    [focusViews.named(), ["Start down on the plan's point", 'Missed on 12 of 20 flights on the XTWN, 8 of them late. The aim is 2 min around it.'], true],
    [focusViews.goal(), ["Start down on the plan's point", `Missed on 12 of 20 flights, 8 of them late. ${GOES}`, SINCE], true],
    [focusViews['two goals'](), ['Stable at 1,000 ft', 'Missed on 8 of 20 flights. The aim is all parts inside the gate.', FEW_SINCE, 'Dispatch to off blocks', 'Missed on 6 of 20 flights. The aim is 45 min or less.'], true],
    [focusViews['not judged'](), ["Start down on the plan's point", 'Not known yet. The aim is 2 min around it.', "20 flights can't be judged and are not counted."], true],
    [focusViews['being counted'](), ['Past the threshold', 'Counted once your flights are worked out: 12 flights to go.', 'The aim is 2,500 ft or less.'], true],
    [focusViews.waiting(), ['wayPoint names one thing once your older flights are worked out: 12 flights to go. You can already choose one with Change.'], true],
    [focusViews['nothing missed'](), ["wayPoint can't name one yet: in your last flights it found nothing missed 3 times. You can still choose one with Change."], true],
    [focusViews['too few'](), ['wayPoint names one thing after 10 flights on one type, or 20 in all. 7 so far.'], false],
    [{ ...focusViews['too few'](), flights: 12, unreadable: 1 }, ['wayPoint names one thing after 10 flights on one type, or 20 in all. 7 on one type and 13 in all so far.'], false],
  ];
  for (const [view, says, change] of cases) {
    const { page, end } = await open(view);
    assert.deepEqual(words(page), says);
    assert.equal(page.all('[data-press="ins.focus.change"]').length, change ? 1 : 0);
    end();
  }
});

test('a goal of the touchdown says the place on the runway too, and one flight has its own words', () => {
  const say = (more: Partial<GoalView>, id: 'touchdown' | 'descent' = 'touchdown') => { const view = measured(latest()); return focusSay(coached(view, [{ ...counted(view, { id }), ...more }])).goals[0]; };
  for (const [point, before, text] of [[3400, 0, 'Your last touchdown was about 3,400 ft past the threshold.'], [-100, 1, 'Your last touchdown was about 100 ft before the threshold.'], [0, 1, 'Your last touchdown was just before the threshold.'], [0, 0, 'Your last touchdown was just past the threshold.']] as const) {
    assert.ok(say({ try: { kind: 'place', topic: 'touchdownPlace', values: { point, before }, history: null, count: null, ofLast: null } }).lines.includes(text));
  }
  const last = (met: boolean) => say({ flights: [{ id: 'f0', met }], misses: { missed: met ? 0 : 1, judged: 1, unjudged: 0 } }, 'descent');
  assert.equal(last(false).lines[0], 'Missed on 1 of 1 flight, late. The aim is 2 min around it.');
  assert.equal(last(true).lines[0], 'Missed on none of 1 flight. The aim is 2 min around it.');
  assert.equal(last(true).drawing!.kind, 'alone');
});

test('the points stand at their values in the aim that is drawn, a press names a flight, and a second one opens its page, from which Back leads to that point', async () => {
  const { page, end } = await open(focusViews.named(), flightCalls(flightViews.last())), svg = page.find('[data-v="ins.focus.points"] svg.wl-chart'), dots = [...svg.querySelectorAll('.wl-chart__dot')], y = (n: number) => Number(dots[n].getAttribute('cy'));
  const [plan, five] = ['plan', '+5'].map((text) => Number([...svg.querySelectorAll('text')].find((t) => t.textContent === text)!.getAttribute('y')) - 5), minute = (plan - five) / 5, band = svg.querySelector('.wl-chart__band')!;
  assert.equal(dots.length, 20);
  // Minutes from the plan's point, the oldest first.
  [5, -1, -4, 5, 7, -1, -4, 4, 1, -1, 3, 2, 5, 1, -4, 3, -4, 0, 1, 6].forEach((v, i) => assert.ok(Math.abs(y(i) - (plan - v * minute)) < 0.01, `flight ${i}`));
  assert.ok(Math.abs(Number(band.getAttribute('y')) - (plan - 2 * minute)) < 0.01 && Math.abs(Number(band.getAttribute('height')) - 4 * minute) < 0.01);
  assert.deepEqual(dots.map((d) => d.getAttribute('data-sign') === 'out'), Array.from({ length: 20 }, (_, i) => [0, 3, 4, 9, 11, 12, 15, 19].includes(i)));
  const slider = page.find('[data-press="ins.focus.pick"]'), says = () => page.text('[data-v="ins.focus.points"] [role="status"]');
  assert.equal(says(), '10 Jan: 6 min late, not stable at 1,000 ft.');
  slider.focus();
  act(() => { slider.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true })); });
  assert.match(says(), /: 1 min late, stable at 1,000 ft\.$/);
  page.find('main').scrollTop = 420;
  act(() => { slider.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); });
  await wait(() => page.all('[data-press="fl.back"]').length === 1);
  page.click(page.find('[data-press="fl.back"]'));
  await wait(() => page.all('[data-press="ins.focus.pick"]').length === 1 && page.find('main').scrollTop === 420);
  assert.ok(document.activeElement === page.find('[data-press="ins.focus.pick"]'));
  assert.match(says(), /: 1 min late, stable at 1,000 ft\.$/);
  end();
});

test('a value just over the aim says so, and one whose gate was not recorded has a sign of its own', () => {
  const view = measured(latest(), true), at = view.measures.indexOf('descent');
  view.logbook[0].measures[at] = 2;
  view.logbook[1].stable1000 = null;
  const goalOf = counted(view, { id: 'descent' }), last = goalOf.flights.at(-1)!;
  last.met = false;
  const drawing = focusSay(coached(view, [goalOf])).goals[0].drawing!;
  assert.ok(drawing.kind === 'dots');
  assert.match(drawing.points.at(-1)!.said, /: just over 2 min late,/);
  assert.equal(drawing.points.at(-2)!.sign, 'before');
  assert.match(drawing.points.at(-2)!.said, /the gate at 1,000 ft not recorded\.$/);
  // A landing under 1 G is met, and lies in the aim.
  view.logbook[0].measures[view.measures.indexOf('touchdown')] = 0.96;
  const soft = focusSay(coached(view, [counted(view, { id: 'touchdown' })])).goals[0].drawing!;
  assert.ok(soft.kind === 'dots' && soft.points.at(-1)!.inBand);
  assert.deepEqual(soft.chart.band, { from: 0.96, to: 1.5 });
});

test('what goes with a miss is the core\'s sentence alone, with the goals it speaks of, and no word of a cause', () => {
  const view = focusViews.goal(), with_ = (id: 'stable' | 'descent' | 'touchdown') => focusSay(coached(view, [named(view, id)])).goals[0].lines.join(' ');
  assert.ok(with_('stable').includes(GOES) && with_('descent').includes(GOES) && !with_('touchdown').includes('All others'));
  // With two types every count of misses says that it is over all of them, the core's sentence on it stands once, and the link under one goal.
  const ALL = 'Counted over all your types.', PART = 'Counted over 2 of your 3 types.', times = (text: string, part: string) => text.split(part).length - 1, mixed = `Missed on 2 of 3 flights since you picked it. ${ALL} Too few to call it a change.`;
  for (const over of [ALL, PART, null]) for (const inSince of [false, true]) for (const ids of [['descent'], ['stable'], ['descent', 'stable'], ['stable', 'descent'], ['touchdown', 'descent'], ['stable', 'pushback'], ['touchdown', 'pushback']] as const) {
    const two = focusViews.goal(), linked = !!over && ids.some((id) => id === 'descent' || id === 'stable'), name = `${over}, ${inSince}, ${ids}`;
    two.types = [two.types[0], { ...two.types[0], key: 'XJET' }];
    two.answers = { ...two.answers, goesWith: over ? { ...two.answers.goesWith!, words: GOES.replace(PART, over) } : null };
    const said = focusSay(coached(two, ids.map((id) => counted(two, { id }, inSince ? { since: since([2, 3], [6, 17], mixed) } : {})))).goals.flatMap((g) => g.lines).join('\n');
    assert.equal(times(said, 'All others:'), linked ? 1 : 0, name);
    assert.equal(times(said, ALL), inSince || (linked && over === ALL) ? 1 : 0, name);
    assert.equal(times(said, ' flights over all your types'), ids.length, name);
    assert.equal(times(said, PART), linked && over === PART ? 1 : 0, name);
    assert.doesNotMatch(said, / {2}|undefined/, name);
  }
  for (const make of Object.values(focusViews)) assert.doesNotMatch(JSON.stringify(focusSay(make())), /because|leads to|due to|better|worse|fewer/i);
});

test('each goal has the way to the page of its question, and none while that has no answer', async () => {
  for (const [id, q] of [['descent', 'descent'], ['stable', 'stable'], ['touchdown', 'landing'], ['rate', 'landing'], ['threshold', 'runway'], ['centreline', 'runway'], ['pushback', 'evening']] as const) {
    const view = withGoals([{ id, ...(id === 'rate' && { from: 100, to: 300 }) }]), { page, end } = await open(view, { answerPage: pageFor(view) }), asks = page.text('[data-press="ins.focus.question"]');
    press('ins.focus.question');
    await wait(() => !!document.querySelector(q === 'stable' ? '#approach' : '#answer'));
    assert.ok(window.location.search.endsWith(`tab=Insights&q=${q}`), id);
    assert.ok(q === 'stable' ? document.querySelector('#approach') : page.text('#answer-question') === asks, id);
    end();
    window.history.replaceState(null, '', '/');
    const without = await open(withOne(view, answer(q, { state: 'waiting', need: 8 })));
    assert.equal(without.page.all('[data-press="ins.focus.question"]').length, 0, id);
    without.end();
  }
});

test('"Make it my goal" saves the named one, the answer shows at once, and the rest is read again without the press waiting for it', async () => {
  const view = focusViews.named(), later = Promise.withResolvers<Insights>();
  let reads = 0;
  const { page, sent, end } = await open(view, { insights: () => (reads++ ? later.promise : Promise.resolve(structuredClone(view))) });
  one('ins.goals.save').focus();
  press('ins.goals.save');
  assert.deepEqual(sent[0].body, { goals: [{ id: 'descent', from: null, to: null }], version: 'v1' });
  assert.ok(one('ins.goals.save').disabled);
  // A browser takes the focus from a press that goes away.
  await sent[0].answer({ ...view.coaching, version: 'v2', goals: [counted(view, { id: 'descent' })] });
  await settle();
  assert.equal(page.all('[data-press="ins.goals.save"]').length, 0);
  assert.equal(reads, 2, 'what the next flight says holds the goals too');
  assert.ok(document.activeElement === one('ins.focus.change'));
  end();
});

test('risk 2: another device was quicker: nothing is saved from Insights, and the goals stand as they are now', async () => {
  const view = focusViews.named(), twice = drawnTwice(view), { page, sent, end } = await open(view, { insights: twice.insights });
  press('ins.goals.save');
  await sent[0].answer(REFUSED, 409);
  await settle();
  assert.equal(page.text('[data-v="ins.focus"] .wl-sentence__words'), REFUSED.error.message);
  assert.deepEqual(page.all('[data-v="ins.focus"] h3').map((h) => h.textContent), ["Start down on the plan's point", 'Dispatch to off blocks']);
  assert.deepEqual([sent.length, twice.reads()], [1, 2]);
  end();
});

test('the page of the goals lists the seven with their aim and how often each was missed, and none is a choice', async () => {
  const { page, end } = await open(focusViews.touchdown());
  await toGoals();
  assert.ok(document.activeElement === document.querySelector('#goal'));
  const rows = page.all('[data-press="ins.goals.first"]').map((r) => [...r.querySelectorAll('b, b + span, .wl-page-insights-focus__missed')].map((e) => e.textContent).filter(Boolean));
  assert.deepEqual(rows, [
    ["Start down on the plan's point", '2 min around it', 'missed 12 of 20'], ['Stable at 1,000 ft', 'all parts inside the gate', 'missed 8 of 20'], ['Touchdown', '1.5 G or less', "missed 2 of 182 can't be judged"], ['Landing rate', '150 to 250 ft/min', "missed 7 of 191 can't be judged"],
    ['Past the threshold', '2,500 ft or less', 'missed 2 of 20'], ['Off the centreline', '20 ft or less', 'missed 5 of 20'], ['Dispatch to off blocks', '45 min or less', 'missed 6 of 20'], ['No goal', 'wayPoint goes on naming one thing'],
  ]);
  assert.deepEqual([chosen(), ...boxes()], ['touchdown', 'Landing rate', '150 to 250 ft/min']);
  // An arrow goes to the next one and takes it.
  const at = document.querySelector<HTMLElement>('[role="radio"][aria-checked="true"]')!;
  at.focus();
  act(() => { at.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowUp', bubbles: true })); });
  assert.equal(chosen(), 'stable');
  first('none');
  assert.deepEqual(boxes(), [], 'without a first goal there is no second');
  end();
});

test('a goal whose flights are still worked out says how many are to go, and one that was never judged is not known', async () => {
  const view = focusViews['being counted'](), { missed } = view.coaching;
  missed.find((m) => m.id === 'threshold')!.misses = null;
  missed.find((m) => m.id === 'centreline')!.misses = { missed: 0, judged: 0, unjudged: 20 };
  missed.find((m) => m.id === 'stable')!.misses = { missed: 8, judged: 18, unjudged: 2 };
  const { page, end } = await open(view);
  await toGoals();
  const of = (id: string) => page.text(`[data-press="ins.goals.first"][value="${id}"]`);
  assert.match(of('threshold'), /12 flights to go$/);
  assert.match(of('centreline'), /not known yet$/);
  assert.match(of('stable'), /missed 8 of 18 ?2 can't be judged$/);
  end();
});

test('Save sends the goals with the version that was shown, and the page goes back when the core has said so', async () => {
  const view = withGoals([{ id: 'stable' }]), saved = { ...view.coaching, version: 'v2', goals: [counted(view, { id: 'touchdown' }), counted(view, { id: 'rate', from: 150, to: 250 })] };
  let reads = 0;
  const { page, sent, end } = await open(view, { insights: async () => structuredClone(reads++ ? { ...view, coaching: saved } : view) });
  await toGoals();
  assert.deepEqual([chosen(), ...boxes()], ['stable', 'No second goal']);
  first('touchdown');
  pick('ins.goals.second', 'Landing rate');
  pick('ins.goals.band', '150 to 250 ft/min');
  press('ins.goals.save');
  assert.equal(sent.length, 1);
  assert.equal(sent[0].url, '/api/insights/goals');
  assert.deepEqual(sent[0].body, { goals: [{ id: 'touchdown', from: null, to: null }, { id: 'rate', from: 150, to: 250 }], version: 'v1' });
  assert.ok(sheet() && ['ins.goals.save', 'ins.goals.cancel', 'ins.goals.back'].every((id) => one(id).disabled) && one('ins.goals.save', 1).disabled, 'it stays until the core has answered');
  await sent[0].answer(saved);
  await back();
  assert.deepEqual(page.all('[data-v="ins.focus"] h3').map((h) => h.textContent), ['Touchdown', 'Landing rate']);
  assert.ok(document.activeElement === one('ins.focus.change'));
  end();
});

test("wayPoint's pick and no goal send none, Cancel sends nothing, and the first goal is never the second as well", async () => {
  const { sent, end } = await open(withGoals([{ id: 'stable' }, { id: 'pushback' }]));
  await toGoals();
  first('pushback');
  assert.deepEqual(boxes(), ['No second goal']);
  press('ins.goals.second');
  assert.equal([...document.querySelectorAll('[role="option"]')].some((o) => o.textContent!.startsWith('Dispatch')), false);
  act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  press('ins.goals.cancel');
  await back();
  assert.equal(sent.length, 0);
  await toGoals();
  assert.equal(chosen(), 'stable', 'what was not saved is gone');
  first('none');
  press('ins.goals.save');
  assert.deepEqual(sent[0].body, { goals: [], version: 'v1' });
  const spins = () => [0, 1].map((n) => one('ins.goals.save', n).getAttribute('aria-busy') === 'true');
  assert.deepEqual(spins(), [true, false], 'the press that was pressed');
  await sent[0].answer({ error: { code: 'busy', message: 'Not now.' } }, 409);
  press('ins.goals.save', 1);
  assert.deepEqual(sent[1].body, { goals: [], version: 'v1' });
  assert.deepEqual(spins(), [false, true]);
  end();
});

test('risk 2: a stale version is refused, the page shows the newer goals and keeps what was chosen, and only then the newer version goes out', async () => {
  const view = withGoals([{ id: 'stable' }]), read = Promise.withResolvers<Insights>();
  let reads = 0;
  const { sent, end } = await open(view, { insights: () => (reads++ ? read.promise : Promise.resolve(structuredClone(view))) });
  await toGoals();
  first('touchdown');
  press('ins.goals.save');
  await sent[0].answer(REFUSED, 409);
  pick('ins.goals.second', 'Stable at 1,000 ft');
  assert.equal(said(), REFUSED.error.message, 'a change of the draft does not hide the refusal');
  await act(async () => { read.resolve({ ...view, coaching: newer(view) }); await read.promise; });
  await settle();
  const now = `${REFUSED.error.message} Now set: Start down on the plan's point and Dispatch to off blocks.`;
  assert.equal(said(), now);
  assert.equal(chosen(), 'touchdown');
  pick('ins.goals.second', 'No second goal');
  assert.equal(said(), now, 'it stays until the next Save');
  press('ins.goals.save');
  assert.equal(said(), undefined);
  assert.equal((sent[1].body as { version: string }).version, 'v2');
  end();
});

test('risk 2: goals that arrive while the page is open do not make its draft current', async () => {
  const view = withGoals([{ id: 'stable' }]), told = load('vatsim-cruise'), next = structuredClone(told), { page, sent, end } = await open(view, { insights: drawnTwice(view).insights });
  await toGoals();
  next.recent = [{ ...(next.recent?.[0] ?? {}), id: 'another' } as NonNullable<typeof next.recent>[number]];
  act(() => page.update(next));
  await settle();
  press('ins.goals.save');
  assert.equal((sent[0].body as { version: string }).version, 'v1');
  end();
});

test("risk 1: the pilot's own band stays when another goal is saved, and goes out as one of those the core takes", async () => {
  const { bands } = withGoals([]).coaching;
  assert.equal(bands.length, 4);
  for (const { from, to } of bands) {
    // With the rate as a goal: another first goal is saved beside it.
    const kept = await open(withGoals([{ id: 'stable' }, { id: 'rate', from, to }]));
    await toGoals();
    assert.equal(document.querySelectorAll('[data-v="ins.focus.form"] input').length, 0, 'nothing is typed');
    first('descent');
    press('ins.goals.save');
    assert.deepEqual((kept.sent[0].body as { goals: unknown }).goals, [{ id: 'descent', from: null, to: null }, { id: 'rate', from, to }]);
    kept.end();
    // Without it: the band the landings are held against is the one that is offered, not the first of the list.
    const view = withGoals([{ id: 'stable' }]);
    Object.assign(view.coaching.missed.find((m) => m.id === 'rate')!, { from, to });
    const added = await open(view);
    await toGoals();
    first('rate');
    assert.deepEqual(boxes(), ['No second goal', `${from} to ${to} ft/min`]);
    press('ins.goals.save');
    assert.deepEqual((added.sent[0].body as { goals: unknown }).goals, [{ id: 'rate', from, to }]);
    added.end();
  }
});

test('a refusal of the core and a lost connection are said, and what was chosen stays', async () => {
  const told = load('vatsim-cruise'), { page, sent, end } = await open(withGoals([{ id: 'rate', from: 100, to: 250 }]));
  await toGoals();
  pick('ins.goals.band', '100 to 300 ft/min');
  press('ins.goals.save');
  await sent[0].answer({ error: { code: 'bad-goal', message: 'Pick one or two goals from the list. Nothing was changed.' } }, 400);
  assert.equal(said(), 'Pick one or two goals from the list. Nothing was changed.');
  assert.deepEqual([one('ins.goals.save').disabled, boxes().at(-1)], [false, '100 to 300 ft/min']);
  act(() => page.update(told, true));
  await tick();
  assert.equal(one('ins.goals.save').disabled, true);
  act(() => page.update(told, false));
  await tick();
  const was = globalThis.fetch;
  Object.assign(globalThis, { fetch: () => Promise.reject(new TypeError('gone')) });
  press('ins.goals.save');
  await tick();
  assert.match(said()!, /^wayPoint isn't answering/);
  assert.equal(boxes().at(-1), '100 to 300 ft/min');
  Object.assign(globalThis, { fetch: was });
  press('ins.goals.save');
  assert.equal(sent.length, 2);
  end();
});

test('no row of the form and no count has the tone of a caution or a fault', async () => {
  const { page, end } = await open(formViews['less good']()), rows = page.all('[data-v="ins.form"] .wl-form-tape__word');
  assert.equal(rows.length, 3);
  assert.ok(rows.every((w) => w.getAttribute('data-quiet') === 'true'));
  assert.equal(page.all('[data-v="ins.form"] [data-tone="caution"], [data-v="ins.form"] [data-tone="failed"], [data-v^="ins.focus"] [data-tone]').length, 0);
  assert.equal(page.all('[data-v="ins.form"] .wl-form-tape__tape').length, 3);
  end();
});
