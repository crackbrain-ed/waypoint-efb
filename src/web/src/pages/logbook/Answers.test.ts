// "Your flights answer" (E4): the list on Insights and the frame of a question's page.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import { questions, type Question } from '../../book.ts';
import type { AnswerPageOf, Insights } from '../../state.ts';
import { openAnswer } from '../../testing/answerPages.ts';
import { answer, pageFor, pair, withOne } from '../../testing/answerViews.ts';
import { close, createElement, source, window, type Page } from '../../testing/dom.ts';
import { homeViews, latest, odd } from '../../testing/homeViews.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load, loadInsights } from '../../testing/snapshots.ts';
import type { AnswerProps } from './answerPart.ts';

const { counted } = await source('/src/stage/insights/answers/told.ts') as typeof import('../../stage/insights/answers/told.ts');
const { answerSay, pageOf } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
let end = () => {};
after(close);
afterEach(async () => { end(); end = () => {}; await settle(); window.history.replaceState(null, '', '/'); });

const open = async (insights: Insights, id: Question, options: Parameters<typeof openAnswer>[1] = {}, content: Parameters<typeof openAnswer>[2] = []) => { const line = await openAnswer({ insights, id, page: 'there' }, options, content); ({ end } = line); return line.page; };
const row = (page: Page, view: Insights, id: Question) => page.all('.wl-answer-list li')[view.answers.answers.findIndex((a) => a.id === id)], said = (page: Page, view: Insights, id: Question) => row(page, view, id).querySelector('.wl-answer-list__answer')!.textContent!;
const back = async (page: Page) => { page.click(page.find('[data-press="ins.answer.back"]')); await settle(); await settle(); };
const view = (name: keyof typeof homeViews) => homeViews[name]().insights as Insights;

test('risk 1: the title of a page and its row say the same, also when the page was given a newer answer', async () => {
  for (const [name, insights] of Object.entries({ long: latest(), first: view('one flight'), few: view('three'), chance: view('fast'), odd: odd() })) for (const { id } of insights.answers.answers.filter((a) => a.state === 'answered')) {
    const page = await open(insights, id);
    const title = page.text('#answer');
    await back(page);
    assert.equal(title, said(page, insights, id), `${name}, ${id}`);
    end();
  }
  const insights = latest(), newer = withOne(insights, answer('landing', { type: insights.answers.type, values: { g: 1.31, word: null } }));
  const page = await open(insights, 'landing', { answerPage: pageFor(newer) });
  assert.equal(page.text('#answer'), '1.31 G in the middle of your last 20.');
  await back(page);
  assert.equal(said(page, insights, 'landing'), '1.31 G in the middle of your last 20.');
  end();
  // The page was opened as the answer went: its row says so, and is no press any more.
  const gone = withOne(insights, answer('landing', { type: insights.answers.type, state: 'waiting', count: 3, need: 5 })), left = await open(insights, 'landing', { answerPage: pageFor(gone) });
  await settle();
  assert.equal(left.all('#answer').length, 0);
  assert.equal(said(left, insights, 'landing'), 'After 5 flights. 3 so far.');
  assert.equal(row(left, insights, 'landing').querySelectorAll('button').length, 0);
});

test('risk 2: opening an answer says so once and takes the tag away, and the list alone says nothing', async () => {
  const sent: string[] = [], insights = latest(), seen = async (id: Question) => { sent.push(id); return { id, type: null, at: insights.now }; };
  const list = await openLogbook({ told: load('start-recent'), insights, history: historyAt() }, 'Insights', { answerPage: pageFor(insights), seen });
  assert.equal(list.page.all('.wl-answer-list .wl-tag').length, 1);
  assert.deepEqual(sent, [], 'the list');
  list.end();
  // What a question draws gets its page, and can lead further down.
  const Further = ({ page, down }: AnswerProps<Question>) => createElement('button', { type: 'button', 'data-press': 'test.further', onClick: () => down({ tab: 'home', q: 'plan' }) }, JSON.stringify(page));
  const answerPage = async <Id extends Question>(id: Id) => { const { answer: one } = await pageFor(insights)(id); return { answer: { ...one, changed: one.changed && !sent.includes(id) }, page: { of: id } as never }; };
  const page = await open(insights, 'landing', { seen, answerPage }, [{ id: 'landing', load: async () => ({ default: Further }) }]);
  await settle();
  assert.equal(page.text('[data-press="test.further"]'), '{"of":"landing"}');
  assert.deepEqual(sent, ['landing']);
  page.click(page.find('[data-press="test.further"]'));
  for (let i = 0; i < 6; i++) await settle();
  assert.equal(page.text('[data-press="ins.answer.back"]'), 'How do I touch down?');
  await back(page);
  assert.equal(page.text('#answer-question'), 'How do I touch down?');
  assert.deepEqual(sent, ['landing', 'plan'], 'back from a step further down is the same opening');
  await back(page);
  assert.equal(page.all('.wl-answer-list .wl-tag').length, 0);
});

