import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { banned } from './testing/banned.ts';
import { notDesigned, wordsDiffer, type NotDesigned } from './testing/notDesigned.ts';
import { someApproaches } from './testing/approaches.ts';
import { compare, frame, type Regions } from './testing/skeleton.ts';
import { closingNames, load as recorded, loadDebrief, loadInsights, loadSetup, names, pegasusNames, planNames, startingNames, startNames, vamsysNames, vatsimNames, type Name } from './testing/snapshots.ts';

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
const bar = '.wp-app__bar';
const main = '.wp-app__main';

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
  page.click(page.button('Open the debrief'));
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
  page.click(page.button('Open the debrief'));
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

test('the debrief of an online flight has the structure of 11 frame 1', async () => {
  const debrief = loadDebrief('example-vatsim');
  const snapshot = load('vatsim-on-stand');
  snapshot.flight!.id = debrief.id;
  const page = render(snapshot, { debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await tick();
  check(page, 'example-vatsim', { '11 f1 vatsim': [nav, header, '.wp-debrief-head', bar] });
  page.unmount();
});

test('the dialog of a flight that was cut off has the structure of 06 frame 2', () => {
  const page = render(load('interrupted-sim-closed'));
  check(page, 'interrupted-sim-closed', { '06 f2': ['.wp-dialog'] });
  page.unmount();
});

/** Every class of the flight page, on the page and in frame 17: a part that only one of them draws is told of. */
test('the flight page draws the parts of screen 17, and nothing else of its own', () => {
  const classes = (root: ParentNode) => new Set([...root.querySelectorAll('[class]')].flatMap((e) => [...e.classList]).filter((c) => /^ol-/.test(c)));
  const drawn = new Set<string>();
  for (const name of [...names, ...planNames, ...vatsimNames, ...vamsysNames, ...closingNames, ...pegasusNames, ...startingNames]) {
    const s = recorded(name);
    const weather = s.flight?.weather?.departure;
    if (weather?.source === 'atis') Object.assign(weather, { was: 'A', differs: { windDegrees: 230, windKt: null, pressureHpa: 1009 } });
    const page = render(s);
    for (const b of page.all('.ol-ask__more, .ol-wx__foot button')) page.click(b);
    for (const c of classes(page.app)) drawn.add(c);
    page.unmount();
    if (s.flight?.brief?.kind !== 'arrival') continue;
    s.setup.briefFigures = true;
    const figures = render(s);
    for (const c of classes(figures.app)) drawn.add(c);
    figures.unmount();
  }
  // The recorded loading counts; one GSX gives no numbers for has the moving bar.
  const uncounted = load('plan-loading');
  Object.assign(uncounted.flight!.loading!, { fuelNowKg: null, cargoPercent: null, boarded: null });
  const moving = render(uncounted);
  for (const c of classes(moving.app)) drawn.add(c);
  moving.unmount();
  const designed = classes(frame('17 f1').ownerDocument);
  // What opens on a press (a folded gate, "Dispatched"), the figures in the brief's place and "Read the plan again" have no frame.
  const own = ['ol-gate', 'ol-gate--next', 'ol-gate__told', 'ol-pass__steps', 'ol-swap', 'ol-tk__again'];
  assert.deepEqual([...drawn].filter((c) => !designed.has(c)).sort(), own, 'only on the page');
  // Two names the drawing holds its parts by, without a rule.
  const bare = ['ol-ias', 'ol-pass__top'];
  // Only while something is read or was not: reading.test.ts and readAgain.test.ts draw them.
  const passing = ['ol-net__word', 'ol-waits'];
  assert.deepEqual([...designed].filter((c) => !drawn.has(c)).sort(), [...bare, ...passing].sort(), 'only in the frames');
});

test('every state has the shell of the design in its order, also when the stage is unknown', () => {
  for (const name of names) {
    const page = render(load(name));
    // The card follows the header for Tab, and stands over the page.
    const parts = shell(page.app).filter((p) => p !== 'aside.ol-ask');
    assert.deepEqual(parts.slice(0, 3), shell(frame('17 f7')).slice(0, 3), name);
    // After the page: what is read out, the layer a brought-up ask lies in, and the closed sheets.
    assert.deepEqual(parts.slice(3).filter((p) => !/^(p\.wp-visually-hidden|div|aside\.wp-app__side|div\.wp-app__scrim|section\.wp-sheet)$/.test(p)), [], name);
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
