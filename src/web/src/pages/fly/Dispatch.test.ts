// Dispatch on the page, with a core of the test's: what is drawn sends nothing, a press goes out once, and an ask comes forward from More.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { ASK } from '../../oldNames.ts';
import type { PlanAsk, Snapshot } from '../../state.ts';
import { dispatchViews } from '../../testing/dispatchViews.ts';
import { clipboard, close, document, media } from '../../testing/dom.ts';
import { load, openLine, openMore, pressThere, tick } from '../../testing/aroundViews.ts';
import type { StageAsk } from '../../stage/dispatch.ts';
import { stageModel } from '../../stage/model.ts';
import { stageViews } from '../../testing/stageViews.ts';
import { STEP_ROWS, underStop } from './steps.ts';

after(close);
afterEach(() => { media.phone = false; clipboard.refuse = false; });
const words = (selector: string) => [...document.querySelectorAll(selector)].map((e) => e.textContent!.trim());
const there = (press: string) => document.querySelector<HTMLButtonElement>(`[data-press="${press}"]`)!;

test('risk 3: drawing Dispatch, and opening its lists and menus, sends the core nothing', async () => {
  for (const [name, view] of Object.entries(dispatchViews)) {
    const [s, lost] = view(), { page, sent, end } = await openLine(s, { lost });
    for (const press of ['more.stop', 'dis.values', 'steps.all']) for (const b of document.querySelectorAll<HTMLButtonElement>(`[data-press="${press}"]`)) if (!b.disabled) page.click(b);
    await tick();
    assert.deepEqual(sent.map(({ url }) => url), [], name);
    end();
  }
});

test('risk 1, 4: a press goes to today\'s route once, and none is offered twice while it is on its way', async () => {
  const [s] = dispatchViews.notPressed(), { page, sent, end } = await openLine(s);
  const button = page.button('Try again');
  page.click(button);
  await tick();
  assert.equal(sent.length, 1);
  assert.equal(sent[0].url, `/api/flights/${s.flight!.id}/booking/retry`);
  assert.equal(there('dis.retry').disabled, true);
  for (const b of document.querySelectorAll<HTMLButtonElement>('[data-press="dis.retry"]')) page.click(b);
  await tick();
  assert.equal(sent.length, 1, 'a second press sends nothing');
  await sent[0].answer(s);
  end();
});

test('"No booking there" goes out once with the press the ask shows, and the page says nothing before the core does', async () => {
  for (const [view, at] of [['looked', '2026-09-28T10:00:00+00:00'], ['unread', null]] as const) {
    const [s] = dispatchViews[view](), { page, sent, end } = await openLine(s), words = page.text('.wl-sentence__words');
    page.click(page.button('No booking there'));
    await tick();
    assert.deepEqual(sent.map(({ url, body }) => [url, body]), [[`/api/flights/${s.flight!.id}/booking/none`, { press: at }]]);
    assert.equal(there('dis.notBooked').disabled, true);
    assert.equal(page.text('.wl-sentence__words'), words);
    await sent[0].answer({ error: { message: 'What this answer does has changed. Nothing was done: read it again.', code: 'question-changed' } }, 409);
    assert.equal(there('dis.notBooked').disabled, false);
    end();
  }
});

test('what the core refuses keeps its words, and the press is there again', async () => {
  const { page, sent, end } = await openLine(dispatchViews.notPressed()[0]);
  page.click(page.button('Try again'));
  await tick();
  await sent[0].answer({ error: { message: 'The page is busy.', code: 'x' }, fix: 'Try it in a minute.' }, 409);
  assert.equal(page.find('.wl-sentence').dataset.tone, 'failed');
  assert.equal(page.text('.wl-sentence__words'), 'The page is busy. Try it in a minute.');
  assert.equal(there('dis.retry').disabled, false);
  end();
});

