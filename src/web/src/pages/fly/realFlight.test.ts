// The real flight in "More": today's words, never without the credit of its source, and the way to a new key on the PC only.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { realRow } from '../../stage/realFlight.ts';
import type { Snapshot, Twin } from '../../state.ts';
import { load, openLine, openMore, pressThere, refusedKey, tick } from '../../testing/aroundViews.ts';
import { close, document, shownSection } from '../../testing/dom.ts';
import { catalogue, wholeCatalogue } from '../../testing/plugins.ts';
import { until } from '../../testing/line.ts';
import { openSettings } from '../../testing/settings.ts';
import { loadSetup, twinNames } from '../../testing/snapshots.ts';
import { learn } from '../../tools.ts';
import { ADSB_CREDIT, NOT_KEPT, reasons, repairable, twinLine } from '../../twin.ts';

after(close);
const panel = () => document.querySelector<HTMLElement>('.wl-popover, .wl-bottom-sheet')!;
const shown = () => [...panel().querySelectorAll<HTMLElement>('.wl-more-list__row')].filter((r) => r.querySelector('[data-v="more.real"]'));
const textOf = (r: Element) => [...r.children].map((c) => c.textContent).join(' ');

const FOUND: Twin = { source: 'fr24', outcome: 'found', number: 'XX972', type: 'XTWN', day: '2026-01-10', plannedDay: '2026-01-10', offAt: '2026-01-10T06:41:00+00:00', seenLive: false };
const FREE: Partial<Twin> = { source: 'adsblol', outcome: 'route', attribution: ADSB_CREDIT };
const NOTHING: Partial<Twin> = { number: null, type: null, day: null, offAt: null };
const withTwin = (twin: Partial<Twin> | undefined, name: Parameters<typeof load>[0] = 'twin-taxi-out'): Snapshot => {
  const s = load(name);
  if (twin) s.flight!.twin = { ...FOUND, ...twin }; else delete s.flight!.twin;
  return s;
};
const said = (twin: Partial<Twin>) => realRow(withTwin(twin))?.row.text ?? null;

/** Every state that `twinLine` has words for. */
const states: Record<string, [twin: Partial<Twin>, text: string]> = {
  today: [{}, 'Today: XX972, XTWN, off 06:41Z'],
  'an earlier day': [{ day: '2026-01-08' }, '8 Jan: XX972, XTWN, off 06:41Z'],
  'a part that is missing': [{ offAt: null }, "Today: XX972, XTWN, off time not in the real flight's data"],
  'no longer kept': [NOTHING, NOT_KEPT],
  'seen live': [{ ...FREE, seenLive: true, offAt: null }, `Today: XX972, XTWN, off time not in the real flight's data. ${ADSB_CREDIT}`],
  'not seen today': [FREE, `On this route: XX972, not seen today. ${ADSB_CREDIT}`],
  none: [{ outcome: 'none' }, 'No real flight on this route today'],
  'none, from the free source': [{ ...FREE, outcome: 'none' }, `No real flight on this route today. ${ADSB_CREDIT}`],
  'a refused key': [{ ...NOTHING, outcome: 'cantTell', why: 'badKey' }, 'Not looked up: Flightradar24 did not accept your key.'],
  'no credits': [{ ...NOTHING, outcome: 'cantTell', why: 'noCredits' }, 'Not looked up: your Flightradar24 account has no credits left.'],
  'the limit': [{ ...NOTHING, outcome: 'cantTell', why: 'ceiling' }, 'Not looked up: your monthly Flightradar24 limit is reached.'],
};

test('E14.1: each state has the words of today, the label being the first of them', () => {
  for (const [name, [twin, text]] of Object.entries(states)) {
    assert.equal(said(twin), text, name);
    const today = twinLine({ ...FOUND, ...twin })!, both = text.startsWith('No ') || text === NOT_KEPT ? text : `Real flight ${text}`;
    const plain = (t: string) => t.toLowerCase().replaceAll(' · ', ', ').replace(/\.$/, '');
    assert.equal(plain(both.replace(`. ${ADSB_CREDIT}`, '')), plain(today.words), name);
  }
});

test('E14.1: the row is in More, also with no sim and where the stage is not told', async () => {
  const cases: [string, Snapshot][] = twinNames.map((name) => [name, load(name)]);
  const noSim = withTwin({}), untold = withTwin({});
  Object.assign(noSim, { sim: load('sim-off').sim, stage: { id: null, since: null, reason: 'simOff' } });
  assert.notEqual(noSim.sim.state, 'running');
  untold.stage = { id: null, since: null, reason: 'ambiguous' };
  cases.push(['no sim', noSim], ['no stage', untold], ['a cruise', withTwin({}, 'vatsim-cruise')], ['interrupted', withTwin({}, 'interrupted-sim-closed')]);
  for (const [name, s] of cases) {
    const { page, sent, end } = await openLine(s);
    openMore(page);
    assert.deepEqual(shown().map(textOf), [`Real flight ${realRow(s)!.row.text}`], name);
    assert.deepEqual(sent, [], 'nothing is asked anew');
    end();
  }
});

