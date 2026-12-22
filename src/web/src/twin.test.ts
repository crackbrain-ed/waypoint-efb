import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView, Twin } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import { openFlows } from './testing/flows.ts';
import { load, loadSetup, twinNames } from './testing/snapshots.ts';
import { ADSB_CREDIT, reasons, repairable, twinLine } from './twin.ts';

after(close);

const base: Twin = { source: 'fr24', outcome: 'found', number: 'XX972', type: 'XTWN', day: '2026-01-10', plannedDay: '2026-01-10', offAt: '2026-01-10T06:41:00+00:00', seenLive: false };
const words = (twin: Partial<Twin>) => twinLine({ ...base, ...twin })!.words;

test('a flight found on the planned day says today, with its type and take-off', () => {
  assert.equal(words({}), 'Real flight today: XX972 · XTWN · off 06:41Z');
});

test('a flight from an earlier day says the date, never today', () => {
  assert.equal(words({ day: '2026-01-08' }), 'Real flight 8 Jan: XX972 · XTWN · off 06:41Z');
});

test('a part that is missing is named', () => {
  assert.equal(words({ offAt: null }), "Real flight today: XX972 · XTWN · off time not in the real flight's data");
  assert.equal(words({ type: null, number: null }), "Real flight today: off 06:41Z · number and type not in the real flight's data");
});

// Flightradar24's answer is kept for 30 days: a flight it found always had a day.
test('a flight whose details were cleared says so, and one that only lacks some still names them', () => {
  const gone: Partial<Twin> = { number: null, type: null, day: null, offAt: null };
  assert.deepEqual(twinLine({ ...base, ...gone }), { words: "The real flight's details are no longer kept.", attribution: null, whole: true });
  assert.match(words({ number: null, type: null, offAt: null }), /not in the real flight's data/);
  assert.match(words({ ...gone, source: 'adsblol' }), /not in the real flight's data/);
});

test('the free source: seen live, not seen, and no flight on the route', () => {
  const route: Partial<Twin> = { source: 'adsblol', outcome: 'route', number: 'DLH4AB', type: 'XTWN', offAt: null, attribution: 'Data: adsb.lol (ODbL)' };
  assert.equal(words({ ...route, seenLive: true }), "Real flight today: DLH4AB · XTWN · off time not in the real flight's data");
  assert.equal(words({ ...route, seenLive: false, type: null }), 'Real flight on this route: DLH4AB · not seen today');
  assert.equal(twinLine({ ...base, ...route })!.attribution, 'Data: adsb.lol (ODbL)');
  assert.equal(words({ outcome: 'none' }), 'No real flight on this route today');
});

// N4.2, N4.3: a failed look-up shows a line only when the pilot can repair it.
test('the three failures the pilot can repair have plain words; the other eight show no line', () => {
  const said: Record<string, string> = {
    badKey: 'Real flight not looked up: Flightradar24 did not accept your key.',
    noCredits: 'Real flight not looked up: your Flightradar24 account has no credits left.',
    ceiling: 'Real flight not looked up: your monthly Flightradar24 limit is reached.',
  };
  assert.equal(reasons.length, 11);
  assert.deepEqual(Object.keys(repairable).sort(), Object.keys(said).sort());
  for (const why of reasons) {
    for (const source of ['fr24', 'adsblol'] as const) {
      const line = twinLine({ ...base, source, outcome: 'cantTell', why, number: null, type: null, offAt: null, attribution: ADSB_CREDIT });
      if (said[why]) assert.equal(line?.words, said[why], why);
      else assert.equal(line, null, why);
    }
  }
  // Only the key has a press: it is kept in Flows.
  assert.equal(twinLine({ ...base, outcome: 'cantTell', why: 'badKey' })!.repair, 'flows');
  assert.equal(twinLine({ ...base, outcome: 'cantTell', why: 'noCredits' })!.repair, undefined);
  // An unknown or missing reason, or a name of an object's own, says nothing either.
  for (const why of [null, undefined, '', 'somethingNew', 'toString', 'constructor']) assert.equal(twinLine({ ...base, outcome: 'cantTell', why }), null, String(why));
});

// X33, N4.5: the credit stands where adsb.lol's data is shown, and only there.
test('the credit is on a route and on no flight from adsb.lol, and absent for every failure and for Flightradar24', () => {
  const adsb: Partial<Twin> = { source: 'adsblol', number: 'XAMPLE1', type: null, offAt: null, attribution: ADSB_CREDIT };
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'route', seenLive: false })!.attribution, ADSB_CREDIT);
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'route', seenLive: true })!.attribution, ADSB_CREDIT);
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'none' })!.attribution, ADSB_CREDIT);
  // A no-flight read back after a restart has no stored row to carry it: the source still says it.
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'none', attribution: null })!.attribution, ADSB_CREDIT);
  // An old stored failure that carried the credit loses it.
  for (const why of reasons) assert.equal(twinLine({ ...base, ...adsb, outcome: 'cantTell', why })?.attribution ?? null, null, why);
  // Flightradar24 never wears adsb.lol's credit, whatever came along.
  for (const outcome of ['found', 'none'] as const) assert.equal(twinLine({ ...base, outcome, attribution: ADSB_CREDIT })!.attribution, null, outcome);
});

