import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { banned } from './testing/banned.ts';
import { notDesigned, wordsDiffer, type NotDesigned } from './testing/notDesigned.ts';
import { someApproaches } from './testing/approaches.ts';
import { compare, frame, type Regions } from './testing/skeleton.ts';
import { closingNames, load as recorded, loadDebrief, loadInsights, loadSetup, names, pegasusNames, planNames, startNames, vamsysNames, vatsimNames, type Name } from './testing/snapshots.ts';

after(close);

/** The frames draw the apps once MSFS has loaded; what is said while it loads is tested in startingRun.test.ts. */
function load(name: Name) {
  const snapshot = recorded(name);
  delete snapshot.sim.loading;
  return snapshot;
}

const used = new Set<NotDesigned>();
const nav = '.wp-app__nav';
const header = '.wp-app__header';
const strip = '.wp-app__line';
const board = '.wp-app__main';
const side = '.wp-app__side';
const bar = '.wp-app__bar';
const sheet = '.wp-sheet';
const main = '.wp-app__main';

/** Which frame each region of each state is drawn from. */
const states: [name: Name, frames: Record<string, (string | Regions)[]>][] = [
  ['prepare', { '04 f36': [nav, header, strip, board, side, bar, sheet] }],
  ['started-sim-off', { '04 f36': [nav, header, strip, board, side], '04 f17': [bar] }],
  ['taxi-out', { '05 f1': [board, bar], '06 f15': [strip] }],
  ['climb-by-itself', { '06 f16': [header, strip, board, bar, '.wp-app__banner'] }],
  ['climb', { '06 f15': [header, strip, board, bar] }],
  ['cruise', { '06 f15': [header, strip, board, bar] }],
  ['descent', { '06 f15': [header, strip, board, bar] }],
  ['approach', { '06 f15': [header, strip, board, bar] }],
  ['taxi-in', { '05 f7': [board, bar], '06 f15': [strip] }],
  ['on-stand', { '05 f8': [board, bar], '06 f15': [strip] }],
  ['sim-silent', { '06 f1': [header, strip, board, side, bar, '.wp-app__banner'] }],
  ['interrupted-sim-closed', { '06 f2': [header, strip, '.wp-dialog', sheet] }],
  ['resume-waiting', { '06 f3': [header, board, bar] }],
];

function check(page: Page, what: string, frames: Record<string, (string | Regions)[]>) {
  // Every state set beside a frame, the setup pages among them: none may carry the frame's own data.
  assert.equal(page.app.textContent!.match(banned)?.[0], undefined, what);
  for (const [id, regions] of Object.entries(frames)) {
    for (const region of regions) {
      // The toast stands beside the page, over each of them.
      const [drawn, designed] = compare(region === '.wp-toast-viewport' ? page.app.parentElement! : page.app, id, region, used);
      assert.equal(drawn, designed, `${what} against ${id}, ${region}`);
    }
  }
}

for (const [name, frames] of states) {
  test(`${name} has the structure of its frames`, () => {
    const page = render(load(name));
    check(page, name, frames);
    page.unmount();
  });
}

test('the toast after the sim connects has the structure of 04 frame 16', () => {
  const page = render(load('started-sim-off'));
  page.update(load('connected-no-sample'));
  check(page, 'toast', { '04 f16': ['.wp-toast-viewport'] });
  page.unmount();
});

async function debriefPage(name: 'example' | 'cant-tell' | 'scored' | 'first') {
  const debrief = loadDebrief(name);
  const snapshot = load('on-stand');
  snapshot.flight!.id = debrief.id;
  const page = render(snapshot, { debrief: async () => debrief });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  return page;
}

/** A panel of the debrief, by where it stands on the page and in the frame. */
const panel = (page: string, design: string): Regions => [page, design];

