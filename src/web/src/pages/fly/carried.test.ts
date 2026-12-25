// What the flight pages keep of today's, on the page itself: a press that goes out once, the core's words while it is too early, a link, and
// words from outside that stay words.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { calling, droppedOut } from '../../testing/stageViews.ts';
import { twoWarnings } from '../../testing/carriedViews.ts';
import { act, close, createElement, createRoot, document, media, render, source, type Page } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
afterEach(() => { media.phone = false; });
const all = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)];
const list = () => all('.wl-popover .wl-more-list, .wl-bottom-sheet .wl-more-list')[0];
const lead = () => all('.wl-lead-value[data-press="more.value"], .wl-lead-value [data-press="more.value"]')[0];

for (const place of ['pc', 'device'] as const) test(`risk 4: the plan is read once by a press on ${place}, and too early the core's words stand there until the wait is over`, async () => {
  media.phone = place === 'device';
  const s = load('plan-loading'), { page, sent, end } = await openLine(s, { lock: { here: place } }), again = () => list().querySelector<HTMLButtonElement>('[data-press="dis.read"]');
  page.click(lead());
  assert.equal(again()!.textContent!.trim(), 'Read plan again');
  page.click(again()!);
  page.click(again()!);
  await tick();
  assert.deepEqual(sent.map(({ url }) => url), [`/api/flights/${s.flight!.id}/plan/read`]);
  const early = 'SimBrief was asked a moment ago. It can read again at 10:06Z.', times = () => document.body.textContent!.split(early).length - 1, whole = () => all('.wl-sentence').map((e) => e.textContent).join();
  const before = whole();
  await sent[0].answer({ error: { message: early, code: 'too-early' }, waitSeconds: 0.6 }, 409);
  assert.equal(times(), 1, 'said once while the list shows it');
  assert.equal(whole(), before, 'and the sentence of the stage stays');
  assert.ok(!again());
  assert.equal(list().querySelector('[role="status"]')!.textContent, 'SimBrief was asked a moment ago. It can read again at 10:06Z.');
  await new Promise((ok) => setTimeout(ok, 700));
  await tick();
  assert.equal(again()!.disabled, false);
  assert.ok(!/a moment ago/.test(document.body.textContent!), 'it is said no longer than it holds');
  end();
});

test('risk 5: the printed plan is a link in the list of the plan and of the departure, and only an address of the web is one', async () => {
  const s = load('plan-ready'), links = () => all('[data-press="out.ofp"]') as HTMLAnchorElement[];
  for (const [opener, ofp, there] of [['lead', 'https://ofp.example.test/1.pdf', 1], ['foot', 'https://ofp.example.test/1.pdf', 1], ['lead', 'javascript:window.hit=1', 0], ['foot', 'file:///C:/x', 0]] as const) {
    s.flight!.plan!.ofp = ofp;
    const { page, sent, end } = await openLine(s);
    page.click(opener === 'lead' ? lead() : all('[data-press="wx.more"]')[0]);
    assert.deepEqual(links().map((a) => [a.textContent, a.getAttribute('href'), a.target, a.rel]), there ? [['Open the OFP', ofp, '_blank', 'noreferrer']] : [], `${opener} ${ofp}`);
    assert.equal(sent.length, 0);
    end();
  }
});

test('risk 3: markup in a warning, a point or a line of the brief is drawn as text', async () => {
  const bad = '<img src=x onerror="window.hit=1">', s = twoWarnings(load('vatsim-cruise'));
  s.flight!.sector!.warnings[1].near = bad;
  s.flight!.sector!.winds[0].ident = bad;
  const { page, end } = await openLine(s);
  page.click(lead());
  assert.equal(all('img[src="x"]').length, 0);
  assert.equal(list().querySelectorAll('[role="img"][aria-label="caution"]').length, 2, 'the sign of a warning has a name');
  assert.ok(list().textContent!.includes(`near ${bad}`) && list().textContent!.includes(`Wind at ${bad}`));
  end();
});