test('nothing is said without a twin', () => {
  assert.equal(twinLine(undefined), null);
  const page = render(load('plan-picked'));
  assert.equal(page.all('.wp-flight-header__twin').length, 0);
  page.unmount();
});

test('the line is on the ticket once it is an answer, and in the header after it', async () => {
  const said: Record<(typeof twinNames)[number], string> = {
    'twin-found': 'Real flight today: XX972 · XTWN · off 06:41Z',
    'twin-earlier-day': 'Real flight 8 Jan: XX972 · XTWN · off 06:41Z',
    'twin-none': 'No real flight on this route today',
    'twin-cant-tell': 'Real flight not looked up: your monthly Flightradar24 limit is reached.',
    'twin-adsblol': "Real flight on this route: XAMPLE1 · not seen today",
    'twin-taxi-out': 'Real flight today: XX972 · XTWN · off 06:41Z',
  };
  for (const name of twinNames) {
    const page = render(load(name));
    await act(async () => {});
    // The ticket has room for an answer only; never in both places.
    const where = page.app.querySelector('.ol-steps') ? '.fx-pass__twin' : '.wp-flight-header__twin';
    const none = where === '.fx-pass__twin' && !twinLine(load(name).flight!.twin)!.whole;
    assert.equal(page.all('.fx-pass__twin, .wp-flight-header__twin').length, none ? 0 : 1, name);
    if (none) { page.unmount(); continue; }
    assert.match(page.text(where), new RegExp(said[name].replace(/[.*+?^${}()|[\]\\]/g, '\\$&')), name);
    page.unmount();
  }
  const adsb = render(load('twin-adsblol'));
  assert.equal(adsb.text('.fx-pass__twin small'), 'Data: adsb.lol (ODbL)');
  adsb.unmount();
});

/** A flight past the ticket, its header showing the twin line, with another answer in its place. */
const withTwin = (twin: Partial<Twin>) => {
  const snapshot = load('twin-taxi-out');
  snapshot.flight!.twin = { ...load('twin-cant-tell').flight!.twin!, ...twin };
  return snapshot;
};

// N4.2: the one failure with a press leads straight to the fix: Flightradar24's sheet with the field for a new key.
test('a refused key says so in the header, and one press opens the field for a new key', async () => {
  const setup: SetupView = { ...loadSetup('connections'), realWorld: { hasKey: true, last4: 'WXYZ', ceiling: 2000, monthUsed: null, left: null,
    fr24Last30Days: null, usageReadAt: null, source: 'fr24' } };
  const page = render(withTwin({ why: 'badKey' }), { setup, postSetup: async () => setup });
  await act(async () => {});
  assert.equal(page.text('.wp-flight-header__words'), 'Real flight not looked up: Flightradar24 did not accept your key.');
  // The press stands beside the words, outside what an ellipsis cuts.
  assert.equal(page.text('.wp-flight-header__twin > a.wp-flight-header__fix'), 'Enter a new key');
  assert.equal(page.all('.wp-flight-header__twin small').length, 0);
  page.click(page.find('.wp-flight-header__twin a'));
  await act(async () => {});
  await act(async () => {});
  assert.equal(page.find('.wp-nav-rail__item[aria-current="page"]').textContent, 'Flows');
  assert.equal(page.text('#account-title'), 'Flightradar24 account');
  const field = page.find<HTMLInputElement>('#fr24-in');
  assert.equal(field.type, 'password');
  assert.equal(field.ownerDocument.activeElement, field, 'the field for the new key has the focus');
  assert.equal(page.text('label[for="fr24-in"]'), 'New Flightradar24 API token');
  assert.ok(page.button('Replace key'));
  page.unmount();
});

