// The question whether the flight goes back or lands elsewhere, on the page itself: what each answer sends, which question it is for, how an
// airport is found by key and by finger, and what a screen reader hears.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { GoingKind, Snapshot } from '../../state.ts';
import { close, document, media, type Page } from '../../testing/dom.ts';
import { AHEAD, asked, goes, minutes } from '../../testing/goingViews.ts';
import { emergency } from '../../testing/emergencyViews.ts';
import { openLine, tick, until } from '../../testing/line.ts';
import { hung } from '../../testing/missingViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const button = (page: Page, id: string) => page.find(`button[data-press="${id}"]`), over = () => document.querySelector<HTMLElement>('.wl-popover:last-of-type, .wl-bottom-sheet:last-of-type');
const FOUND = [{ icao: 'XEXD', iata: null, name: 'Example North', city: null, country: null }], gets = { '/api/airports?q=XEXD': () => FOUND };
const route = (press: string) => `/api/flights/example/going/${press}`;
const letters = async (field: HTMLInputElement, words: string) => {
  Object.getOwnPropertyDescriptor(Object.getPrototypeOf(field), 'value')!.set!.call(field, words);
  const { act } = await import('../../testing/dom.ts');
  act(() => { field.dispatchEvent(new Event('input', { bubbles: true })); });
};
const type = async (words: string) => {
  await letters(document.querySelector<HTMLInputElement>('.wl-select-box__typed')!, words);
  await until(() => document.querySelector('[role="option"]'));
};

test('risk 1: each answer goes out once, with the airport and the time of the question it stands beside', async () => {
  for (const kind of ['back', 'elsewhere'] as const) for (const answer of ['yes', 'no'] as const) {
    const s = asked(kind), { airport, at } = s.flight!.goingAsk!, { page, sent, end } = await openLine(s);
    assert.deepEqual(sent, [], 'nothing goes out by itself');
    // The page is told of another question before the press: that one is answered.
    const newer = asked(kind);
    newer.flight!.goingAsk!.at = minutes(newer, -3);
    if (answer === 'no') page.update(newer);
    page.click(button(page, `going.${answer}`));
    page.click(button(page, `going.${answer}`));
    await tick();
    assert.deepEqual(sent.map(({ url, body }) => ({ url, body })), [{ url: route(answer), body: { airport, at: answer === 'no' ? minutes(newer, -3) : at } }], `${kind}, ${answer}`);
    end();
  }
});

test('the question of a silent sim sends the answer that was pressed, for the silence it stands beside', async () => {
  for (const answer of ['wait', 'crashed'] as const) {
    const told = hung(load('vatsim-climb')), { since } = told.flight!.hungAsk!;
    const { page, sent, end } = await openLine(told);
    assert.deepEqual(sent, [], 'nothing goes out by itself');
    page.click(button(page, `hung.${answer}`));
    page.click(button(page, `hung.${answer}`));
    await tick();
    assert.deepEqual(sent.map(({ url, body }) => ({ url, body })), [{ url: `/api/flights/example/hung/${answer}`, body: { since } }]);
    page.update(load('vatsim-climb'));
    assert.equal(page.all('[data-press^="hung."]').length, 0, 'a reading takes the question away');
    end();
  }
});

test('an answer that another device has given before gets the words of the core, and without an answer the question goes', async () => {
  const { page, sent, end } = await openLine(asked('back')), said = () => page.text('.wl-app-shell__said');
  page.click(button(page, 'going.yes'));
  await tick();
  page.update(load('vatsim-climb'));
  await sent[0].answer({ error: { code: 'going-over', message: 'That no longer applies. Look at the flight page.' } }, 409);
  assert.match(said(), /That no longer applies\. Look at the flight page\./);
  end();
  const left = await openLine(asked('back'));
  left.page.update(load('vatsim-climb'));
  assert.deepEqual([left.page.all('.wl-page-fly__answers').length, left.sent.length], [0, 0]);
  left.page.update(asked('back'), true);
  assert.equal(left.page.all('[data-press^="going."]').length, 0, 'a core that is silent takes no answer');
  left.end();
});