test('the messages of a controller do not hide what else can be done in the list', async () => {
  const s: Snapshot = droppedOut(calling(load('vatsim-ready'))), { page, end } = await openLine(s);
  page.click(lead());
  assert.ok(['dis.read', 'atc.clear'].every((id) => list().querySelector(`[data-press="${id}"]`)), list().innerHTML.slice(-600));
  end();
});

test('risk 2: the flight time stands between the airports at the stand, as the plan\'s, and on a phone in the list alone', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { page, end } = await openLine(load('plan-loading')), middle = all('.wl-between');
    assert.deepEqual(middle.map((e) => e.textContent), phone ? [] : ['35 min plan']);
    page.click(lead());
    assert.equal(list().querySelector('[data-v="more.flightTime"]')!.textContent, '35 min plan');
    end();
  }
  media.phone = false;
  const s = load('plan-loading');
  s.flight!.plan!.times.landing = null;
  for (const told of [s, load('vatsim-cruise'), load('prepare')]) {
    const { end } = await openLine(told);
    assert.equal(all('.wl-between').length, 0);
    end();
  }
});

type Asks = NonNullable<NonNullable<Snapshot['flight']>['asks']>;
/** The flight as it is, with some of its asks still open, and whether nothing may be raised now. */
const asked = (name: Parameters<typeof load>[0], open: string[], quiet = false) => {
  const s = load(name);
  s.flight!.quiet = quiet;
  s.flight!.asks = s.flight!.asks!.map((a) => (open.includes(a.id) ? { ...a, state: 'current', fact: null, closedAt: null } : a)) as Asks;
  return s;
};
const other = (s: Snapshot) => { s.flight!.id = 'another'; s.flight!.alerts = []; return s; };
const checked = (s: Snapshot) => { s.flight!.checks = [{ id: 'filing', state: 'matches' }] as unknown as NonNullable<Snapshot['flight']>['checks']; return s; };
const cut = (s: Snapshot) => { s.flight!.status = 'interrupted'; return s; };
const FILED = 'Filed on VATSIM as XAMPLE1, 10:00Z', ON = 'Connected as XAMPLE1', SAME = 'Same airports, alternate, level, aircraft and route as the plan.';
const RUNS = 'MSFS 2024 is running wayPoint is connected to it.';
const PLAN = 'Make the plan in SimBrief Plan made 10:00Z, XEXA to XEXB.';
/** One snapshot after the other, and the message after each. */
const told: [what: string, steps: [() => Snapshot, string | null][]][] = [
  ['nothing of what was there as the page opened', [[() => load('vatsim-connected'), null], [() => load('vatsim-connected'), null]]],
  ['connected', [[() => asked('vatsim-connected', ['connect']), null], [() => load('vatsim-connected'), ON]]],
  ['filed, and it is the plan', [[() => asked('vatsim-filed', ['submitFiling']), null], [() => checked(load('vatsim-filed')), `${FILED} ${SAME}`]]],
  ['filed, and it differs', [[() => asked('vatsim-differs', ['submitFiling']), null], [() => load('vatsim-differs'), FILED]]],
  ['in a critical phase the newest waits', [[() => asked('vatsim-climb', ['submitFiling', 'connect'], true), null], [() => asked('vatsim-climb', ['connect'], true), null], [() => asked('vatsim-climb', [], true), null], [() => load('vatsim-climb'), ON]]],
  ['of another flight nothing waits', [[() => asked('vatsim-climb', ['connect'], true), null], [() => asked('vatsim-climb', [], true), null], [() => other(load('vatsim-climb')), null]]],
  ['the sim', [[() => load('started-sim-off'), null], [() => load('connected-no-sample'), RUNS]]],
];
const message = () => all('.wp-toast__content, .wl-toast').map((e) => [...e.querySelectorAll('.wp-toast__title, .wp-toast__body, .wl-toast__text')].map((p) => p.textContent).join(' '))[0] ?? null;

