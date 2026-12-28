// The type, the range and the split of an answer (G6): in the address, on the page, and on Insights.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import type { Question } from '../../book.ts';
import type { Answer, AnswerAsk, AnswerPageOf, AnswersView, Insights } from '../../state.ts';
import { answerCases } from '../../testing/answerCases.ts';
import { openAnswer } from '../../testing/answerPages.ts';
import { answer, answered, givenTo, unknownChoice } from '../../testing/answerViews.ts';
import { askedOf, group, twoTypes } from '../../testing/choiceViews.ts';
import { act, close, document, source, window, type Page } from '../../testing/dom.ts';
import { latest } from '../../testing/homeViews.ts';
import { until } from '../../testing/line.ts';
import { openLogbook, partsThere, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';

const { splitDrawn, stillSplit } = await source('/src/stage/insights/split.ts') as typeof import('../../stage/insights/split.ts');
let end = () => {};
after(close);
afterEach(async () => { end(); end = () => {}; await settle(); window.history.replaceState(null, '', '/'); });

const long = async () => { for (let i = 0; i < 6; i++) await settle(); await until(partsThere); };
const title = (page: Page) => page.text('#answer'), of = (page: Page) => page.text('[data-v="ins.answer.of"]');
const range = async (page: Page, text: string) => { page.click(page.all('[data-press="ins.answer.range"]').find((b) => b.textContent === text)!); await long(); };
const choose = async (page: Page, press: string, text: string) => {
  page.click(page.find(`[data-press="${press}"]`));
  await long();
  page.click([...page.app.ownerDocument.querySelectorAll('[role="option"]')].find((o) => o.textContent!.includes(text))!);
  await long();
};
/** The core for one question: a landing of 1.20 G over the last 20 and so on, each answer held back until it is let go. */
function core(view: Insights, hold = false) {
  const asks: AnswerAsk[] = [], waiting: { ask: AnswerAsk; ok: () => void; no: (e: Error) => void }[] = [];
  const answerPage = (<Id extends Question>(id: Id, ask: AnswerAsk = {}) => {
    asks.push(ask);
    const type = ask.type ?? view.answers.type!, flights = view.logbook.filter((r) => r.aircraft === type).length, n = ask.range === 'all' ? flights : Math.min(Number(ask.range), flights), g = type === 'XPRP' ? 1.4 : ask.range === 'all' ? 1.3 : ask.range === '50' ? 1.25 : 1.2;
    const given = { answer: answer('landing', { type, count: n, of: n, values: { g, word: null } }), page: null, asked: askedOf('landing', type, flights, ask.range as '20', ask.split as 'wind', [group('0', n, Array(n).fill(g), { type, by: 'wind', range: ask.range as '20' })]) };
    return new Promise<AnswerPageOf<Id>>((ok, no) => { const go = { ask, ok: () => ok(given as never), no }; if (hold) waiting.push(go); else go.ok(); });
  });
  return { answerPage, asks, waiting };
}
const book = (flights: number) => { const view = latest(), row = view.logbook[0]; view.logbook = Array.from({ length: flights }, (_, i) => ({ ...row, id: i ? `b${i}` : row.id })); view.flights = flights; return answered(view); };
const opened = async (insights: Insights, options: Parameters<typeof openAnswer>[1], id: Question = 'landing') => { const line = await openAnswer({ insights, id, page: 'there' }, options); ({ end } = line); return line.page; };

test('G6.2: a page opens with the last 20, offers only what the book has, and title, line and address follow the choice', async () => {
  for (const [flights, offered] of [[14, []], [30, ['Last 20', 'All 30']], [178, ['Last 20', 'Last 50', 'All 178']]] as const) {
    const view = book(flights), { answerPage, asks } = core(view), page = await opened(view, { answerPage });
    await long();
    assert.deepEqual(asks[0], { range: '20', split: 'wind' });
    assert.deepEqual(page.all('[data-press="ins.answer.range"]').map((b) => b.textContent), offered);
    if (flights === 178) {
      await range(page, 'All 178');
      assert.deepEqual([title(page), of(page), window.location.search], ['1.30 G in the middle of all 178.', 'All 178 flights with the XTWN.', '?p=logbook&tab=Insights&q=landing&range=all']);
      await range(page, 'Last 50');
      assert.deepEqual([title(page), of(page)], ['1.25 G in the middle of your last 50.', 'Your last 50 flights with the XTWN.']);
    }
    end();
  }
});

test('a slow answer leaves what stood and says of what it is, a late one never replaces a newer choice, and a failed one is read again', async () => {
  const view = book(178), { answerPage, waiting } = core(view, true), page = await opened(view, { answerPage });
  await act(async () => waiting.shift()!.ok());
  await long();
  await range(page, 'All 178');
  assert.deepEqual([title(page), of(page)], ['1.20 G in the middle of your last 20.', 'Reading. Until then these are still your last 20 flights with the XTWN.']);
  assert.equal(page.text('[data-v="ins.answer.groups"] > p'), 'Touchdown. Reading. Until then these groups are still by wind across, over your last 20 flights with the XTWN.');
  await range(page, 'Last 50');
  const [all, fifty] = waiting.splice(0);
  await act(async () => fifty.ok());
  await act(async () => all.ok());
  await long();
  assert.deepEqual([title(page), of(page)], ['1.25 G in the middle of your last 50.', 'Your last 50 flights with the XTWN.']);
  await range(page, 'Last 20');
  await act(async () => waiting.shift()!.no(new Error('Gone.')));
  await long();
  assert.deepEqual([title(page), of(page)], ['1.25 G in the middle of your last 50.', 'These are still your last 50 flights with the XTWN.']);
  assert.match(page.text('#logbook-part'), /This answer can't be read now\..*Gone\./);
  page.click(page.find('[data-press="ins.answer.again"]'));
  await act(async () => waiting.shift()!.ok());
  await long();
  assert.deepEqual([title(page), page.all('[data-press="ins.answer.again"]').length], ['1.20 G in the middle of your last 20.', 0]);
});

test('risk 3: a choice nobody knows, broken or not, says so, is no markup, and leads to the answer without it', async () => {
  const view = book(178), known = core(view).answerPage;
  const answerPage = (async (id: Question, ask: AnswerAsk = {}) => { if (ask.range !== '20' || ask.type || ask.split !== 'wind') throw unknownChoice(); return known(id, ask); }) as typeof known;
  for (const at of ['range=51', 'type=%3Cimg%20src=x%3E', 'split=', 'range=20&range=50', 'type=%E0%A4%A', `split=${'x'.repeat(65)}`]) {
    window.history.replaceState(null, '', `/?p=logbook&tab=Insights&q=landing&${at}`);
    const line = await openLogbook({ told: load('start-recent'), insights: view, history: historyAt() }, null, { answerPage, seen: async () => ({ id: 'landing', type: null, at: view.now }) }, true), { page } = line;
    ({ end } = line);
    await long();
    assert.equal(title(page), "wayPoint can't show this answer", at);
    assert.equal(page.all('#logbook-part img[src="x"]').length, 0);
    const plain = page.find('[data-press="ins.answer.plain"]') as HTMLElement;
    plain.focus();
    page.click(plain);
    await long();
    assert.equal(document.activeElement?.id, 'answer', at);
    assert.deepEqual([title(page), window.location.search], ['1.20 G in the middle of your last 20.', '?p=logbook&tab=Insights&q=landing'], at);
    end();
  }
});

test('the type over the flying questions holds for their rows, the page they open and its way back, and is seen for itself', async () => {
  const view = twoTypes(book(40)), { answerPage } = core(view), seen: unknown[] = [], sent: string[] = [];
  const answers = async (type: string): Promise<AnswersView> => { sent.push(type); return { ...view.answers, type, answers: view.answers.answers.map((a): Answer => (a.id === 'landing' ? { ...answer('landing', { type, count: 9, of: 9, values: { g: 1.4, word: null } }) } : a)) }; };
  const line = await openLogbook({ told: load('start-recent'), insights: view, history: historyAt() }, 'Insights', { answerPage, answers, seen: async (id, type) => { seen.push([id, type]); return { id, type: type ?? null, at: view.now }; } }), { page } = line, row = () => page.text('.wl-answer-list__answer');
  ({ end } = line);
  assert.equal(page.text('[data-v="ins.answers.of"]'), '31 flights with the XTWN.');
  await choose(page, 'ins.answers.type', 'Example Turboprop');
  assert.deepEqual([sent, row(), window.location.search], [['XPRP'], '1.40 G in the middle of your last 9.', '?p=logbook&tab=Insights&type=XPRP']);
  page.click(page.find('[data-press="ins.answers.open"]'));
  await long();
  assert.deepEqual([title(page), of(page)], ['1.40 G in the middle of your last 9.', 'All 9 flights with the Example Turboprop.']);
  await choose(page, 'ins.answer.type', 'XTWN');
  assert.deepEqual([title(page), seen], ['1.20 G in the middle of your last 20.', [['landing', 'XPRP'], ['landing', 'XTWN']]]);
  page.click(page.find('[data-press="ins.answer.back"]'));
  await long();
  assert.deepEqual([row(), window.location.search], ['1.40 G in the middle of your last 9.', '?p=logbook&tab=Insights&type=XPRP']);
});

test('Back from the flights of a group finds the range and the split again, and all other airports are no press', async () => {
  const one = answerCases.split(), asks: AnswerAsk[] = [], line = await openAnswer(one, { answerPage: (async (_: Question, ask: AnswerAsk) => { asks.push(ask); return structuredClone(givenTo(one)); }) as never, flightSet: () => new Promise(() => {}) }), { page } = line;
  ({ end } = line);
  assert.deepEqual([page.all('.wl-group-rows').length, page.all('.wl-group-rows [data-press="fs.open"]').map((b) => b.textContent)], [6, ['73', '28', '17', '14', '11']]);
  page.click(page.find('.wl-group-rows [data-press="fs.open"]'));
  await long();
  assert.match(decodeURIComponent(window.location.search), /set=type=XTWN;to=XEXA$/);
  page.click(page.find('[data-press="fs.back"]'));
  await long();
  assert.equal(window.location.search, '?p=logbook&tab=Insights&q=stable&range=all&split=to');
  assert.deepEqual(asks.at(-1), { range: 'all', split: 'to' });
});

test('over the groups stands a whole sentence for every question, range and split, also while others are read or can not be', () => {
  const view = latest(), by = { wind: 'wind across', to: 'airport', down: 'start of descent', len: 'length', eve: 'hour of Start', reg: 'airframe', app: 'approach' } as const, of = { 20: 'our last 20', 50: 'our last 50', all: 'll 178' } as const;
  for (const [id, what] of [['landing', 'Touchdown'], ['runway', 'Past the threshold'], ['stable', 'Stable at 1,000 ft'], ['descent', 'Start of descent against the plan']] as const)
    for (const range of ['20', '50', 'all'] as const) for (const split of Object.keys(by) as (keyof typeof by)[]) {
      const asked = askedOf(id, 'XTWN', 178, range, split, []), [upper, lower] = range === 'all' ? 'Aa' : 'Yy', still = `groups are still by ${by[split]}, over ${lower}${of[range]} flights with the XTWN.`;
      assert.deepEqual([splitDrawn(id, asked, view)!.what, stillSplit(id, asked, view, 'reading'), stillSplit(id, asked, view, 'unread')],
        [`${what}. ${upper}${of[range]} flights with the XTWN, by ${by[split]}.`, `${what}. Reading. Until then these ${still}`, `${what}. These ${still}`]);
    }
});

test('all airframes put the focus on the first that was not there', async () => {
  const line = await openAnswer(answerCases.airframes()), { page } = line, names = () => page.all('.wl-group-rows__name').map((n) => n.textContent!);
  ({ end } = line);
  const before = names(), more = page.find('[data-press="ins.answer.airframes"]') as HTMLElement;
  more.focus();
  page.click(more);
  await long();
  const first = names().find((n) => !before.includes(n))!;
  assert.deepEqual([before.length, names().length, document.activeElement?.querySelector('.wl-group-rows__name')?.textContent], [8, 12, first]);
});

test('risk 1: a split has values and counts in the order of the core, and no word that names a difference; too few, none and not worked out yet say so', () => {
  const view = latest(), said = (make: () => { id: string; asked?: Parameters<typeof splitDrawn>[1] }) => { const { id, asked } = make(); return splitDrawn(id as 'landing', asked!, view)!; };
  for (const make of [answerCases.split, answerCases.ticks, answerCases.airframes]) {
    const drawn = said(make), text = [drawn.what, ...drawn.notes, ...drawn.rows.flatMap((r) => [r.name, r.count.text, r.figure, r.values?.said ?? ''])].join(' ');
    assert.doesNotMatch(text, /better|worse|best|worst|highest|lowest|\bthan (the|at|to|in)\b|softer|harder|firmer|usual|because/i);
    assert.deepEqual(drawn.rows.map((r) => r.id), make().asked.split!.groups!.map((g) => g.id ?? ''));
    assert.deepEqual(drawn.notes.slice(-1), ['Groups of flights differ by chance too, so no difference is named here: it says what goes together, not why.']);
  }
  assert.deepEqual(said(answerCases.split).rows[0], { id: 'XEXA', name: 'To XEXA', count: { text: '73 flights', ways: [{ before: '', text: '73', name: '73, show these flights: XTWN, to XEXA, for the split by airport', n: 73, set: 'type=XTWN;to=XEXA' }] }, figure: '49 of 73 stable', share: { count: 49, of: 73 } });
  const odd = splitDrawn('runway', askedOf('runway', 'XTWN', 178, 'all', 'wind', [group('0', 20, Array(7).fill(1600), { type: 'XTWN', by: 'wind', range: 'all' }), group('1', 12, Array(9).fill(-100), { type: 'XTWN', by: 'wind', range: 'all' }), group('2', 0, [], { type: 'XTWN', by: 'wind', range: 'all' })]), view)!;
  assert.deepEqual(odd.rows.map((r) => [r.count.text, r.figure]), [['20 flights, 7 with a value', 'too few to say'], ['12 flights, 9 with a value', '100 ft before'], ['no flight', '']]);
});

test('risk 2: of all flights those that are still to be worked out are counted, in the title and beside the groups, and have no middle', async () => {
  const view = book(178), given = { answer: answer('runway', { type: 'XTWN', state: 'waiting', count: 0, of: 178, toGo: 120, values: null }), page: null, asked: askedOf('runway', 'XTWN', 178, 'all', 'wind', [group('0', 40, Array(30).fill(1500), { type: 'XTWN', by: 'wind', range: 'all', toGo: 10 })], {}, { toCome: 110, cantTell: 28 }) };
  const line = await openAnswer({ insights: view, id: 'runway', page: 'there', sub: { range: 'all' }, answer: given.answer, asked: given.asked }), { page } = line;
  ({ end } = line);
  assert.equal(title(page), 'Your older flights are being worked out: 120 flights to go.');
  assert.match(page.text('#logbook-part'), /110 flights are still being worked out and in no group yet\./);
  assert.match(page.text('#logbook-part'), /wayPoint doesn't know where 28 flights belong, so they are in no group\./);
  assert.equal(page.text('.wl-group-rows__figure'), 'not worked out yet');
  assert.equal(page.all('.wl-group-rows__middle').length, 0);
});

test('what the core gives for a split is drawn as it is', () => {
  for (const [id, by] of [['stable', 'down'], ['landing', 'to']] as const) {
    const { asked } = JSON.parse(readFileSync(new URL(`../../../../../tests/fixtures/insights-pages/split-${id}.json`, import.meta.url), 'utf8')) as AnswerPageOf<Question>, drawn = splitDrawn(id, asked!, latest())!;
    assert.equal(asked!.split!.by, by);
    assert.deepEqual(drawn.rows.map((r) => [Number.parseInt(r.count.text), r.figure]), asked!.split!.groups!.map((g) => [g.count, g.middle.value === null ? 'too few to say' : `${g.middle.value} of ${g.middle.count} stable`]));
  }
});