test('while an answer is on its way no other one goes out', async () => {
  const { page, sent, end } = await openLine(asked('elsewhere'));
  page.click(button(page, 'going.yes'));
  assert.deepEqual(page.all<HTMLButtonElement>('.wl-page-fly__answers :is(button, input)').map((b) => b.disabled), [true, true, true, true, true]);
  page.click(button(page, 'going.no'));
  await tick();
  assert.deepEqual(sent.map((x) => x.url), [route('yes')]);
  end();
});

test('the answers stand under the question, on a PC and on a phone', async () => {
  for (const phone of [false, true]) for (const kind of ['back', 'elsewhere'] as const) {
    media.phone = phone;
    const { page, end } = await openLine(asked(kind)), [words, answers, ...more] = page.find('.wl-page-fly__ask').children, presses = page.all('[data-press^="going."]:not([data-press="going.sign"])');
    assert.ok(words.querySelector('.wl-sentence') && answers.matches('.wl-page-fly__answers') && !more.length, kind);
    assert.ok(presses.length >= 2 && presses.every((b) => answers.contains(b)), `${kind}: ${presses.length}`);
    end();
  }
  media.phone = false;
});

test('a refused answer stands in one block with the question, over its answers', async () => {
  const { page, sent, end } = await openLine(asked('back'));
  page.click(button(page, 'going.yes'));
  await tick();
  await sent[0].answer({ error: { code: 'going-over', message: 'That no longer applies. Look at the flight page.' } }, 409);
  const [words, answers, ...more] = page.find('.wl-page-fly__ask').children;
  assert.deepEqual([words.querySelectorAll('.wl-sentence').length, answers.className, more.length], [2, 'wl-page-fly__answers', 0]);
  end();
});

test('a focused answer belongs to its question: another question has not the focus, and one that goes while the field is typed in leaves it on the page', async () => {
  const { page, end } = await openLine(asked('back')), at = () => document.activeElement?.tagName;
  button(page, 'going.yes').focus();
  // The same question again keeps it.
  page.update(asked('back'));
  assert.equal(document.activeElement?.getAttribute('data-press'), 'going.yes');
  const other = asked('elsewhere');
  page.update(other);
  assert.equal(document.activeElement?.getAttribute('data-press') ?? null, null);
  assert.equal(at(), 'H1');
  page.find<HTMLElement>('.wl-where-to__field').focus();
  await letters(page.find<HTMLInputElement>('.wl-where-to__field'), 'XE');
  page.update(load('vatsim-climb'));
  assert.equal(document.querySelector('.wl-where-to__field'), null);
  assert.equal(at(), 'H1');
  end();
});

test('the list behind the sign closes when the sign is another one', async () => {
  const { page, end } = await openLine(goes('back'));
  page.click('[data-press="going.sign"]');
  assert.ok(over());
  page.update(goes('back', 'vatsim-climb', 6));
  assert.ok(over(), 'a newer reading leaves it open');
  page.update(emergency(goes('back')));
  assert.equal(over(), null);
  end();
});

/** The question with other airports beside it. */
const offers = (...codes: string[]) => { const s = asked('elsewhere'); s.flight!.goingAsk!.airports = codes.map((icao) => ({ icao, name: null })); return s; };
const codes = (page: Page) => page.all('.wl-where-to__idea').map((b) => b.textContent);