for (const [what, steps] of told) test(`risk 6: what wayPoint saw for itself is told once, as today: ${what}`, async () => {
  const run = async (page: Page) => { const heard = [message()]; for (const [next] of steps.slice(1)) { page.update(next()); await tick(); heard.push(message()); } return heard; };
  const old = render(steps[0][0]()), was = await run(old);
  old.unmount();
  const { page, end } = await openLine(steps[0][0]()), now = await run(page);
  end();
  assert.deepEqual(now, steps.map(([, says]) => says));
  assert.deepEqual(now, was, 'the same as on the page of today');
});

test('risk 6: an interruption drops what waited, and an ask for the sim that was put away tells nothing', async () => {
  let { page, end } = await openLine(asked('vatsim-climb', ['connect'], true));
  page.update(asked('vatsim-climb', [], true));
  page.update(cut(load('vatsim-climb')));
  page.update(load('vatsim-climb'));
  await tick();
  assert.equal(message(), null);
  end();
  ({ page, end } = await openLine(load('started-sim-off')));
  page.click(all('button').find((b) => b.textContent === 'Not this time')!);
  page.update(load('connected-no-sample'));
  await tick();
  assert.equal(message(), null);
  end();
});

test('risk 4: too early and the list closed, the words are in the sentence, once', async () => {
  const early = 'SimBrief was asked a moment ago. It can read again at 10:06Z.', { page, sent, end } = await openLine(load('plan-loading'));
  page.click(lead());
  page.click(list().querySelector<HTMLElement>('[data-press="dis.read"]')!);
  await tick();
  await sent[0].answer({ error: { message: early, code: 'too-early' }, waitSeconds: 60 }, 409);
  page.key('Escape');
  await tick();
  assert.equal(all('.wl-popover').length, 0);
  assert.equal(all('.wl-sentence__words').filter((e) => e.textContent!.includes(early)).length, 1);
  assert.ok(all('.wl-sentence').some((e) => e.textContent!.includes(early)));
  end();
});

test('risk 6: what the sentence of the page says is no message over it', async () => {
  const s = load('vatsim-connected'), said = 'Push back when cleared', now = (fact: string) => { const t = structuredClone(s); t.flight!.asks!.find((a) => a.id === 'connect')!.fact = fact; return t; };
  for (const [fact, heard] of [[said, null], [ON, ON]] as const) {
    const { page, end } = await openLine(asked('vatsim-connected', ['connect']));
    page.update(now(fact));
    await tick();
    assert.ok(all('.wl-sentence').some((e) => e.textContent!.includes(said)));
    assert.equal(message(), heard);
    end();
  }
});

test('risk 6: a page of today that stands there tells it by itself, and a change of page loses none', async () => {
  const { default: FlyPage } = await source('/src/pages/fly/FlyPage.tsx'), { ToastContext } = await source('/src/useToast.ts');
  // Not started and nothing moves: the new page has no drawing for it, so today's stands there.
  const old = (s: Snapshot) => { Object.assign(s.flight!, { start: null, active: false }); return s; }, before = () => asked('vatsim-connected', ['connect']), after = () => load('vatsim-connected');
  for (const [what, first, then, count] of [['today, still today', old(before()), old(after()), 0], ['today, then new', old(before()), after(), 1], ['new, then today', before(), old(after()), 1], ['new, still new', before(), after(), 1]] as const) {
    const told: unknown[] = [], { page, actions, end } = await openLine(first);
    page.unmount();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place), last = { current: null }, front = { ask: null, later: null, bring: () => {}, putAway: () => {} };
    const draw = (s: Snapshot) => act(() => root.render(createElement(ToastContext.Provider, { value: (t: unknown) => told.push(t) }, createElement(FlyPage, { told: s, lost: false, place: 'pc', actions, still: true, nav: null, last, front, today: createElement('p', { id: 'old' }) }))));
    draw(first);
    assert.equal(!!document.querySelector('#old'), what.startsWith('today'), what);
    draw(then);
    assert.equal(told.length, count, what);
    act(() => root.unmount());
    place.remove();
    end();
  }
});
