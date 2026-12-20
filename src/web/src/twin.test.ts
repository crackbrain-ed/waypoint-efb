import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Twin } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import { load, twinNames } from './testing/snapshots.ts';
import { twinLine, whyWords } from './twin.ts';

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

test('the free source: seen live, not seen, and no flight on the route', () => {
  const route: Partial<Twin> = { source: 'adsblol', outcome: 'route', number: 'DLH4AB', type: 'XTWN', offAt: null, attribution: 'Data: adsb.lol (ODbL)' };
  assert.equal(words({ ...route, seenLive: true }), "Real flight today: DLH4AB · XTWN · off time not in the real flight's data");
  assert.equal(words({ ...route, seenLive: false, type: null }), 'Real flight on this route: DLH4AB · not seen today');
  assert.equal(twinLine({ ...base, ...route })!.attribution, 'Data: adsb.lol (ODbL)');
  assert.equal(words({ outcome: 'none' }), 'No real flight on this route today');
});

test('each cantTell reason has words of its own', () => {
  const reasons = ['ceiling', 'badKey', 'noCredits', 'rateLimited', 'dailyLimit', 'unreachable', 'badAnswer', 'noCallsign', 'settingsUnread', 'storeUnavailable', 'noKey'];
  assert.deepEqual(Object.keys(whyWords).sort(), [...reasons].sort());
  for (const why of reasons) assert.equal(words({ outcome: 'cantTell', why }), `Real flight not looked up: ${whyWords[why]}`);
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
    'twin-cant-tell': `Real flight not looked up: ${whyWords.ceiling}`,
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