for (const name of ['example', 'cant-tell'] as const) {
  test(`the ${name} debrief has the structure of 11`, async () => {
    const page = await debriefPage(name);
    // With no samples and no typed route the frame has nothing like the chart, its departure or the two tops.
    const profile = (part = '') => panel(`[aria-labelledby="profile-title"]${part}`, `[aria-labelledby="f5-pr"]${part}`);
    check(page, name, {
      '11 f1': [nav, header, '.wp-debrief-head', bar],
      // Without a rate there is no line under it.
      [name === 'example' ? '11 f3' : '11 f3 cant-tell']: [panel('[aria-labelledby="touchdown-title"]', '[aria-labelledby="f3-td"]')],
      '11 f5': [
        ...(name === 'example' ? [profile()] : [profile(' .wp-panel__head'), profile(' .wp-profile__cap--arr')]),
        // No typed route, so no evening: the fuel panel stands alone.
        name === 'example' ? panel('.wp-page__row--wide', '.wp-page__row--wide')
          : panel('.wp-page__row--wide > section:first-child', '.wp-page__row--wide > section:first-child'),
      ],
    });
    page.unmount();
  });
}

const titled = (page: string, design: string): Regions => [`[aria-labelledby="${page}-title"]`, `[aria-labelledby="${design}"]`];

test('the scored debrief has the structure of 11 frames 2, 3, 4 and 8', async () => {
  const page = await debriefPage('scored');
  check(page, 'scored', {
    // Ids of their own, so that what one score leaves out does not hide a fault in the other.
    '11 f2 landing': [titled('landing', 'f2-ls-t')],
    '11 f2 flight': [titled('flight', 'f2-fs-t')],
    '11 f8 landing': [titled('landing', 'f8-ls-t')],
    '11 f8 flight': [titled('flight', 'f8-fs-t')],
    '11 f3 notes': [['.wp-page__row + .wp-page__row', '.wp-page__row']],
    '11 f3 scored': [titled('touchdown', 'f3-td')],
    '11 f4': [titled('approach', 'f4-ap')],
  });
  page.unmount();
});

test('the first flight\'s debrief has the structure of 11 frame 6', async () => {
  const page = await debriefPage('first');
  check(page, 'first', { '11 f6': [titled('first', 'f6-first'), titled('landing', 'f6-ls-t'), '.wp-page__stack'] });
  page.unmount();
});

test('the confirm has the structure of 06 frame 5', () => {
  const page = render(load('interrupted-sim-closed'));
  page.click(page.button('End as incomplete…'));
  const [drawn, designed] = compare(page.app, '06 f5', '.wp-dialog', used);
  assert.equal(drawn, designed);
  page.unmount();
});