test('each airport beside the question answers with itself, and none changes under a finger, the mouse or the keys', async () => {
  const { page, sent, end } = await openLine(asked('elsewhere')), at = asked('elsewhere').flight!.goingAsk!.at, whole = page.find<HTMLElement>('.wl-where-to').parentElement!;
  assert.deepEqual(page.all('.wl-where-to__idea').map((b) => b.getAttribute('aria-label')), AHEAD.map(([icao, name]) => [`Going to ${icao}`, name].filter(Boolean).join(', ')));
  const { act } = await import('../../testing/dom.ts'), over = (type: string) => act(() => { whole.dispatchEvent(new MouseEvent(type, { bubbles: true, relatedTarget: document.body })); });
  over('pointerover');
  page.update(offers('XEXD', 'XEXF'));
  assert.deepEqual(codes(page), ['XEXC', 'XEXD', 'XEXE']);
  over('pointerout');
  page.update(offers('XEXD', 'XEXF'));
  assert.deepEqual(codes(page), ['XEXD', 'XEXF']);
  page.all<HTMLElement>('.wl-where-to__idea')[1].focus();
  page.update(offers('XEXC'));
  assert.deepEqual([codes(page), document.activeElement?.textContent], [['XEXD', 'XEXF'], 'XEXF']);
  page.click(page.all('.wl-where-to__idea')[1]);
  await tick();
  assert.deepEqual(sent.map(({ url, body }) => ({ url, body })), [{ url: route('yes'), body: { airport: 'XEXF', at } }]);
  end();
  const none = await openLine(offers());
  assert.equal(none.page.all('.wl-where-to [role="group"]').length, 0, 'no empty group is heard');
  assert.deepEqual([codes(none.page), none.page.all('.wl-where-to__field').length, none.page.all('.wl-page-fly__answers .wl-button').map((b) => b.textContent)], [[], 1, ['No']]);
  none.end();
});

test('a click that was on its way when other airports came is not for them, whether they came at once or were held back', async () => {
  const { page, sent, end } = await openLine(asked('elsewhere')), whole = page.find<HTMLElement>('.wl-where-to').parentElement!, now = Date.now;
  const { act } = await import('../../testing/dom.ts'), pointer = (on: Element, type: string, detail = 0) => act(() => { on.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, detail, relatedTarget: document.body })); });
  let at = now();
  Date.now = () => at;
  try {
    const early = (what: string) => { at += 50; pointer(page.find('.wl-where-to__idea'), 'click', 1); assert.deepEqual(sent, [], what); at += 1000; };
    at += 1000;
    page.update(offers('XEXD'));
    early('at once');
    pointer(whole, 'pointerover');
    page.update(offers('XEXF'));
    at += 1000;
    pointer(whole, 'pointerout');
    page.update(offers('XEXF'));
    assert.deepEqual(codes(page), ['XEXF']);
    early('held under the pointer');
    page.find<HTMLElement>('.wl-where-to__idea').focus();
    page.update(offers('XEXE'));
    at += 1000;
    act(() => page.find<HTMLElement>('.wl-where-to__idea').blur());
    page.update(offers('XEXE'));
    early('held by the focus');
    pointer(page.find('.wl-where-to__idea'), 'click', 1);
    await tick();
    assert.deepEqual(sent.map((x) => (x.body as { airport: string }).airport), ['XEXE']);
  } finally { Date.now = now; }
  end();
});

test('four letters say any airport, and those that no airport has are refused in the words of the first screen', async () => {
  const found = { '/api/airports/names?codes=XEXG': () => ({ XEXG: { ...FOUND[0], icao: 'XEXG' } }), '/api/airports/names?codes=XQQQ': () => ({}) };
  const s = asked('elsewhere'), { page, sent, end } = await openLine(s, { gets: found }), field = () => page.find<HTMLInputElement>('.wl-where-to__field');
  await letters(field(), 'xqqq');
  const said = () => page.find('.wl-page-fly__ask').parentElement!;
  await until(() => /wayPoint knows no airport XQQQ\./.test(said().textContent!));
  // Under the field and the airports, which stay where they were.
  assert.match(said().lastElementChild!.textContent!, /^wayPoint knows no airport XQQQ\.\s*Type its four letters again\./);
  assert.match(page.text('.wl-page-fly__ask'), /Going to another airport\?/);
  assert.deepEqual(sent, []);
  const newer = asked('elsewhere');
  newer.flight!.goingAsk!.at = minutes(newer, -3);
  page.update(newer);
  assert.doesNotMatch(said().textContent!, /knows no airport/);
  await letters(field(), 'xexg');
  await until(() => sent.length);
  assert.deepEqual(sent.map(({ url, body }) => ({ url, body })), [{ url: route('other'), body: { airport: 'XEXG', at: newer.flight!.goingAsk!.at } }]);
  end();
  media.phone = true;
  const small = await openLine(asked('elsewhere'), { gets: found });
  await letters(small.page.find<HTMLInputElement>('.wl-where-to__field'), 'xqqq');
  await until(() => /XQQQ/.test(small.page.text('.wl-app-shell__said')));
  assert.doesNotMatch(small.page.text('.wl-app-shell__said'), /Type its four letters/, 'the arrival below keeps its room');
  small.end();
  media.phone = false;
});

