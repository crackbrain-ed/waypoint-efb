// The focus in the page (H3): the words of every state, and the sheet that changes the goals.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, document, media, source, window, type Page } from '../../testing/dom.ts';
import { type } from '../../testing/flows.ts';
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
const errors = () => [...sheet()!.querySelectorAll('.wl-text-field__error')].map((e) => e.textContent).join('');
const withGoals = (goals: GoalView[], more: Partial<Coaching> = {}) => { const view = formViews.full(); view.coaching = { ...view.coaching, goals, ...more }; return view; };
const five = [true, true, true, true, true];
const REFUSED = { error: { code: 'coaching-changed', message: 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.' } };

test("risk 5: every state of the focus has today's words", async () => {
  const cases: [Insights, string[]][] = [
    [few(19), ['No goal yet', 'Goals after 20 flights', 'wayPoint needs to know your own range before it suggests one. Nothing to set up.']],
    [withGoals([]), ["wayPoint can't pick a goal yet", 'Too few of your flights can be judged for any of them. You can still choose one with Change.']],
    [withGoals([goal('stable', five)]), ['Stable by 1,000 ft', '5 of your last 5']],
    [withGoals([goal('rate', [true, false], { from: 150, to: 250 }), goal('pushback', [false, false, false])]), ['Landing rate 150 to 250 ft/min', '1 of your last 2', 'Pushback within 45 min of Start', 'Not yet in your last 3']],
    [withGoals([goal('descent', [], { unjudged: 4 })]), ['Top of descent within 2 min of plan', 'Not known yet', "4 flights can't be judged and are not counted."]],
    [withGoals([goal('touchdown', [], {})]), ['Soft or good touchdown', 'Not enough flights yet']],
    [withGoals([goal('touchdown', five, { unjudged: 1 })]), ['Soft or good touchdown', '5 of your last 5', "1 flight can't be judged and is not counted."]],
  ];
  for (const [view, words] of cases) {
    const { page, end } = await open(view);
    assert.deepEqual(focus(page), words);
    assert.equal(page.all('[data-press="ins.focus.change"]').length, view.coaching.open ? 1 : 0);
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
  type(one('ins.goals.from') as unknown as HTMLInputElement, '150');
  type(one('ins.goals.to') as unknown as HTMLInputElement, '250');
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
  pick('ins.goals.first', 'Pushback within 45 min of Start');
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
  assert.equal(said(), `${REFUSED.error.message} Now set: Top of descent within 2 min of plan and Pushback within 45 min of Start.`);
  assert.equal(sheet()!.querySelector('.wl-select-box__value')!.textContent, 'Soft or good touchdown');
  assert.equal(focus(page)[0], 'Top of descent within 2 min of plan');
  press('ins.goals.save');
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

test('risk 2: a band that makes no sense is refused with words, and nothing goes out', async () => {
  const { sent, end } = await open(withGoals([goal('rate', five, { from: 100, to: 250 })]));
  press('ins.focus.change');
  const band = (from: string, to: string) => { type(one('ins.goals.from') as unknown as HTMLInputElement, from); type(one('ins.goals.to') as unknown as HTMLInputElement, to); assert.equal(errors(), ''); press('ins.goals.save'); return errors(); };
  assert.equal(band('300', '100'), 'The second number must be the higher one.');
  assert.equal(band('200', '200'), 'The second number must be the higher one.');
  assert.equal(band('-100', '250'), 'A landing rate is never under 0 here.');
  assert.equal(band('', '250'), 'Type a whole number.');
  assert.equal(band('100', '2x'), 'Type a whole number.');
  assert.match(band('120', '260'), /^wayPoint has no such band\. One of these: 100 to 300, 100 to 250, 150 to 300, 150 to 250\.$/);
  assert.equal(sent.length, 0);
  assert.equal(band('100', '300'), '');
  assert.deepEqual((sent[0].body as { goals: unknown }).goals, [{ id: 'rate', from: 100, to: 300 }]);
  end();
});

test("risk 2: the core's refusal is shown as given, and what was typed stays", async () => {
  const { page, sent, end } = await open(withGoals([goal('rate', five, { from: 100, to: 250 })]));
  press('ins.focus.change');
  type(one('ins.goals.to') as unknown as HTMLInputElement, '300');
  press('ins.goals.save');
  await sent[0].answer({ error: { code: 'bad-goal', message: 'Pick one or two goals from the list. Nothing was changed.' } }, 400);
  assert.equal(said(), 'Pick one or two goals from the list. Nothing was changed.');
  assert.equal((one('ins.goals.to') as unknown as HTMLInputElement).value, '300');
  assert.equal(focus(page)[0], 'Landing rate 100 to 250 ft/min');
  assert.equal(one('ins.goals.save').disabled, false);
  end();
});

test('a lost connection keeps the sheet and what was typed, says why, and Save comes back with it', async () => {
  const told = load('vatsim-cruise'), { page, sent, end } = await open(withGoals([goal('rate', five, { from: 100, to: 250 })]));
  press('ins.focus.change');
  type(one('ins.goals.to') as unknown as HTMLInputElement, '300');
  act(() => page.update(told, true));
  await tick();
  assert.equal(said(), "wayPoint isn't answering. Nothing was changed.");
  assert.equal(one('ins.goals.save').disabled, true);
  act(() => page.update(told, false));
  await tick();
  assert.equal(said(), undefined);
  assert.equal((one('ins.goals.to') as unknown as HTMLInputElement).value, '300');
  const was = globalThis.fetch;
  Object.assign(globalThis, { fetch: () => Promise.reject(new TypeError('gone')) });
  press('ins.goals.save');
  await tick();
  assert.match(said()!, /^wayPoint isn't answering/);
  assert.equal((one('ins.goals.to') as unknown as HTMLInputElement).value, '300');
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
  pick('ins.goals.first', 'Pushback within 45 min of Start');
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