/** The flight with a plan. "04 f9 plan" is frame 9 with the differences listed for a planned flight. */
const planStates: [name: Name, frames: Record<string, (string | Regions)[]>][] = [
  ['plan-make', { '04 f35 plan': [header, strip, board, side, bar, sheet] }],
  // The bar of 04 f8 is statement 58's quiet line (step5m/pegasus): not compared.
  ['plan-picked', { '04 f8 plan': [header, strip, board, side, sheet] }],
  ['plan-differs', { '04 f9 plan': [header, strip, board, bar, sheet] }],
  ['plan-load-ask', { '04 f17 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-wrong-airport', { '04 f18 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-loading', { '04 f23 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-ready', { '04 f29 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-taxi-out', { '05 f1 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-climb', { '05 f2 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-cruise', { '05 f3 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-descent', { '05 f5 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-approach', { '05 f6 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-taxi-in', { '05 f7 plan': [header, strip, board, side, bar, sheet] }],
  ['plan-on-stand', { '05 f8 plan': [header, strip, board, side, bar, sheet] }],
];

for (const [name, frames] of planStates) {
  test(`${name} has the structure of its frames`, () => {
    const page = render(load(name));
    check(page, name, frames);
    page.unmount();
  });
}

const tick = () => act(async () => {});

/** The wizard, walked to the step the frame shows. */
const steps: [setup: Parameters<typeof loadSetup>[0], frame: string, presses: number, airlineOpen?: boolean, vatsimSkipped?: boolean][] = [
  ['welcome', '01 f1', 0], ['scenarios', '01 f2', 1], ['vatsim-found', '01 f3', 2], ['vamsys-identifier', '01 f4', 3],
  ['vamsys-identifier-skipped', '01 f5', 3, true], ['vamsys-done', '01 f10', 5], ['vamsys-done', '01 f11', 5, false, true],
];

// Frame 5 skips the VATSIM ID and leaves the airline field open.
for (const [setup, id, presses, airlineOpen, vatsimSkipped] of steps) {
  test(`first run "${setup}" has the structure of ${id}`, async () => {
    const snapshot = load('start-empty');
    snapshot.setup!.stored = false;
    const view = loadSetup(setup);
    if (airlineOpen) view.airline = 'none';
    if (vatsimSkipped) { view.vatsim = 'skipped'; view.vatsimId = null; }
    const page = render(snapshot, { setup: view, history: async () => historyState });
    await tick();
    for (let i = 0; i < presses; i++) {
      page.click(page.button(i === 0 ? 'Set up' : 'Continue'));
      await tick();
    }
    check(page, setup, { [id]: ['.wp-wizard__head', '.wp-wizard__body', '.wp-wizard__actions'] });
    page.unmount();
  });
}

test('the parts listed as worded differently do differ', async () => {
  const words = (part: Element) => [part.textContent, part.getAttribute('type'), part.getAttribute('placeholder'), part.getAttribute('aria-label')].join('|');
  for (const entry of wordsDiffer) {
    for (const id of entry.frames) {
      const [setup, , presses, airlineOpen, vatsimSkipped] = steps.find((step) => step[1] === id)!;
      const snapshot = load('start-empty');
      snapshot.setup!.stored = false;
      const view = loadSetup(setup);
      if (airlineOpen) view.airline = 'none';
      if (vatsimSkipped) { view.vatsim = 'skipped'; view.vatsimId = null; }
      const page = render(snapshot, { setup: view, history: async () => historyState });
      await tick();
      for (let i = 0; i < presses; i++) {
        page.click(page.button(i === 0 ? 'Set up' : 'Continue'));
        await tick();
      }
      const drawn = page.app.querySelector(entry.selector);
      const designed = frame(id).querySelector(entry.selector);
      assert.ok(drawn && designed, `${id} ${entry.selector}`);
      for (const part of entry.parts) {
        const [a, b] = [drawn, designed].map((root) => (part === '' ? root : root.querySelector(part)));
        assert.ok(a && b, `${id} ${entry.selector} ${part} is on both sides`);
        assert.notEqual(words(a), words(b), `${id} ${entry.selector} ${part} reads the same as the frame`);
      }
      page.unmount();
    }
  }
});

test('the debrief of a planned flight has the structure of 11', async () => {
  const debrief = loadDebrief('example-plan');
  const snapshot = load('plan-on-stand');
  snapshot.flight!.id = debrief.id;
  const page = render(snapshot, { debrief: async () => debrief });
  page.click(page.button('Open debrief'));
  await tick();
  check(page, 'example-plan', {
    '11 f1 plan': [nav, header, '.wp-debrief-head', bar],
    '11 f3 plan': [panel('[aria-labelledby="touchdown-title"]', '[aria-labelledby="f3-td"]')],
    '11 f5 plan': [
      panel('[aria-labelledby="profile-title"]', '[aria-labelledby="f5-pr"]'),
      panel('.wp-page__row--wide', '.wp-page__row--wide'),
    ],
  });
  page.unmount();
});

/** States that are reached by a press on the page. */
const opened: [what: string, name: Name, press: string, frames: Record<string, (string | Regions)[]>][] = [
  ['the tools sheet', 'plan-picked', '.wp-tool-strip', { '04 f14 plan': [side] }],
  ['the ask queue', 'plan-make', '.wp-ask__later > button', { '04 f30 plan': ['.wp-ask-queue', '.wp-ask-queue__item[data-state="current"]', '.wp-ask-queue__item[data-state="later"]'] }],
  ['the flight record', 'plan-ready', '.wp-profile__record', { '04 f31 plan': [sheet] }],
  ['how a vital was measured', 'plan-cruise', '.wp-now-band > .wp-vital:nth-of-type(2) .wp-vital__main',
    { '05 f9 plan': [['.wp-now-band > .wp-vital:nth-of-type(2)', '.wp-now-band > .wp-vital:nth-of-type(2)']] }],
];

for (const [what, name, press, frames] of opened) {
  test(`${what} has the structure of its frame`, () => {
    const page = render(load(name));
    page.click(page.find(press));
    check(page, what, frames);
    page.unmount();
  });
}

const shell = (app: Element) => [...app.children]
  .filter((child) => !child.matches('.wp-dialog-backdrop, .wp-dialog, .wp-toast-viewport, .wp-app__banner'))
  .map((child) => [child.localName, ...[...child.classList].sort()].join('.'));

/** 13-organisation: the bar stands right under the header, where the frames draw it last. */
function underHeader(parts: string[]) {
  const last = parts.filter((part) => part.includes('wp-app__bar'));
  const rest = parts.filter((part) => !part.includes('wp-app__bar'));
  const at = rest.findIndex((part) => part.includes('wp-app__header')) + 1;
  return [...rest.slice(0, at), ...last, ...rest.slice(at)];
}

/** The parts that only the SimBrief and VATSIM flight draws, each beside its frame. */
const online: [name: Name, id: string, regions: (string | Regions)[]][] = [
  ['vatsim-make-plan', '04 f32 vatsim', ['.wp-ask__body', '.wp-ask__actions']],
  ['vatsim-differs', '04 f11 vatsim', ['.wp-differ']],
  ['vatsim-briefing', '04 f24 vatsim', ['.wp-briefing__head', '.wp-briefing__rwy-text', ['.wp-briefing__facts > div', '.wp-briefing__facts > div:last-child'], '.wp-briefing__online']],
  ['vatsim-briefing-no-atis', '04 f25 vatsim', ['.wp-briefing__head', '.wp-briefing__rwy-text']],
  ['vatsim-connect', '04 f27 vatsim', ['.wp-ask__body', '.wp-ask__actions']],
  // The disconnect ask is drawn as the connect ask is.
  ['vatsim-disconnect', '04 f27 disconnect', ['.wp-ask__body', '.wp-ask__actions']],
  // The airline flight's asks: the booking, the filing and the two Pegasus asks.
  ['vamsys-book', '04 f1 vamsys', ['.wp-ask']],
  // Frame 20 draws the calm ask beside the escalated one; the second is the page's.
  ['vamsys-pegasus-amber', '04 f20 vamsys', [['.wp-ask__body', '.wp-ask[data-tone="warning"] .wp-ask__body'], ['.wp-ask__actions', '.wp-ask[data-tone="warning"] .wp-ask__actions']]],
];

/**
 * Owner statement 58 redrew these frames: wayPoint files on VATSIM and starts the flight in Pegasus by itself, so the
 * bar holds one quiet line and no ask. That is step5m/pegasus, not step 6j; the page keeps its asks until then. The test
 * pins the reason: each frame still draws no ask, so it is told when a later round draws one again.
 */
const statement58 = ['04 f33 vatsim', '04 f7 vamsys', '04 f19 vamsys', '04 f8 plan'];
test('the frames of statement 58 draw a quiet line where the page still has its ask', () => {
  for (const id of statement58) assert.equal(frame(id).querySelector('.wp-app__bar .wp-ask'), null, id);
});

/** The planning ask with the values the sim and the plan give. */
const passed: [name: Name, id: string][] = [
  ['vatsim-make-plan-values', '04 f32 values'],
  ['plan-make-values', '04 f35 values'],
  ['plan-differs', '04 f35 picked'],
];

for (const [name, id] of passed) {
  test(`the ask of ${name} has the structure of ${id}`, () => {
    const page = render(load(name));
    check(page, name, { [id]: ['.wp-ask__body', '.wp-ask__actions'] });
    page.unmount();
  });
}

for (const [name, id, regions] of online) {
  test(`the new parts of ${name} have the structure of ${id}`, () => {
    const page = render(load(name));
    check(page, name, { [id]: regions });
    page.unmount();
  });
}

/** The whole screens of the SimBrief and VATSIM flight, where its own parts sit among the others. */
const flying: typeof states = [
  ['vatsim-filed', { '04 f10 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-connected', { '04 f26 vatsim': [header] }],
  ['vatsim-ready', { '04 f29 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-taxi-out', { '05 f1 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-cruise', { '05 f3 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-descent', { '05 f5 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-approach', { '05 f6 vatsim': [header, strip, board, side, bar, sheet] }],
  ['vatsim-on-stand', { '05 f8 vatsim': [header, strip, board, side, bar, sheet] }],
];

for (const [name, frames] of flying) {
  test(`${name} has the structure of its frames`, () => {
    const snapshot = load(name);
    // The ATC rows and "Step away" of 1.0.6 are newer than the frames.
    delete snapshot.flight!.atc;
    delete snapshot.flight!.canStepAway;
    const page = render(snapshot);
    check(page, name, frames);
    page.unmount();
  });
}

const flyingOpened: typeof opened = [
  ['the tools sheet with vPilot', 'vatsim-ready', '.wp-tool-strip', { '04 f14 vatsim': [side] }],
  ['the ask queue of an online flight', 'vatsim-make-plan', '.wp-ask__later > button', { '04 f30 vatsim': ['.wp-ask-queue'] }],
  ['the flight record of an online flight', 'vatsim-ready', '.wp-profile__record', { '04 f31 vatsim': [sheet] }],
  ['how the ATIS runway was measured', 'vatsim-taxi-out', '.wp-now-band > .wp-vital:nth-of-type(1) .wp-vital__main',
    { '05 f9 vatsim': [['.wp-now-band > .wp-vital:nth-of-type(1)', '.wp-now-band > .wp-vital:nth-of-type(2)']] }],
];

for (const [what, name, press, frames] of flyingOpened) {
  test(`${what} has the structure of its frame`, () => {
    const page = render(load(name));
    page.click(page.find(press));
    check(page, what, frames);
    page.unmount();
  });
}

test('the debrief of an online flight has the structure of 11 frame 1', async () => {
  const debrief = loadDebrief('example-vatsim');
  const snapshot = load('vatsim-on-stand');
  snapshot.flight!.id = debrief.id;
  const page = render(snapshot, { debrief: async () => debrief });
  page.click(page.button('Open debrief'));
  await tick();
  check(page, 'example-vatsim', { '11 f1 vatsim': [nav, header, '.wp-debrief-head', bar] });
  page.unmount();
});

test('a briefing with nobody online says so as frame 25 does', () => {
  const snapshot = load('vatsim-briefing-no-atis');
  snapshot.flight!.network!.departure!.online = [];
  const page = render(snapshot);
  check(page, 'nobody online', { '04 f25 vatsim': ['.wp-briefing__online'] });
  page.unmount();
});

test('every state has the shell of the design in its order, also when the stage is unknown', () => {
  for (const name of names) {
    const page = render(load(name));
    assert.deepEqual(shell(page.app), underHeader(shell(frame('04 f36'))), name);
    page.unmount();
  }
});

test('Fly without a flight and the debrief have the shell of the debrief\'s frame', async () => {
  for (const name of startNames) {
    const page = render(load(name));
    // Fly is the boarding pass of proposal C (step 6n): Dispatch is on the pass's stub, not in a bar.
    assert.deepEqual(shell(page.app), underHeader(shell(frame('11 f1'))).filter((part) => !part.startsWith('footer.wp-action-bar')), name);
    page.unmount();
  }
  const page = await debriefPage('cant-tell');
  assert.deepEqual(shell(page.app), underHeader(shell(frame('11 f1'))));
  page.unmount();
});

test('no render has anything from the example data of the design', () => {
  for (const name of [...names, ...startNames, ...planNames, ...vatsimNames, ...vamsysNames, ...closingNames, ...pegasusNames]) {
    const page = render(load(name));
    const words = [page.app.textContent!, ...[...page.app.querySelectorAll('*')].flatMap((e) => [...e.attributes].map((a) => a.value))];
    assert.equal(words.find((word) => banned.test(word)), undefined, name);
    page.unmount();
  }
});

// Part A's two cruise faults, pinned element for element and, for what structure can't see, by hand.
test('the cruise top of descent and fuel have the structure of 05 frame 3', () => {
  const page = render(load('plan-cruise'));
  const nth = (n: number) => `.wp-now-band > .wp-vital:nth-of-type(${n})`;
  check(page, 'cruise pins', { '05 f3 pin': [[nth(2), nth(2)], [nth(4), nth(5)]] });
  const tod = page.find(nth(2));
  assert.match(tod.querySelector('.wp-vital__value')!.textContent!, /min/);
  assert.match(tod.querySelector('.wp-vital__also')!.textContent!, /nm$/);
  page.unmount();
});

test('a plan figure is tagged "plan" without an icon at every stage that shows one', () => {
  for (const name of ['plan-taxi-out', 'plan-climb', 'plan-cruise', 'plan-descent', 'plan-approach', 'plan-taxi-in', 'plan-on-stand'] as const) {
    const page = render(load(name));
    const tagged = [...page.app.querySelectorAll('.wp-vital[data-state="plan"], .wp-also__row[data-state="plan"]')];
    assert.ok(tagged.length > 0, name);
    for (const element of tagged) {
      const flag = element.querySelector('.wp-vital__flag')!;
      assert.deepEqual([flag.textContent, flag.querySelector('svg')], ['plan', null], name);
    }
    page.unmount();
  }
});

/** The Insights pages of the full logbook, each against its frame of screen 12; `open` is what is pressed to get there. */
const historyState = { hasId: true, state: 'idle' as const, read: null, total: null, problem: null, preview: null, kept: null, added: null };
// Frame 12 draws what VATSIM has under its button: a preview.
const historyPreview = {
  ...historyState, state: 'preview' as const,
  preview: {
    stamp: 'P1', readAt: '2026-01-10T09:00:00+00:00', sessions: 87, new: 87, onlineMinutes: 12720, first: '2024-02-03T10:00:00+00:00',
    last: '2026-01-09T21:00:00+00:00', withRoute: 50, gainRoute: 0, pilotHours: 230.4, filingsTold: true, controllers: 0,
    unfinished: 0, unreadable: 0, rows: 87, total: 87, incomplete: null,
  },
};
const histories: Record<string, typeof historyState | typeof historyPreview> = { '12 f12': historyPreview, '12 f13': historyState };

const insightsStates: [name: 'full' | 'four' | 'none' | 'imported', frame: string, open: string[]][] = [
  ['none', '12 f12', []], ['imported', '12 f13', []],
  ['full', '18 f1', []], ['full', '18 f2', ['Approach, in depth']], ['full', '12 f2', ['You']], ['full', '12 f4', ['Aircraft']], ['full', '12 f5', ['Aircraft', '.wp-type-card[href]']],
  ['full', '12 f6', ['Airports']], ['full', '12 f8', ['Airports', 'a.wp-list-row']],
  ['full', '12 f3', ['You']], ['full', '12 f15', ['You']], ['full', '12 f9', ['Evenings']], ['full', '12 f10', ['Flights']],
];

for (const [name, id, open] of insightsStates) {
  test(`the Insights page of ${id} has its structure`, async () => {
    const view = loadInsights(name);
    // The example logbook has no recording: the last flight's debrief and the approaches are invented ones.
    if (id.startsWith('18')) view.home.latest = loadDebrief('scored');
    const history = histories[id];
    const page = render(load('start-recent'), { insights: async () => view, approaches: async () => someApproaches(10), history: history && (async () => history) });
    const press = (among: string, words?: string) =>
      page.click(page.all(among).find((a) => !words || a.textContent!.trim() === words)!);
    press('.wp-nav-rail__item', 'Logbook');
    await act(async () => {});
    press('.wp-tab', 'Insights');
    await act(async () => {});
    for (const step of open) {
      if (step.startsWith('.') || step.startsWith('a.')) press(step);
      else press('.wp-tab, .ix-page .wp-button', step);
    }
    await act(async () => {});
    if (id === '12 f3') {
      const rows = ['.wp-page__row--wide:not(.wp-page__row--stretch)', '.wp-page__row--wide.wp-page__row--stretch'];
      check(page, id, { [id]: rows });
      page.unmount();
      return;
    }
    // What a chart of screen 18 holds depends on the flights: its parts are set beside the frame one by one.
    const parts: Record<string, (string | Regions)[]> = {
      '18 f1': ['.ix-tabs', '.ix-kicker', '.ix-ring', '.ix-parts', '.ix-answers', '.ix-profile', '.ix-notes', '.ix-keyline', '.ix-form', '.ix-strip__labels', '.ix-next', '.ix-stamps', '.ix-weeks'],
      '18 f2': ['.ix-tabs', '.ix-gates', '.ix-lane', '.ix-config', '.ix-nm', '.ix-gate-sq'],
    };
    check(page, id, { [id]: [nav, header, ...(parts[id] ?? [main])] });
    page.unmount();
  });
}

test('every listed difference still matches something', () => {
  const idle = notDesigned.filter((entry) => !used.has(entry));
  assert.deepEqual(idle.map((entry) => `${entry.frames} ${entry.selector}`), []);
});

test('no region of the page is listed as not designed', () => {
  const regions = /^\.wp-(app__(nav|header|line|main|content|side|bar|scrim)|board(__main|__aside)?|now-band|sheet)$/;
  assert.deepEqual(notDesigned.filter((entry) => regions.test(entry.selector)), []);
});
