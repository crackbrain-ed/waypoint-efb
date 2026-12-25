// What the flight pages keep of today's, on the page itself: a press that goes out once, the core's words while it is too early, a link, and
// words from outside that stay words.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { calling, droppedOut } from '../../testing/stageViews.ts';
import { twoWarnings } from '../../testing/carriedViews.ts';
import { close, document, media, render, type Page } from '../../testing/dom.ts';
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
  await sent[0].answer({ error: { message: 'SimBrief was asked a moment ago. It can read again at 10:06Z.', code: 'too-early' }, waitSeconds: 0.4 }, 409);
  assert.ok(!again());
  assert.equal(list().querySelector('[role="status"]')!.textContent, 'SimBrief was asked a moment ago. It can read again at 10:06Z.');
  await new Promise((ok) => setTimeout(ok, 500));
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