test('risk 3: a type named as markup is drawn as letters, in the list and in a title', async () => {
  const insights = odd(), page = await open(insights, 'plan');
  assert.match(page.text('#answer'), /with the <b>XTWN<\/b> & "Example" <i>Aircraft Type 40\.$/);
  assert.equal(page.find('#answer').children.length, 0);
  await back(page);
  assert.match(page.text('#answers-flying'), /^Flying the <b>XTWN<\/b>/);
  assert.equal(page.all('.wl-page-insights__answers b, .wl-page-insights__answers i').length, 0);
});

test('E4.1, E4.4: what waits or can not be told is no press, says why, and its address opens Insights', async () => {
  const insights = withOne(latest(), answer('runway', { state: 'cantTell', count: 0, reason: 'sceneryBeside' })), page = await open(insights, 'landing');
  await back(page);
  for (const [id, says] of [['night', 'After 8 landings at night in the sim. 7 so far, counted from version 1.0.16.'], ['fuel', "The sim's fuel may not be your aircraft's own, so it is not used. The plan had 3,100 kg to burn on the last flight."], ['runway', "Not known. The scenery where you landed doesn't fit wayPoint's data."]] as const) {
    assert.equal(said(page, insights, id), says);
    assert.equal(row(page, insights, id).querySelectorAll('button, svg').length, 0, id);
  }
});