test('under "More" another airport is taken by key and by finger', async () => {
  for (const how of ['key', 'finger'] as const) {
    media.phone = how === 'finger';
    const { page, sent, end } = await openLine(load('vatsim-climb'), { gets });
    page.click(page.all('[data-press="more.open"]')[0]);
    page.click(document.querySelector<HTMLElement>('[data-press="more.going"]')!);
    page.click(document.querySelector<HTMLElement>('button.wl-select-box')!);
    await type('XEXD');
    if (how === 'finger') page.click(document.querySelector<HTMLElement>('[role="option"]')!);
    else { document.querySelector<HTMLElement>('.wl-select-box__typed')!.focus(); page.key('Enter'); }
    await tick();
    assert.deepEqual(sent.map(({ url, body }) => ({ url, body })), [{ url: route('other'), body: { airport: 'XEXD', at: null } }], how);
    end();
  }
  media.phone = false;
});

test('under "More" the pilot says it unasked, and takes it back behind the sign', async () => {
  const pressed = async (s: Snapshot, name: string) => {
    const { page, sent, end } = await openLine(s);
    if (s.flight!.goingTo) page.click('[data-press="going.sign"]');
    else { page.click(page.all('[data-press="more.open"]')[0]); page.click(document.querySelector<HTMLElement>('[data-press="more.going"]')!); }
    page.click([...over()!.querySelectorAll('button')].find((b) => b.textContent === name)!);
    await tick();
    const out = sent.map(({ url, body }) => [url, body]);
    await sent[0].answer({ error: { code: 'going-over', message: 'That no longer applies. Look at the flight page.' } }, 409);
    assert.match(over()!.textContent!, /That no longer applies/);
    end();
    return out;
  };
  assert.deepEqual(await pressed(load('vatsim-climb'), 'Go back to XEXA'), [[route('other'), { airport: 'XEXA', at: null }]]);
  assert.deepEqual(await pressed(goes('elsewhere'), 'Go on to XEXB'), [[route('undo'), { airport: 'XEXC', at: null }]]);
  const silent = await openLine(goes('elsewhere'), { lost: true });
  silent.page.click('[data-press="going.sign"]');
  assert.deepEqual([...over()!.querySelectorAll<HTMLButtonElement>('[data-press="going.say"], [data-press="going.undo"]')].map((b) => b.disabled), [true, true, true]);
  silent.end();
});

test('a screen reader hears the question once, and each answer says what it answers', async () => {
  const { page, end } = await openLine(asked('back')), heard = () => page.all('.wl-app-shell__said [aria-live]').map((e) => e.textContent).filter(Boolean);
  assert.deepEqual(heard(), ['Going back to XEXA?']);
  assert.equal(page.find('.wl-page-fly__answers').getAttribute('aria-label'), 'Going back to XEXA?');
  assert.notEqual(document.activeElement?.closest('.wl-page-fly__answers'), page.find('.wl-page-fly__answers'), 'it takes no focus');
  page.update(goes('back'));
  assert.deepEqual(heard(), ['Back to XEXA. Landing in about 7 min.']);
  page.update(goes('back', 'vatsim-climb', 6));
  assert.deepEqual(heard(), ['Back to XEXA. Landing in about 7 min.']);
  end();
});

test('the page has the new airport in its foot and the booked one in its head and behind the sign alone, on the PC and on a phone', async () => {
  for (const [kind, code] of [['back', 'XEXA'], ['elsewhere', 'XEXC']] as [GoingKind, string][]) for (const phone of [false, true]) {
    media.phone = phone;
    const { page, end } = await openLine(goes(kind));
    assert.match(page.text('.wl-app-shell__foot'), new RegExp(code));
    assert.deepEqual([page.text().match(/XEXB/g)!.length, page.all('.wl-header__sign').length], [1, 1]);
    page.click('[data-press="going.sign"]');
    assert.match(over()!.textContent!, /PlanXEXB at 10:43Z/);
    end();
  }
  media.phone = false;
});