// Opened from Flows itself, the sheet with a saved key stays as it was: no field.
test('the sheet opened from its tile keeps no field while a key is saved', async () => {
  const setup: SetupView = { ...loadSetup('connections'), realWorld: { hasKey: true, last4: 'WXYZ', ceiling: 2000, monthUsed: null, left: null,
    fr24Last30Days: null, usageReadAt: null, source: 'fr24' } };
  const page = render(withTwin({ why: 'badKey' }), { setup, postSetup: async () => setup });
  await act(async () => {});
  page.click(page.find('.wp-flight-header__twin a'));
  await act(async () => {});
  await act(async () => {});
  page.click(page.button('Close account'));
  await act(async () => {});
  await openFlows(page, 'Free flight');
  page.click(page.button('Flightradar24 account'));
  await act(async () => {});
  assert.equal(page.all('#fr24-in').length, 0);
  page.unmount();
});

test('no credits and the monthly limit are said without a press and without a credit', async () => {
  for (const [why, words] of [['noCredits', 'Real flight not looked up: your Flightradar24 account has no credits left.'],
    ['ceiling', 'Real flight not looked up: your monthly Flightradar24 limit is reached.']]) {
    const page = render(withTwin({ why }));
    await act(async () => {});
    assert.equal(page.text('.wp-flight-header__twin'), words, why);
    assert.equal(page.all('.wp-flight-header__twin a, .wp-flight-header__twin small').length, 0, why);
    page.unmount();
  }
});

// N4.3: nothing takes the line's place, and nothing else of the header moves.
test('a failure the pilot cannot repair shows no line, and the rest of the header stays', async () => {
  const shown = render(withTwin({ why: 'ceiling' }));
  await act(async () => {});
  const rest = (page: typeof shown) => [...page.find('.wp-flight-header').children].map((e) => e.className)
    .concat([...page.find('.wp-flight-header__id').children].map((e) => e.className));
  const before = rest(shown);
  shown.unmount();
  for (const why of reasons.filter((r) => !Object.hasOwn(repairable, r))) {
    for (const source of ['fr24', 'adsblol'] as const) {
      const page = render(withTwin({ source, why, attribution: source === 'adsblol' ? ADSB_CREDIT : null }));
      await act(async () => {});
      assert.equal(page.all('.wp-flight-header__twin, .wp-flight-header__source, .fx-pass__twin').length, 0, `${source} ${why}`);
      assert.doesNotMatch(page.app.textContent ?? '', /Real flight not looked up|adsb\.lol/, `${source} ${why}`);
      assert.deepEqual(rest(page), before, `${source} ${why}`);
      page.unmount();
    }
  }
});

// X34: the line stays text.
test('a callsign that looks like markup is drawn as text', async () => {
  const hostile = '<img src=x onerror=alert(1)>';
  for (const twin of [{ source: 'fr24', outcome: 'found', number: hostile, type: 'XTWN', offAt: '2026-01-10T06:41:00+00:00', why: null },
    { source: 'adsblol', outcome: 'route', number: hostile, seenLive: false, why: null, attribution: ADSB_CREDIT }] as Partial<Twin>[]) {
    const page = render(withTwin(twin));
    await act(async () => {});
    assert.equal(page.all('.wp-flight-header img, .fx-pass img').length, 0, twin.source);
    assert.match(page.text('.wp-flight-header__twin, .fx-pass__twin'), /<img src=x onerror=alert\(1\)>/, twin.source);
    page.unmount();
  }
});