test('E4.3: a page that can not be read says so and is read again', async () => {
  let ready = false;
  const insights = latest(), { answers: { answers } } = insights, page = await open(insights, 'landing', { answerPage: <Id extends Question>(id: Id): Promise<AnswerPageOf<Id>> => (ready ? pageFor(insights)(id) : Promise.reject(new Error('Gone.'))) });
  assert.match(page.text('#logbook-part'), /This answer was not read\..*Gone\./);
  ready = true;
  page.click(page.find('[data-press="ins.answer.again"]'));
  await settle(); await settle();
  assert.equal(page.all('[data-press="ins.answer.again"]').length, 0);
  assert.equal(page.text('#answer'), answerSay(answers[0], insights));
  page.click(page.find('[data-v="ins.answer.how"] button'));
  await settle();
  assert.match(page.app.ownerDocument.body.textContent!, /Only ever your own flights\. Never compared with other pilots or with the airline's points\./);
});

test('a page with a first ten beside the last ten says from how many flights', () => {
  const saying = questions.filter((id) => pageOf(id, loadInsights('full')).how.measure.method.includes(`Your first 10 flights stand beside your last 10. ${id === 'stable' ? 'This takes 60 flights with that value on one type.' : '"Changed" compares'}`));
  assert.deepEqual([...saying].sort(), ['descent', 'evening', 'landing', 'plan', 'stable']);
});

test('every answer of the core has its sentence', () => {
  const folder = new URL('../../../../../tests/fixtures/insights-pages/', import.meta.url), insights = loadInsights('full'), found: string[] = [];
  const whole = (id: string, say: string) => assert.doesNotMatch(say, /undefined|null|NaN|Infinity|\bInvalid|  |\.\.|^[a-z]/, `${id}: ${say}`);
  for (const file of readdirSync(folder).filter((f) => /^answer-.*\.json$/.test(f))) {
    const { answer: one } = JSON.parse(readFileSync(new URL(file, folder), 'utf8'));
    found.push(one.id);
    whole(file, answerSay(one, insights));
  }
  assert.deepEqual(questions.filter((q) => !found.includes(q)), []);
  for (const name of ['one', 'four', 'full', 'full-imported', 'imported', 'none'] as const) { const each = loadInsights(name); each.answers.answers.forEach((a) => whole(`${name}, ${a.id}`, answerSay(a, each))); }
  const says = (...of: Parameters<typeof answer>) => answerSay(answer(...of), insights), place = (value: number | null) => ({ value, count: 20, of: 20, toGo: 0 }), none = { told: 0, came: 0, didNotCome: 0, cantTell: 0, noneTold: 0, cameNotTold: 0, noneToldCantTell: 0, notKnown: 0 };
  assert.equal(says('runway', { values: { point: place(-100), centreline: place(null), about: false, sceneryBeside: true } } as never), "100 ft before the threshold. wayPoint doesn't know how far off the centreline you come down: the scenery there doesn't fit its data.");
  assert.equal(says('stable', { count: 20, values: { stable: 20, out: [], notAt500: 0, known500: 18, goneAround: 0, knownGoAround: 20 } } as never), '20 of 20 times. At 500 ft on all 18 wayPoint knows enough about.');
  assert.equal(says('wind', { values: { centreline: pair([9, 10], [9, 10], 'not') } } as never), 'No difference worth naming.');
  assert.equal(says('told', { alone: true, values: { storm: { ...none, told: 1, cantTell: 1 }, rough: { ...none, told: 1, didNotCome: 1 } } } as never), "Thunderstorms told. wayPoint doesn't know if they came. Rough air told, and did not come.");
  assert.equal(says('told', { count: 31, values: { storm: { ...none, noneTold: 31, cameNotTold: 2 }, rough: { ...none, told: 2, cantTell: 1, didNotCome: 1 } } } as never), "Thunderstorms never told, came twice all the same. Rough air told twice, 1 did not come, wayPoint doesn't know about 1. 31 flights kept a briefing.");
});

test('the briefing: what is said of told, came, came untold and can not be told is what a second count of the flights finds', () => {
  type Flight = [told: boolean | null, came: boolean | null];
  const kinds: Flight[] = [[true, true], [true, false], [true, null], [false, true], [false, false], [false, null], [null, null]];
  const check = (book: Flight[]) => {
    const of = (told: boolean | null, came?: boolean | null) => book.filter((f) => f[0] === told && (came === undefined || f[1] === came)).length;
    const told = of(true), base = told + of(false), left = of(null), untold = of(false, true), say = counted('Rough air', { told, came: of(true, true), didNotCome: of(true, false), cantTell: of(true, null), noneTold: of(false), cameNotTold: untold, noneToldCantTell: of(false, null), notKnown: left });
    if (!base) return assert.equal(say, null);
    const text = say!, number = (from: RegExp) => { const m = text.match(from)?.[1]; return m === undefined ? null : m === 'once' ? 1 : m === 'twice' ? 2 : m === 'none' ? 0 : Number(m); }, at = `${text} ${JSON.stringify(book)}`;
    assert.equal(number(/that kept it/.test(text) ? /on the (\d+) flights? that kept it/ : /(?!)/), left ? base : null, at);
    assert.equal(/never told/.test(text), !told && !left, at);
    assert.equal(/not told on/.test(text), !told && left > 0, at);
    assert.equal(number(/air told (once|twice|\d+)/), told || null, at);
    assert.equal(number(/came (once|twice|\d+)(?: times)? (?:without being told|all the same)/), untold || null, at);
    const came = number(/, (none|\d+) came/), not = number(/, (\d+) did not/), open = number(/wayPoint doesn't know about (\d+)/);
    assert.equal(/wayPoint doesn't know if (it|they) came/.test(text) ? told : open, of(true, null) || null, at);
    // A number that is said is right, and one that is not follows from those that are.
    if (came !== null) assert.equal(came, of(true, true), at); else assert.equal(of(true, true), 0, at);
    if (not !== null) assert.equal(not, of(true, false), at); else if (told && of(true, null)) assert.equal(of(true, false), 0, at);
  };
  for (let mix = 1; mix < 3 ** kinds.length; mix++) check(kinds.flatMap((kind, i) => Array<Flight>(Math.floor(mix / 3 ** i) % 3).fill(kind)));
  let seed = 7;
  const next = (to: number) => { seed = (seed * 48271) % 2147483647; return seed % to; };
  for (let i = 0; i < 500; i++) check(Array.from({ length: 1 + next(60) }, () => kinds[next(kinds.length)]));
  const said = (more: Partial<Parameters<typeof counted>[1]>) => counted('Rough air', { told: 0, came: 0, didNotCome: 0, cantTell: 0, noneTold: 0, cameNotTold: 0, noneToldCantTell: 0, notKnown: 0, ...more });
  assert.deepEqual([said({ told: 1, cantTell: 1 }), said({ noneTold: 1, notKnown: 7 }), said({ told: 14, came: 7, didNotCome: 7, noneTold: 17, cameNotTold: 5 })],
    ["Rough air told once, wayPoint doesn't know if it came.", 'Rough air not told on the 1 flight that kept it.', 'Rough air told 14 times, 7 came, came 5 times without being told.']);
});
