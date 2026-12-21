// One status, said once (1.0.11, N2): a check mark is the word "done". Beside a check there is no "Done"; where the word
// goes, a screen reader still hears it (X28).
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { chainProgress, type ChainStep } from './flyModel.ts';
import { act, close, createElement, createRoot, document, render, source, type Page } from './testing/dom.ts';
import { doneTwice } from './testing/oneStatus.ts';
import { load, type Name } from './testing/snapshots.ts';

after(close);

/** What the eye reads: the text without the words kept for a screen reader. */
const seen = (el: Element) => {
  const copy = el.cloneNode(true) as Element;
  for (const hidden of copy.querySelectorAll('.wp-visually-hidden')) hidden.remove();
  return (copy.textContent ?? '').trim();
};
/** What a screen reader gets: the text, hidden words included, and the labels. */
const heard = (el: Element) => [el.textContent, ...[el, ...el.querySelectorAll('[aria-label]')].map((e) => e.getAttribute('aria-label'))].filter(Boolean).join(' ');
const marks = (el: Element) => [...el.querySelectorAll('use')].map((u) => u.getAttribute('href'));
const closedItem = (page: Page, state: string) => {
  const items = page.all('.wp-ask-queue__item[data-state="closed"]');
  const titles = askQueue(load('vamsys-pegasus-start'), null).items.filter((i) => i.ask?.state === state).map((i) => i.title);
  return items.find((i) => titles.includes(i.querySelector('.wp-ask-queue__title')!.textContent!))!;
};

test('N2.1, X28: a done service on the open leg has the full bar and the check, no "Done"; the picture still says it', () => {
  const page = render(load('plan-ready'));
  const done = page.all('.ol-sv[data-state="done"]');
  assert.ok(done.length > 0);
  for (const row of done) {
    assert.ok(row.querySelector('rect.ol-g-done'), 'the full bar');
    assert.deepEqual(marks(row).filter((m) => m === '#i-check'), ['#i-check']);
    assert.doesNotMatch(row.textContent!, /Done/);
  }
  const label = page.find('.ol-instr__svg').getAttribute('aria-label')!;
  for (const row of done) assert.match(label, new RegExp(`${row.querySelector('text')!.textContent}: done\\.`, 'i'));
  page.unmount();
});

test('N2.1: a closed ask in the list says its time, not "Done" again', () => {
  const s = load('vamsys-pegasus-start');
  const when = Object.fromEntries(askQueue(s, null).items.filter((i) => i.state === 'closed').map((i) => [i.ask!.state, i.when]));
  assert.deepEqual(when, { seen: 'Seen by wayPoint 10:00Z', done: '10:00Z' });
  const skipped = askQueue(load('starting-held-skipped'), null).items.filter((i) => i.ask?.state === 'skipped');
  assert.deepEqual(skipped.map((i) => i.when), ['10:00Z']);
});

test('N2.1, N2.2, X28: done and seen in the list are the check alone, and a screen reader hears "Done"', () => {
  const page = render(load('vamsys-pegasus-start'));
  for (const state of ['done', 'seen']) {
    const item = closedItem(page, state);
    const cell = item.querySelector('.wp-ask-queue__close')!;
    assert.deepEqual(marks(cell), ['#i-ok'], state);
    assert.equal(seen(cell), '', state);
    assert.match(heard(cell), /\bDone\b/, state);
    assert.equal(seen(item.querySelector('.wp-ask-queue__when')!), state === 'done' ? '10:00Z' : 'Seen by wayPoint 10:00Z');
  }
  page.unmount();
});

test('N2.1, X28: a skipped ask in the list is its time, and the skipped mark with "Skipped"', () => {
  const page = render(load('starting-held-skipped'));
  const item = page.all('.wp-ask-queue__item[data-state="closed"]').find((i) => i.querySelector('use[href="#i-skipped"]'))!;
  assert.equal(seen(item.querySelector('.wp-ask-queue__when')!), '10:00Z');
  assert.equal(seen(item.querySelector('.wp-ask-queue__close')!), 'Skipped');
  page.unmount();
});

test('N2.1, N2.2, X28: in the flight record a done ask is the check and its time, and a screen reader hears "Done"', () => {
  const page = render(load('vamsys-pegasus-start'));
  const done = page.find('.wp-stage--ask[data-ask="done"]');
  assert.deepEqual(marks(done), ['#i-ok']);
  assert.equal(seen(done.querySelector('.wp-stage__fact')!), '10:00Z');
  assert.doesNotMatch(seen(done), /Done/);
  assert.match(heard(done.querySelector('.wp-stage__marker')!), /\bDone\b/);
  // "Seen by wayPoint" says more than the check: it stays.
  for (const row of page.all('.wp-stage--ask[data-ask="seen"]')) assert.match(seen(row.querySelector('.wp-stage__fact')!), /^Seen by wayPoint: .* · 10:00Z$/);
  page.unmount();
});

test('N2.1: Dispatch\'s Plan step done without a plan read has no word; "Plan read" stays', () => {
  const s = load('vamsys-pegasus-start');
  const plan = () => chainProgress(s, '').find((c) => c.id === 'plan');
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', 'Plan read']);
  s.flight!.plan = null;
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', '']);
});

test('N2.2, X28: in the chain a check with no word beside it carries "Done" for a screen reader; one with a fact does not repeat it', async () => {
  const { Chain } = await source('/src/components/StartScreen.tsx');
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  const steps: ChainStep[] = [
    { id: 'book', name: 'Book', tool: 'Booked', state: 'done' },
    { id: 'plan', name: 'Plan', tool: '', state: 'done' },
    { id: 'file', name: 'File', tool: 'VATSIM', state: 'waiting' },
  ];
  act(() => root.render(createElement(Chain, { steps })));
  const [book, plan] = [...host.querySelectorAll('.fx-chain > li')];
  assert.deepEqual([seen(book), heard(book.querySelector('.fx-chain__mark')!)], ['BookBooked', '']);
  assert.equal(seen(plan), 'Plan');
  assert.match(heard(plan.querySelector('.fx-chain__mark')!), /\bDone\b/);
  assert.deepEqual(doneTwice(host), []);
  act(() => root.unmount());
  host.remove();
});

test('N2.4: the check for a check beside "Done" finds one, and passes a press named Done', () => {
  const host = document.createElement('div');
  host.innerHTML = '<ul><li><span><svg class="wp-icon"><use href="#i-ok"></use></svg>Done</span></li>'
    + '<li><button><svg class="wp-icon"><use href="#i-check"></use></svg>Done</button></li>'
    + '<li><span><svg class="wp-icon"><use href="#i-ok"></use></svg><span class="wp-visually-hidden">Done</span></span> 21:52Z</li></ul>'
    + '<svg><g class="ol-sv"><use href="#i-check"></use><text>Done</text></g></svg>';
  assert.equal(doneTwice(host).length, 2);
});

test('N2.4: no recorded flight draws a check beside "Done", anywhere on the page', () => {
  const names = readdirSync(new URL('../../../tests/fixtures/snapshots', import.meta.url)).filter((f) => f.endsWith('.json')).map((f) => f.replace(/\.json$/, '') as Name);
  assert.ok(names.length > 50);
  for (const name of names) {
    const page = render(load(name));
    assert.deepEqual(doneTwice(page.app), [], name);
    page.unmount();
  }
});