test('risk 2: failed, at work and the pilot\'s turn are told apart on the page', async () => {
  const seen: Record<string, (string | undefined)[]> = {};
  for (const name of ['fill', 'file', 'failed'] as const) {
    const { page, end } = await openLine(dispatchViews[name]()[0]);
    seen[name] = [page.find('.wl-sentence').dataset.tone, page.all('.wl-sentence .wl-tag')[0]?.textContent ?? undefined];
    end();
  }
  assert.deepEqual(seen, { fill: ['working', undefined], file: ['turn', 'Your turn'], failed: ['failed', undefined] });
});

test('NOTAMs to read at the booking: one button opens them, and the ways round are leaving the booking out and stopping', async () => {
  const { page, sent, end } = await openLine(dispatchViews.notices()[0]), all = page.all<HTMLButtonElement>('.wl-app-shell__side button, .wl-step-note__outs button').map((e) => e.textContent!.trim());
  assert.deepEqual(all, ['Skip booking', 'Stop Dispatch', 'Open the NOTAMs']);
  assert.match(page.find('.wl-sentence').textContent!, /Your turn.*vAMSYS has 3 NOTAMs you must read first\. ?Read them there\. wayPoint goes on by itself\./);
  assert.equal(page.all('[data-press="dis.values"]').length, 0);
  page.click(page.find('.wl-app-shell__side button'));
  await tick();
  assert.deepEqual(sent.map((x) => x.url.replace(/flights\/[^/]+/, 'flights/{id}')), ['/api/flights/{id}/plan/open']);
  end();
});

test('on a phone the presses of Dispatch stand under the words one after another: the filled button, then the ways out, Stop Dispatch last', async () => {
  for (const [name, view] of Object.entries(dispatchViews)) {
    media.phone = true;
    const [s, lost] = view(), { end } = await openLine(s, { lost });
    const presses = [...document.querySelectorAll('.wl-app-shell__said .wl-step-note__presses .wl-button, .wl-app-shell__side .wl-button, .wl-app-shell__ask .wl-button')].map((b) => b.textContent!.trim()).filter((b) => b !== 'Stop'), stop = presses.indexOf('Stop Dispatch');
    assert.ok(stop < 0 || stop === presses.length - 1, `${name}: ${presses}`);
    if (['refresh', 'startThere', 'otherFlight'].includes(name)) assert.deepEqual(presses.slice(0, 2), ['Open Pegasus', 'Done'], name);
    end();
  }
});

test('on a phone a press that can\'t be taken back asks once more, and Go back sends nothing', async () => {
  media.phone = true;
  const { page, sent, end } = await openLine(dispatchViews.failed()[0]);
  const choose = () => { page.click(there('dis.skip')); };
  choose();
  await tick();
  assert.deepEqual(sent.map(({ url }) => url), []);
  page.click(there('dis.again'));
  await tick();
  assert.equal(document.querySelectorAll('[data-press="dis.again"]').length, 0);
  choose();
  page.click(document.querySelector('.wl-page-around__sure [data-press="dis.skip"]')!);
  await tick();
  assert.equal(sent.length, 1);
  await sent[0].answer(dispatchViews.failed()[0]);
  end();
});

test('on a phone "File it myself" asks once more while wayPoint would go on after the security check', async () => {
  media.phone = true;
  const { page, sent, end } = await openLine(dispatchViews.file()[0]);
  page.click(page.button('File it myself'));
  await tick();
  assert.equal(sent.length, 0);
  page.click(document.querySelector('.wl-page-around__sure [data-press="dis.filingOpen"]')!);
  await tick();
  assert.equal(sent.length, 1);
  end();
});

test('a value to copy is copied as its form wants it, and a clipboard that refuses says nothing', async () => {
  const { page, end } = await openLine(load('vatsim-connect')), copy = async () => { page.click(there('dis.values')); page.click(document.querySelector('.wl-menu [data-press="dis.copy"]')!); await tick(); };
  clipboard.text = null;
  clipboard.refuse = true;
  await copy();
  assert.equal(clipboard.text, null);
  assert.ok(!/copied/.test(document.body.textContent!));
  clipboard.refuse = false;
  await copy();
  assert.equal(clipboard.text, 'XAMPLE1');
  assert.match(document.body.textContent!, /Callsign copied/);
  end();
});