test('risk 1: the data of the free source is never without its credit, in the same row', () => {
  let seen = 0;
  for (const outcome of ['found', 'route', 'none'] as const) for (const seenLive of [true, false]) for (const parts of [{}, NOTHING, { offAt: null }]) for (const attribution of [ADSB_CREDIT, null]) {
    const text = said({ ...FREE, ...parts, outcome, seenLive, attribution });
    assert.ok(text!.endsWith(`. ${ADSB_CREDIT}`), text!);
    seen++;
  }
  assert.equal(seen, 36);
  // The other source never has it, and neither has a look-up that failed.
  for (const [name, [twin]] of Object.entries(states)) if (twin.source !== 'adsblol') assert.ok(!said(twin)!.includes('Data:'), name);
  for (const why of Object.keys(repairable)) assert.ok(!said({ ...FREE, outcome: 'cantTell', why })!.includes('Data:'), why);
});

test('E14.4: without an answer, and after a failure nobody can repair, there is no row', async () => {
  for (const why of [...reasons.filter((r) => !Object.hasOwn(repairable, r)), null, 'somethingNew', 'constructor']) assert.equal(said({ outcome: 'cantTell', why }), null, String(why));
  const { page, end } = await openLine(withTwin(undefined));
  openMore(page);
  assert.equal(shown().length, 0);
  assert.doesNotMatch(panel().textContent!, /real flight|new key/i);
  end();
});

test('while no plugin has the job, the words name none', () => {
  learn({ ...catalogue(), page: { ...wholeCatalogue().page!, about: [] } });
  const all = Object.keys(repairable).map((why) => said({ outcome: 'cantTell', why }));
  learn(wholeCatalogue());
  assert.deepEqual(all, ['Not looked up: your key was not accepted.', 'Not looked up: your account has no credits left.', 'Not looked up: your monthly limit is reached.']);
});

test('E14.3: a refused key leads to the field for a new one, and only it has a press', async () => {
  const holds = { view: { ...loadSetup('connections'), realWorld: { hasKey: true, last4: 'WXYZ', ceiling: 2000 } } as ReturnType<typeof loadSetup>, catalogue: wholeCatalogue(), reads: [] };
  const { page, end } = await openSettings({ snapshot: refusedKey(), holds });
  page.click(page.all('.wl-nav-rail__place').find((e) => e.textContent === 'Fly')!);
  await tick();
  openMore(page);
  assert.equal(panel().querySelector('[data-press="more.key"]')!.textContent, 'Enter a new key');
  pressThere('more.key');
  await until(() => document.activeElement?.tagName === 'INPUT');
  assert.ok(!panel(), 'the list has closed');
  const field = document.activeElement as HTMLInputElement;
  assert.equal(field.type, 'password');
  assert.equal(shownSection(page), 'Accounts');
  assert.match(field.closest('.wl-row')!.textContent!, /Flightradar24 did not accept the saved key/);
  end();
  for (const why of ['noCredits', 'ceiling']) {
    const open = await openLine(withTwin({ outcome: 'cantTell', why }));
    openMore(open.page);
    assert.equal(shown().length, 1);
    assert.ok(!panel().querySelector('[data-press="more.key"]') && !/new key/.test(panel().textContent!), why);
    open.end();
  }
});

test('risk 2: on a device there is no press, and no part of a key stands in the page', async () => {
  for (const here of ['device', 'pc'] as const) {
    const { page, end } = await openLine(refusedKey(), { lock: { here }, setup: { ...loadSetup('connections'), realWorld: { hasKey: true, last4: 'WXYZ', ceiling: 2000 } } as ReturnType<typeof loadSetup> });
    openMore(page);
    assert.equal(!!panel().querySelector('[data-press="more.key"]'), here === 'pc');
    assert.equal(/Enter a new key on the PC\./.test(panel().textContent!), here === 'device');
    assert.ok(!panel().querySelector('input[type="password"], input[type="text"]'));
    assert.doesNotMatch(document.body.innerHTML, /WXYZ/);
    end();
  }
});

test('risk 3: a number with markup is text', async () => {
  const hostile = '<img src=x onerror=alert(1)>';
  for (const twin of [{ number: hostile }, { ...FREE, number: hostile, attribution: `${ADSB_CREDIT}${hostile}` }]) {
    const { page, end } = await openLine(withTwin(twin));
    openMore(page);
    assert.equal(panel().querySelectorAll('img').length, 0);
    assert.ok(shown()[0].textContent!.includes(hostile));
    end();
  }
});
