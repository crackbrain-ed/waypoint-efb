// The report's sheet and where it is offered. The link is only read here, never followed.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { ReportFact, ReportKind } from './report.ts';
import type { PlanAsk, Snapshot } from './state.ts';
import { act, clipboard, close, document, render, window, type Options, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

after(close);
const facts: ReportFact[] = JSON.parse(readFileSync(new URL('../../../tests/fixtures/report/facts.json', import.meta.url), 'utf8'));
const tick = () => act(async () => {});
// jsdom follows no link; it would only say so on every press.
window.addEventListener('click', (e: Event) => e.preventDefault());

/** The calls to the core: what was asked for, and the answers. */
function core(read: () => Promise<ReportFact[]> = async () => facts, seen: () => Promise<unknown> = async () => {}) {
  const asked: [ReportKind, boolean][] = [];
  const told: string[] = [];
  return { asked, told, report: { facts: (kind: ReportKind, last: boolean) => { asked.push([kind, last]); return read(); }, crashSeen: () => { told.push('seen'); return seen(); } } };
}

async function about(options: Options) {
  const page = render(load('start-empty'), options);
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Settings')!);
  await tick();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'About')!);
  return page;
}

async function sheet(kind: ReportKind, options: Options = {}) {
  const page = await about({ ...core(), ...options });
  const opener = page.button(kind === 'problem' ? 'Report a problem' : 'Suggest an improvement');
  opener.focus();
  page.click(opener);
  await tick();
  return page;
}