test('E7.2a: the steps hang under their stop, shortened where there are more than fit, and the press in the list is the filled one', async () => {
  const step = (n: number, work: number): StageAsk => ({ act: 'act.book', under: 'book', steps: Array.from({ length: n }, (_, i) => ({ name: `Step ${i}`, state: i < work ? 'done' : i === work ? 'work' : 'toCome' })), work: true, moves: null, ways: [], copies: [], wrong: false });
  const phone = underStop(step(7, 3), true)!, wide = underStop(step(7, 3), false)!;
  assert.ok(phone.steps.length <= STEP_ROWS.phone && phone.steps.some((x) => x.state === 'work'));
  assert.ok(phone.before && phone.after);
  assert.deepEqual([wide.steps.length, wide.before, wide.after], [7, undefined, undefined]);
  const small = underStop(step(7, 6), 'small')!;
  assert.deepEqual([small.steps.map((x) => x.name), small.before], [['Step 3', 'Step 4', 'Step 5', 'Step 6'], '3 done']);
  const asking = stageModel(stageViews.starting.many()[0], { lost: false });
  assert.ok(asking.built);
  const many = underStop(asking.step, 'small', asking.sentence?.text)!;
  assert.deepEqual([many.steps.length, many.after], [4, '2 more']);
  for (const name of ['MSFS 2024', 'vPilot', 'Pegasus']) assert.ok(many.steps.some((x) => x.name === name), `${name} is asked about and keeps its row`);
  const { end } = await openLine(dispatchViews.failed()[0]);
  assert.ok(document.querySelectorAll('[data-press="dis.filingOpen"]').length >= 1);
  end();
});

test('a step with small steps and several questions are marked for the room they need, the stand and taxi are not', async () => {
  for (const [views, name, tight] of [[dispatchViews, 'fill', 'true'], [dispatchViews, 'talks', 'true'], [stageViews.stages, 'stand', undefined], [stageViews.stages, 'taxiOut', undefined], [stageViews.stages, 'taxiIn', undefined]] as const) {
    const { page, end } = await openLine((views as typeof dispatchViews)[name as 'fill']()[0]);
    assert.equal(page.find('.wl-app-shell__stage').dataset.tight, tight, name);
    end();
  }
});

test('on a phone a small step leaves out the words that stand as the sentence, and keeps any other', () => {
  const step = (words: string): StageAsk => ({ act: null, under: 'connect', steps: [{ name: 'Connect', state: 'failed', words }], work: false, moves: null, ways: [], copies: [], wrong: true });
  const seen = (words: string, phone: boolean) => underStop(step(words), phone, 'It is refused.')!.steps[0].words;
  assert.deepEqual([seen('It is refused.', true), seen('It is refused.', false), seen('No answer.', true)], [undefined, 'It is refused.', 'No answer.']);
});

test('E7.17: the page draws a refused connection that is tried again as at work', async () => {
  const s = load('vatsim-connect-sent'), ask = s.flight!.asks!.find((a) => a.state === 'current')!;
  Object.assign(ask, { window: 'working', activity: { at: 'simNotReady', since: s.now }, line: 'The sim is not ready yet. wayPoint tries again.' });
  const { page, end } = await openLine(s);
  assert.equal(page.find('.wl-sentence').dataset.tone, 'working');
  assert.equal(page.all('.wl-sentence .wl-tag').length, 0);
  assert.match(page.text('.wl-sentence__words'), /The sim is not ready yet/);
  end();
});

