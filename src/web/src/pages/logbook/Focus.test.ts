// The focus in the page (H3): the words of every state, and the sheet that changes the goals.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, document, media, source, window, type Page } from '../../testing/dom.ts';
import { few, formViews, goal, newer, slower } from '../../testing/formViews.ts';
import { tick } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';
import type { Coaching, GoalView, Insights } from '../../state.ts';

after(close);
afterEach(() => { media.phone = false; window.history.replaceState(null, '', '/'); });
const { noteText } = await source('/src/score.ts') as typeof import('../../score.ts');
const open = (view: Insights, options = {}) => openLogbook({ told: load('vatsim-cruise'), insights: view, history: historyAt() }, 'Insights', options);
const focus = (page: Page) => page.all('[data-v="ins.focus"] p').map((p) => p.textContent);
const one = (id: string, n = 0) => document.querySelectorAll<HTMLButtonElement>(`[data-press="${id}"]`)[n];
const press = (id: string, n = 0) => act(() => one(id, n).click());
const sheet = () => document.querySelector('[data-v="ins.focus.form"]');
const pick = (id: string, text: string) => { press(id); act(() => [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.trim() === text)!.click()); };
const said = () => sheet()?.querySelector('.wl-sentence__words')?.textContent;
const withGoals = (goals: GoalView[], more: Partial<Coaching> = {}) => { const view = formViews.full(); view.coaching = { ...view.coaching, goals, ...more }; return view; };
const five = [true, true, true, true, true];
test('while older flights are worked out no goal is missing and none is counted', async () => {
  const cases = [[withGoals([], { waiting: 3 }), /No goal picked yet.*once your older flights are worked out/], [withGoals([goal('stable', [], { waits: true })], { waiting: 3 }), /Counted once your flights are worked out/]] as const;
  for (const [view, says] of cases) {
    const { page, end } = await open(view), text = page.text('[data-v="ins.focus"]');
    assert.match(text, says);
    assert.doesNotMatch(text, /missed 3 times|Not enough flights/);
    end();
  }
});