function type(page: Page, selector: string, value: string) {
  const input = page.find<HTMLInputElement>(selector);
  const of = input.tagName === 'TEXTAREA' ? window.HTMLTextAreaElement : window.HTMLInputElement;
  act(() => {
    Object.getOwnPropertyDescriptor(of.prototype, 'value')!.set!.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

const fill = (page: Page, title = 'The booking stops', what = 'Nothing happened.') => { type(page, '#report-title-in', title); type(page, '#report-what', what); };
const SHEET = '.wp-sheet[aria-labelledby="report-title"]';
const filled = (page: Page, within = SHEET) => page.all(`${within} .wp-button--primary`).map((b) => b.textContent);
const actions = (page: Page) => page.all(`${SHEET} .wp-sheet__actions > *`).map((b) => b.textContent);
const notes = (page: Page) => page.all(`${SHEET} .wp-inline-note`).map((n) => n.textContent);
const link = (page: Page) => page.find<HTMLAnchorElement>(`${SHEET} a[target]`);
const read = (page: Page) => Object.fromEntries(new URL(link(page).href).searchParams);
const press = async (page: Page) => { page.click(link(page)); await tick(); };
/** The clipboard is taken away as on a phone over http. */
function noClipboard() {
  const was = Object.getOwnPropertyDescriptor(window.navigator, 'clipboard')!;
  Object.defineProperty(window.navigator, 'clipboard', { value: undefined, configurable: true });
  return () => Object.defineProperty(window.navigator, 'clipboard', was);
}

test('About has the two rows above the links, none filled, and no link to the bare issues', async () => {
  const page = await about(core());
  const card = page.find('.wp-about');
  assert.deepEqual([...card.querySelectorAll('button')].map((b) => b.textContent).slice(-2), ['Report a problem', 'Suggest an improvement']);
  assert.equal(page.all('.wp-about__update').at(-1)!.nextElementSibling!.className, 'wp-about__links');
  assert.deepEqual(page.all('.wp-about__update').at(-1)!.querySelectorAll('.wp-button--primary').length, 0);
  assert.ok(page.all('.wp-about a').every((a) => !/\/issues/.test(a.getAttribute('href')!)));
  assert.match(page.text(), /The version, the source code, whose data wayPoint uses, and where to report a problem\./);
  page.unmount();
});

test('the problem sheet empty: its words, the facts word for word, and nothing to open yet', async () => {
  const calls = core();
  const page = await sheet('problem', calls);
  assert.deepEqual(calls.asked, [['problem', false]]);
  assert.equal(page.text(`${SHEET} h2`), 'Report a problem');
  assert.equal(document.activeElement, page.find(`${SHEET} h2`));
  assert.deepEqual(page.all(`${SHEET} div.wp-field`).map((f) => f.textContent), ['TitleIn a few words', 'What happened', 'What you did beforeOptional']);
  assert.deepEqual(page.all(`${SHEET} .wp-input`).map((i) => (i as HTMLInputElement).maxLength), [100, 1000, 600]);
  assert.match(page.text(`${SHEET} section`), /^Added for youSent word for word\. Remove what you don't want\./);
  assert.deepEqual(page.all(`${SHEET} .wp-list-row__main`).map((r) => [r.children[0].textContent, r.children[1].textContent]), facts.map((f) => [f.name, f.text]));
  assert.ok(page.button('Remove Flight'));
  assert.deepEqual(notes(page), ['You need a GitHub account. Issues are public: anyone can read them.', "A screenshot helps. Drag it into GitHub's page yourself, and check it shows nothing private."]);
  assert.deepEqual(actions(page), ['Open on GitHub', 'Copy the details']);
  assert.ok((page.all(`${SHEET} .wp-sheet__actions button`)[0] as HTMLButtonElement).disabled);
  assert.equal(page.all(`${SHEET} a[target]`).length, 0);
  type(page, '#report-title-in', 'A title');
  type(page, '#report-what', '   ');
  assert.equal(page.all(`${SHEET} a[target]`).length, 0, 'spaces are not text');
  page.unmount();
});

test('the link follows each key, opens in a new window, and a removed fact is in neither link nor copy', async () => {
  clipboard.text = null;
  const page = await sheet('problem');
  fill(page);
  assert.deepEqual(filled(page), ['Open on GitHub']);
  assert.deepEqual([link(page).target, link(page).rel], ['_blank', 'noreferrer']);
  assert.equal(read(page).title, 'The booking stops');
  type(page, '#report-title-in', 'The booking stops!');
  type(page, '#report-did', 'Pressed Dispatch');
  assert.deepEqual([read(page).title, read(page).did], ['The booking stops!', 'Pressed Dispatch']);
  assert.match(read(page).details, /^Flight: vamsysVatsim, prepare, replay$/m);
  page.click(page.button('Remove Flight'));
  assert.equal(document.activeElement, page.button('Remove Step'), 'the focus goes to the next one');
  assert.doesNotMatch(link(page).href, /Flight%3A/);
  page.click(page.button('Copy the details'));
  await tick();
  assert.match(clipboard.text!, /^Title\nThe booking stops!\n[\s\S]*\nStep: /);
  assert.doesNotMatch(clipboard.text!, /Flight:/);
  assert.equal(page.text('.wp-toast__title'), 'Copied');
  page.click(page.button('Put back'));
  assert.match(read(page).details, /^Flight: /m);
  assert.equal(page.all(`${SHEET} button`).filter((b) => b.textContent === 'Put back').length, 0);
  // With the last one gone only Put back is left.
  for (const { name } of facts) page.click(page.button(`Remove ${name}`));
  assert.equal(document.activeElement, page.button('Put back'));
  assert.equal(read(page).details, undefined);
  page.unmount();
});

test('after the press Done is the one filled button, and the sheet says what to do', async () => {
  const page = await sheet('problem');
  fill(page);
  const same = link(page);
  await press(page);
  assert.equal(link(page), same, 'the browser still follows the element that was pressed');
  assert.equal(page.text(`${SHEET} [role="status"]`), 'GitHub opened in your browser. Press Submit there.Nothing there? Copy the details and paste them.');
  assert.deepEqual([actions(page), filled(page)], [['Done', 'Open again', 'Copy the details'], ['Done']]);
  assert.equal(document.activeElement, page.button('Done'));
  page.click(page.button('Done'));
  assert.equal(page.all(SHEET).length, 0);
  assert.equal(document.activeElement, page.button('Report a problem'));
  page.click(page.button('Report a problem'));
  assert.equal(page.find<HTMLInputElement>('#report-title-in').value, '', 'Done ends this report');
  page.unmount();
});

test('too long is said before the press, and the press copies all of it', async () => {
  clipboard.text = null;
  const page = await sheet('problem');
  fill(page, 'A title', 'Нищо не става. '.repeat(60));
  assert.ok(notes(page).includes('Too long for the link. The press copies the details; paste them into Details on GitHub.'));
  assert.equal(page.all('#report-copy').length, 0);
  assert.deepEqual(filled(page), ['Open on GitHub']);
  assert.ok(link(page).href.length <= 2000);
  assert.equal(read(page).details, 'Paste the copied details here.');
  await press(page);
  assert.match(page.text(`${SHEET} [role="status"]`), /Press Submit there\. The details are copied\. Paste them into Details\.Nothing there\?/);
  assert.ok(clipboard.text!.includes('Нищо не става. '.repeat(60).trim()) && clipboard.text!.includes('Log: 09:58:12'));
  assert.deepEqual([filled(page), notes(page)], [['Done'], []]);
  page.unmount();
});

test('without a clipboard the text stands in a box: at once when it is too long, else after the press on Copy', async () => {
  const back = noClipboard();
  const page = await sheet('problem');
  fill(page);
  assert.equal(page.all('#report-copy').length, 0);
  page.click(page.button('Copy the details'));
  await tick();
  const box = page.find<HTMLTextAreaElement>('#report-copy');
  assert.equal(page.text('label[for="report-copy"]'), 'Select all of it and copy.');
  assert.ok(box.readOnly && box.value.startsWith('Title\nThe booking stops'));
  assert.equal(document.activeElement, box);
  assert.deepEqual([box.selectionStart, box.selectionEnd], [0, box.value.length]);
  page.unmount();

  const long = await sheet('problem');
  fill(long, 'A title', 'Нищо не става. '.repeat(60));
  assert.ok(notes(long).includes('Too long for the link. Copy this and paste it into Details on GitHub.'));
  assert.ok(long.find<HTMLTextAreaElement>('#report-copy').value.includes('Log: 09:58:12'));
  assert.equal(document.activeElement === long.find('#report-copy'), false, 'typing is not interrupted');
  await press(long);
  assert.doesNotMatch(long.text(SHEET), /details are copied/);
  assert.equal(long.all('#report-copy').length, 1);
  assert.deepEqual(filled(long), ['Done']);
  long.unmount();
  back();
  // A browser that has one and refuses is the same.
  clipboard.refuse = true;
  const refused = await sheet('problem');
  fill(refused, 'A title', 'Нищо не става. '.repeat(60));
  await press(refused);
  assert.equal(refused.all('#report-copy').length, 1);
  assert.doesNotMatch(refused.text(SHEET), /details are copied/);
  clipboard.refuse = false;
  refused.unmount();
});

test('the idea adds only the version and asks for what it needs', async () => {
  const calls = core(async () => [facts[0]]);
  const page = await sheet('idea', calls);
  assert.deepEqual(calls.asked, [['idea', false]]);
  assert.equal(page.text(`${SHEET} h2`), 'Suggest an improvement');
  assert.deepEqual(page.all(`${SHEET} div.wp-field`).map((f) => f.textContent), ['TitleIn a few words', 'What you would like']);
  fill(page, 'An idea', 'More of it');
  assert.deepEqual(read(page), { template: 'idea.yml', title: 'An idea', wanted: 'More of it', details: 'wayPoint: 1.0.8 (installer)' });
  page.unmount();
});

test('while it reads, and when it can not, the sheet says so and still works', async () => {
  const waits = await sheet('problem', core(() => new Promise(() => {})));
  assert.equal(waits.text(`${SHEET} section`), 'Added for youReading the details…');
  fill(waits);
  assert.equal(read(waits).what, 'Nothing happened.');
  waits.unmount();
  const page = await sheet('problem', core(() => Promise.reject(new Error('off'))));
  assert.equal(page.text(`${SHEET} section`), "Added for youwayPoint can't read its details now. You can still report.");
  fill(page);
  assert.deepEqual([read(page).details, filled(page)], [undefined, ['Open on GitHub']]);
  page.unmount();
});

test('facts that come after the press are not sent unseen', async () => {
  clipboard.text = null;
  let answer = (_: ReportFact[]) => {};
  const page = await sheet('problem', core(() => new Promise((ok) => { answer = ok; })));
  fill(page);
  await press(page);
  await act(async () => answer(facts));
  assert.equal(read(page).details, undefined);
  page.click(page.button('Copy the details'));
  await tick();
  assert.equal(clipboard.text, 'Title\nThe booking stops\n\nWhat happened\nNothing happened.');
  page.unmount();
});

test('Escape, the X and a press beside it close the sheet and keep what was typed; the facts are read again', async () => {
  const calls = core();
  const page = await sheet('problem', calls);
  fill(page);
  page.click(page.button('Remove Flight'));
  const closings = [() => act(() => { page.find('#report-what').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); }),
    () => page.click(page.button('Close the report')), () => page.click('.wp-dialog-backdrop')];
  for (const [i, shut] of closings.entries()) {
    assert.ok(page.find('.wp-app').hasAttribute('inert'), 'the page behind takes no focus');
    shut();
    assert.equal(page.all(SHEET).length, 0);
    assert.equal(page.find('.wp-app').hasAttribute('inert'), false);
    assert.equal(document.activeElement, page.button('Report a problem'));
    page.click(page.button('Report a problem'));
    await tick();
    assert.equal(page.find<HTMLInputElement>('#report-title-in').value, 'The booking stops');
    assert.equal(page.all(`${SHEET} .wp-list-row`).length, facts.length - 1);
    assert.equal(calls.asked.length, i + 2);
  }
  page.unmount();
});

test('a step that failed offers the report just before the way on without it, and no other step does', () => {
  const item = (name: string, ask: Partial<PlanAsk> = {}) => {
    // As the core's dispatch has it: the run stands held for its step.
    const s = load(name);
    s.flight!.starting ??= { ...load('starting-held-booking').flight!.starting!, heldFor: /submit/.test(name) ? 'filing' : 'booking' };
    for (const a of s.flight!.asks!.filter((a) => a.state !== 'seen').slice(0, 1)) Object.assign(a, ask);
    const page = render(s, core());
    const ways = page.all('.fx-ways button').find((b) => b.textContent!.trim() === 'Other ways');
    if (ways) page.click(ways);
    const items = page.all('#ask-ways button').map((b) => b.textContent);
    const all = page.all('.fx-pass--run button').map((b) => b.textContent);
    const one = filled(page, '.wp-app').length;
    page.unmount();
    return { items, offered: all.includes('Report a problem'), one };
  };
  const stopped = item('vamsys-window-stopped');
  assert.equal(stopped.items.at(-2), 'Report a problem');
  assert.ok(stopped.items.length >= 3 && stopped.one === 1, JSON.stringify(stopped));
  assert.deepEqual(item('starting-sim-admin').items, ['Report a problem', 'Not this time']);
  // At wayPoint's own limit nothing is to be pressed, so nothing is filled.
  for (const [ask, want] of [[{ stalled: true }, 1], [{ canRetry: true }, 1], [{ window: 'limited' }, 0]] as [Partial<PlanAsk>, number][]) {
    const { offered, one } = item('vatsim-submit', ask);
    assert.deepEqual([offered, one], [true, want], JSON.stringify(ask));
  }
  for (const name of ['vamsys-window-working', 'vamsys-book', 'vatsim-submit', 'starting-waits-sim']) assert.equal(item(name).offered, false, name);
});

test('Start offers the report beside its own press, beside the sim alone, and with nothing asked', () => {
  const presses = (name: string, change: (s: Snapshot) => void) => {
    const s = load(name);
    change(s);
    const page = render(s, core());
    const ways = page.all('.fx-step__open .fx-ways button').find((b) => b.textContent!.trim() === 'Other ways');
    if (ways) page.click(ways);
    const said = [filled(page, '.wp-app'), page.all('.fx-step__do button:not(.wp-button--primary)').map((b) => b.textContent!.trim())];
    page.unmount();
    return said;
  };
  assert.deepEqual(presses('starting-held-skipped', (s) => {
    const run = s.flight!.starting!;
    run.tools[0].state = 'didntStart';
    Object.assign(run, { live: false, missing: [run.tools[0].id] });
  }), [['Start the apps anyway'], ['Report a problem']]);
  assert.deepEqual(presses('starting-sim-admin', (s) => { s.flight!.asks = []; }), [[], ['Report a problem']]);
  assert.deepEqual(presses('starting-sim-admin', (s) => {
    s.flight!.asks = [];
    s.flight!.starting!.coversSim = false;
    s.sim.state = 'off';
  }), [[], ['Other ways', 'Report a problem', 'Not this time']]);
});

test('from a step the sheet opens over the run, and the focus comes back to Other ways', async () => {
  const calls = core();
  const page = render(load('starting-sim-admin'), calls);
  page.click(page.button('Other ways'));
  page.button('Report a problem').focus();
  page.click(page.button('Report a problem'));
  await tick();
  assert.deepEqual(calls.asked, [['problem', false]]);
  assert.deepEqual(page.planned, [], 'the run is not touched');
  page.click(page.button('Close the report'));
  assert.equal(document.activeElement!.textContent!.trim(), 'Other ways');
  page.unmount();
});

const crashed = (name: string): Snapshot => ({ ...load(name), crashedLastTime: true });
const LINE = 'wayPoint stopped unexpectedly last time.';

test('after a crash Fly has one quiet line, with no flight open only, and each press takes it away', async () => {
  for (const [words, sheets] of [['Report it', 1], ['Not now', 0]] as const) {
    const calls = core();
    const page = render(crashed('start-empty'), calls);
    const line = page.all('.wp-banner').find((b) => b.textContent!.includes(LINE))!;
    assert.deepEqual([line.dataset.tone ?? 'neutral', [...line.querySelectorAll('button')].map((b) => b.textContent)], ['neutral', ['Report it', 'Not now']]);
    assert.equal(line.querySelectorAll('.wp-button--primary').length, 0);
    page.click(page.button(words));
    await tick();
    assert.deepEqual([calls.told, page.all(SHEET).length, calls.asked], [['seen'], sheets, sheets ? [['problem', true]] : []]);
    assert.doesNotMatch(page.text(), new RegExp(LINE));
    page.unmount();
  }
  const other = render(crashed('prepare'), core());
  assert.doesNotMatch(other.text(), new RegExp(LINE));
  other.update(load('start-empty'));
  assert.doesNotMatch(other.text(), new RegExp(LINE));
  other.unmount();
});

test('the report of a crash keeps that run while it is kept, until Done', async () => {
  const calls = core();
  const page = render(crashed('start-empty'), calls);
  page.click(page.button('Report it'));
  await tick();
  fill(page);
  page.click(page.button('Close the report'));
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Settings')!);
  await tick();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'About')!);
  const again = async () => { page.click(page.button('Report a problem')); await tick(); };
  await again();
  assert.equal(page.find<HTMLInputElement>('#report-title-in').value, 'The booking stops');
  await press(page);
  page.click(page.button('Done'));
  await again();
  assert.deepEqual(calls.asked, [['problem', true], ['problem', true], ['problem', false]]);
  page.unmount();
});

test('a page left open says the next crash too', async () => {
  const page = render(crashed('start-empty'), core());
  page.click(page.button('Not now'));
  await tick();
  page.update(crashed('start-empty'));
  assert.doesNotMatch(page.text(), new RegExp(LINE));
  page.update(load('start-empty'));
  page.update(crashed('start-empty'));
  assert.match(page.text(), new RegExp(LINE));
  page.unmount();
});

test('an answer that did not arrive is asked for again', async () => {
  const page = render(crashed('start-empty'), core(undefined, () => Promise.reject(new Error('off'))));
  page.click(page.button('Not now'));
  await tick();
  assert.match(page.text(), new RegExp(LINE));
  page.unmount();
});

test('the lock closes the sheet, and what was typed is there after it', async () => {
  const lock = { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0 };
  const page = await sheet('problem', { lock });
  fill(page);
  page.update(load('start-empty'), false, { ...lock, locked: true });
  assert.equal(page.all(SHEET).length, 0);
  page.update(load('start-empty'), false, lock);
  await tick();
  assert.equal(page.find<HTMLInputElement>('#report-title-in').value, 'The booking stops');
  page.unmount();
});