/** Three asks, the first in front. */
function three(): Snapshot {
  const s = load('vatsim-connect'), base = s.flight!.asks!.find((a) => a.id === 'connect')!, ask = (id: PlanAsk['id'], title: string, state: PlanAsk['state']): PlanAsk => ({ ...base, id, title, state, line: 'Example line.' });
  s.flight!.asks = [{ ...base, state: 'current' }, ask('loadAtOrigin', 'Load the aircraft at XEXA', 'waiting'), ask(ASK.refresh as PlanAsk['id'], 'Refresh the list', 'waiting')];
  return s;
}
test('E7.19: of three asks the third comes forward from More, and gives way when one is urgent', async () => {
  const s = three(), { page, sent, end } = await openLine(s);
  assert.match(page.text('.wl-sentence__words'), /Connect/);
  openMore(page);
  pressThere('more.asks');
  const rows = [...document.querySelectorAll<HTMLElement>('[data-press="more.bring"]')], third = rows.find((r) => /Refresh the list/.test(r.closest('li, tr, div')!.textContent!))!;
  assert.ok(third, words('[data-press="more.bring"]').join());
  page.click(third);
  await tick();
  assert.match(page.text('.wl-sentence__words'), /^Refresh the list/);
  assert.deepEqual(sent.map(({ url }) => url), [], 'the core is told nothing');
  // The same state again keeps it, an amber ask takes the page back.
  page.update(structuredClone(s));
  assert.match(page.text('.wl-sentence__words'), /^Refresh the list/);
  const amber = structuredClone(s);
  amber.flight!.asks![0].amber = true;
  page.update(amber);
  await tick();
  assert.doesNotMatch(page.text('.wl-sentence__words'), /^Refresh the list/);
  end();
});

test('a name from the catalogue or the core is text on the page, never markup', async () => {
  const s = load('vatsim-connect'), ask = s.flight!.asks!.find((a) => a.id === 'connect')!;
  Object.assign(ask, { said: true, title: '<img src=x onerror=alert(1)>', line: 'Look at <img src=x onerror=alert(1)>.' });
  const { page, end } = await openLine(s);
  assert.equal(document.querySelectorAll('img[src="x"]').length, 0);
  assert.match(page.text('.wl-sentence__words'), /<img src=x/);
  end();
});

test('a controller who wants to talk leaves the ask its words, beside its presses', async () => {
  const [s] = dispatchViews.talks(), { page, end } = await openLine(s);
  const groups = [...document.querySelectorAll<HTMLElement>('.wl-app-shell__ask')];
  assert.equal(groups.length, 2);
  assert.match(groups[0].textContent!, /wants to talk to you/);
  assert.match(groups[1].textContent!, /Paste the callsign and the type/);
  assert.equal(groups[1].querySelectorAll('[data-press="dis.skip"]').length, 1);
  assert.equal(groups[0].querySelectorAll('[data-press^="dis."]').length, 0);
  assert.equal(page.all('.wl-app-shell__side [data-press^="dis."]').length, 0);
  end();
});

test('two countdowns beside each other are two buttons with two spoken names', async () => {
  const [s] = dispatchViews.counts();
  s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 };
  const { page, end } = await openLine(s);
  assert.deepEqual(page.all('button').filter((b) => b.textContent === 'Stop').map((b) => b.getAttribute('aria-label')).sort(), ['Stop: connecting', 'Stop: the step in Pegasus']);
  end();
});

test('what the core refuses of one question keeps the words of all of them', async () => {
  const { page, sent, end } = await openLine(dispatchViews.count()[0]), before = page.text('.wl-app-shell__ask .wl-sentence__words');
  page.click(page.button('Stop: the step in Pegasus'));
  await tick();
  await sent[0].answer({ error: { message: 'It is too late to stop it.', code: 'x' } }, 409);
  assert.match(document.querySelector('.wl-app-shell__said')!.textContent!, /It is too late to stop it\./);
  assert.equal(document.querySelectorAll('.wl-app-shell__ask').length, 2);
  assert.equal(page.text('.wl-app-shell__ask .wl-sentence__words'), before);
  end();
});