const REFUSED = { error: { code: 'coaching-changed', message: 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.' } };

test("risk 5: every state of the focus has today's words", async () => {
  const cases: [Insights, string[]][] = [
    [few(19), ['No goal yet', 'Goals after 10 flights on one type, or 20 in all', 'wayPoint needs to know your own range before it suggests one. Nothing to set up.']],
    [withGoals([]), ["wayPoint can't pick a goal yet", 'In the flights wayPoint looked at, it found no goal missed 3 times. You can still choose one with Change.']],
    [withGoals([goal('stable', five)]), ['Stable by 1,000 ft', '5 of your last 5']],
    [withGoals([goal('rate', [true, false], { from: 150, to: 250 }), goal('pushback', [false, false, false])]), ['Landing rate 150 to 250 ft/min', '1 of your last 2', 'Off blocks within 45 min of Dispatch', 'Not yet in your last 3']],
    [withGoals([goal('descent', [], { unjudged: 4 })]), ['Top of descent within 2 min of plan', 'Not known yet', "4 flights can't be judged and are not counted."]],
    [withGoals([goal('stable', [true, false], { chosen: false, type: 'XTWN' })]), ['Stable by 1,000 ft', '1 of your last 2 on the XTWN']],
    [withGoals([goal('stable', [false], { chosen: false, type: 'XTWN' })]), ['Stable by 1,000 ft', 'Not yet in your last 1 on the XTWN']],
    [withGoals([goal('touchdown', [], {})]), ['Soft or good touchdown', 'Not enough flights yet']],
    [withGoals([goal('touchdown', five, { unjudged: 1 })]), ['Soft or good touchdown', '5 of your last 5', "1 flight can't be judged and is not counted."]],
  ];
  for (const [view, words] of cases) {
    const { page, end } = await open(view);
    assert.deepEqual(focus(page), words);
    assert.equal(page.all('[data-press="ins.focus.change"]').length, view.coaching.open ? 1 : 0);
    end();
  }
  for (const [point, before, words] of [[3400, 0, 'Your last touchdown was about 3,400 ft past the threshold.'], [-100, 1, 'Your last touchdown was about 100 ft before the threshold.'], [0, 1, 'Your last touchdown was just before the threshold.'], [0, 0, 'Your last touchdown was just past the threshold.']] as const) {
    const { page, end } = await open(withGoals([goal('touchdown', five, { try: { kind: 'place', topic: 'touchdownPlace', values: { point, before }, history: null, count: null, ofLast: null } })]));
    assert.deepEqual(focus(page), ['Soft or good touchdown', '5 of your last 5', words]);
    end();
  }
  const { page, end } = await open(withGoals([goal('stable', five, { try: slower })]));
  assert.equal(focus(page).length, 3);
  assert.equal(focus(page)[2], noteText(slower!).line);
  end();
});

test('H3.4: Save sends the goals with the version that was shown, and they stand when the core has said so', async () => {
  const { page, sent, end } = await open(formViews.full());
  press('ins.focus.change');
  assert.deepEqual([...sheet()!.querySelectorAll('.wl-select-box__value')].map((v) => v.textContent), ['Stable by 1,000 ft', 'No second goal']);
  pick('ins.goals.first', 'Soft or good touchdown');
  pick('ins.goals.second', 'Landing rate in a band');
  pick('ins.goals.band', '150 to 250 ft/min');
  press('ins.goals.save');
  assert.equal(sent.length, 1);
  assert.equal(sent[0].url, '/api/insights/goals');
  assert.deepEqual(sent[0].body, { goals: [{ id: 'touchdown', from: null, to: null }, { id: 'rate', from: 150, to: 250 }], version: 'v1' });
  assert.deepEqual(focus(page), ['Stable by 1,000 ft', '5 of your last 5'], 'nothing stands before the answer');
  assert.ok(one('ins.goals.save').disabled && one('ins.goals.save', 1).disabled && one('ins.goals.cancel').disabled);
  act(() => { document.querySelector<HTMLElement>('.wl-scrim')!.click(); });
  assert.ok(sheet(), 'it stays until the core has answered');
  await sent[0].answer({ ...formViews.full().coaching, version: 'v2', goals: [goal('touchdown', five), goal('rate', [false], { from: 150, to: 250 })] });
  assert.equal(sheet(), null);
  assert.deepEqual(focus(page), ['Soft or good touchdown', '5 of your last 5', 'Landing rate 150 to 250 ft/min', 'Not yet in your last 1']);
  assert.equal(document.activeElement, one('ins.focus.change'));
  end();
});

test("wayPoint's pick sends no goal, Cancel and Escape send nothing, and the first goal is never the second as well", async () => {
  const { sent, end } = await open(withGoals([goal('stable', five), goal('pushback', five)]));
  press('ins.focus.change');
  pick('ins.goals.first', 'Off blocks within 45 min of Dispatch');
  assert.equal(sheet()!.querySelectorAll('.wl-select-box__value')[1].textContent, 'No second goal');
  press('ins.goals.second');
  assert.equal([...document.querySelectorAll('[role="option"]')].some((o) => o.textContent!.startsWith('Pushback')), false);
  act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  assert.ok(sheet());
  press('ins.goals.cancel');
  assert.deepEqual([sheet(), sent.length], [null, 0]);
  press('ins.focus.change');
  assert.equal(sheet()!.querySelector('.wl-select-box__value')!.textContent, 'Stable by 1,000 ft', 'what was not saved is gone');
  press('ins.goals.save', 1);
  assert.deepEqual(sent[0].body, { goals: [], version: 'v1' });
  end();
});

test('risk 1: a stale version is refused, the sheet shows the newer goals and keeps what was chosen, and only then the newer version goes out', async () => {
  const first = formViews.full();
  let reads = 0;
  const { page, sent, end } = await open(first, { insights: async () => structuredClone(reads++ ? { ...first, coaching: newer(first) } : first) });
  press('ins.focus.change');
  pick('ins.goals.first', 'Soft or good touchdown');
  press('ins.goals.save');
  await sent[0].answer(REFUSED, 409);
  await settle();
  assert.equal(reads, 2);
  assert.equal(said(), `${REFUSED.error.message} Now set: Top of descent within 2 min of plan and Off blocks within 45 min of Dispatch.`);
  assert.equal(sheet()!.querySelector('.wl-select-box__value')!.textContent, 'Soft or good touchdown');
  assert.equal(focus(page)[0], 'Top of descent within 2 min of plan');
  press('ins.goals.save');
  assert.equal((sent[1].body as { version: string }).version, 'v2');
  end();
});

test('risk 1: a change of the draft before the newer goals are read hides neither the refusal nor what is set now', async () => {
  const first = formViews.full(), read = Promise.withResolvers<Insights>();
  let reads = 0;
  const { sent, end } = await open(first, { insights: () => (reads++ ? read.promise : Promise.resolve(structuredClone(first))) });
  press('ins.focus.change');
  pick('ins.goals.first', 'Soft or good touchdown');
  press('ins.goals.save');
  await sent[0].answer(REFUSED, 409);
  pick('ins.goals.second', 'Stable by 1,000 ft');
  assert.equal(said(), REFUSED.error.message);
  await act(async () => { read.resolve({ ...first, coaching: newer(first) }); await read.promise; });
  await settle();
  const now = `${REFUSED.error.message} Now set: Top of descent within 2 min of plan and Off blocks within 45 min of Dispatch.`;
  assert.equal(said(), now);
  pick('ins.goals.second', 'No second goal');
  assert.equal(said(), now, 'it stays until the next Save');
  press('ins.goals.save');
  assert.equal(said(), undefined);
  assert.equal((sent[1].body as { version: string }).version, 'v2');
  end();
});

test('risk 1: goals that arrive while the sheet is open do not make its draft current', async () => {
  const first = formViews.full(), told = load('vatsim-cruise'), next = structuredClone(told);
  let reads = 0;
  const { page, sent, end } = await open(first, { insights: async () => structuredClone(reads++ ? { ...first, coaching: newer(first) } : first) });
  press('ins.focus.change');
  next.recent = [{ ...(next.recent?.[0] ?? {}), id: 'another' } as NonNullable<typeof next.recent>[number]];
  act(() => page.update(next));
  await settle();
  assert.equal(focus(page)[0], 'Top of descent within 2 min of plan');
  press('ins.goals.save');
  assert.equal((sent[0].body as { version: string }).version, 'v1');
  end();
});

test('risk 2: the band is one of those the core takes, and each goes out as it was chosen', async () => {
  const view = withGoals([goal('rate', five, { from: 100, to: 250 })]), { bands } = view.coaching;
  assert.equal(bands.length, 4);
  for (const { from, to } of bands) {
    const { sent, end } = await open(view);
    press('ins.focus.change');
    assert.equal(document.querySelectorAll('[data-v="ins.focus.form"] input').length, 0, 'nothing is typed');
    press('ins.goals.band');
    assert.deepEqual([...document.querySelectorAll('[role="option"] .wl-select-box__text')].map((o) => o.textContent), bands.map((b) => `${b.from} to ${b.to} ft/min`));
    act(() => [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.trim() === `${from} to ${to} ft/min`)!.click());
    press('ins.goals.save');
    assert.deepEqual((sent[0].body as { goals: unknown }).goals, [{ id: 'rate', from, to }]);
    end();
  }
});

test('risk 2: the band that is set stands in the list, and Save without a change sends it as it is', async () => {
  for (const { from, to } of withGoals([]).coaching.bands) {
    const { sent, end } = await open(withGoals([goal('rate', five, { from, to })]));
    press('ins.focus.change');
    assert.ok(one('ins.goals.band').textContent!.includes(`${from} to ${to} ft/min`));
    press('ins.goals.save');
    assert.deepEqual((sent[0].body as { goals: unknown }).goals, [{ id: 'rate', from, to }]);
    end();
  }
});

test("risk 2: the core's refusal is shown as given, and what was chosen stays", async () => {
  const { page, sent, end } = await open(withGoals([goal('rate', five, { from: 100, to: 250 })]));
  press('ins.focus.change');
  pick('ins.goals.band', '100 to 300 ft/min');
  press('ins.goals.save');
  await sent[0].answer({ error: { code: 'bad-goal', message: 'Pick one or two goals from the list. Nothing was changed.' } }, 400);
  assert.equal(said(), 'Pick one or two goals from the list. Nothing was changed.');
  assert.equal(one('ins.goals.band').querySelector('.wl-select-box__value')!.textContent, '100 to 300 ft/min');
  assert.equal(focus(page)[0], 'Landing rate 100 to 250 ft/min');
  assert.equal(one('ins.goals.save').disabled, false);
  end();
});

test('a lost connection keeps the sheet and what was chosen, says why, and Save comes back with it', async () => {
  const told = load('vatsim-cruise'), { page, sent, end } = await open(withGoals([goal('rate', five, { from: 100, to: 250 })]));
  press('ins.focus.change');
  pick('ins.goals.band', '100 to 300 ft/min');
  act(() => page.update(told, true));
  await tick();
  assert.equal(said(), "wayPoint isn't answering. Nothing was changed.");
  assert.equal(one('ins.goals.save').disabled, true);
  act(() => page.update(told, false));
  await tick();
  assert.equal(said(), undefined);
  assert.equal(one('ins.goals.band').querySelector('.wl-select-box__value')!.textContent, '100 to 300 ft/min');
  const was = globalThis.fetch;
  Object.assign(globalThis, { fetch: () => Promise.reject(new TypeError('gone')) });
  press('ins.goals.save');
  await tick();
  assert.match(said()!, /^wayPoint isn't answering/);
  assert.equal(one('ins.goals.band').querySelector('.wl-select-box__value')!.textContent, '100 to 300 ft/min');
  Object.assign(globalThis, { fetch: was });
  press('ins.goals.save');
  assert.equal(sent.length, 1);
  end();
});

test('H3.6: on a phone the goal is changed in a sheet from the lower edge', async () => {
  media.phone = true;
  const { sent, end } = await open(formViews.full(), { lock: { here: 'device' } });
  press('ins.focus.change');
  assert.ok(document.querySelector('.wl-bottom-sheet [data-v="ins.focus.form"]'));
  pick('ins.goals.first', 'Off blocks within 45 min of Dispatch');
  press('ins.goals.save');
  assert.deepEqual(sent[0].body, { goals: [{ id: 'pushback', from: null, to: null }], version: 'v1' });
  end();
});

test('risk 4: no row of the form and no count has the tone of a caution or a fault', async () => {
  const { page, end } = await open(formViews['less good']());
  const words = page.all('[data-v="ins.form"] .wl-form-tape__word');
  assert.equal(words.length, 5);
  assert.ok(words.every((w) => w.getAttribute('data-quiet') === 'true'));
  assert.equal(page.all('[data-v="ins.form"] [data-tone="caution"], [data-v="ins.form"] [data-tone="failed"], [data-v="ins.focus"] [data-tone]').length, 0);
  assert.equal(page.all('[data-v="ins.form"] .wl-form-tape__tape').length, 5);
  assert.equal(page.all('[data-v="ins.next"] .wl-progress').length, 2);
  end();
});
