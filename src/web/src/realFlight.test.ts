import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { path, totalOf, xOf } from './distanceProfile.ts';
import { compareButton, summaryFacts } from './realFlight.ts';
import type { Debrief, DistancePoint, RealDebrief } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import { load, loadDebrief } from './testing/snapshots.ts';

after(close);

const line = (...pairs: [number, number | null][]): DistancePoint[] => pairs.map(([alongNm, altitudeFt]) => ({ alongNm, altitudeFt }));

const real = (over: Partial<RealDebrief> = {}): RealDebrief => ({
  source: 'fr24', outcome: 'found', number: 'XA101', type: 'A320', day: '2026-01-10',
  summary: { takeOffAt: '2026-01-10T10:12:00Z', landedAt: '2026-01-10T10:50:00Z', runwayOff: '16', runwayOn: null, distanceNm: 64.8, airMinutes: 38 },
  compare: { state: 'available', credits: 40 }, lines: [], profile: null, attribution: null, ...over,
});

test('the button names its cost: credits for Flightradar24, free for the free source', () => {
  assert.equal(compareButton(real())!.label, 'Compare with the real flight (40 credits)');
  assert.equal(compareButton(real({ source: 'adsblol', compare: { state: 'available', credits: 0 } }))!.label, 'Compare with the real flight (free)');
});

test('with nothing to fetch the button is off and says why; once compared it is gone', () => {
  const off = compareButton(real({ compare: { state: 'cantTell', credits: 0 } }))!;
  assert.equal(off.disabled, true);
  assert.equal(off.reason, 'No aircraft was seen live on this route, so there is no trace to compare with.');
  assert.equal(compareButton(real({ compare: { state: 'done', credits: 40 } })), null);
});

test('a summary fact that was not given is said to be missing, and none is shown before it was fetched', () => {
  assert.deepEqual(summaryFacts(null), []);
  const facts = Object.fromEntries(summaryFacts(real().summary).map((f) => [f.name, f.value]));
  assert.equal(summaryFacts({ ...real().summary!, distanceNm: null })[3].value, null);
  assert.deepEqual(facts, { 'Took off': '10:12Z', Landed: '10:50Z', Runways: "16, landing runway not in the real flight's data", Distance: '65 nm', 'In the air': '38 min' });
});

test('the distance axis ends where the longest line ends, and an altitude that is not known splits the path', () => {
  assert.equal(xOf(0, 100), 3);
  assert.equal(xOf(100, 100), 97);
  assert.equal(totalOf(line([0, 0], [80, 100]), line([0, 0], [120, 100])), 120);
  const whole = path(line([0, 0], [50, 10000], [100, 0]), 100);
  assert.equal(whole.match(/M/g)!.length, 1);
  const broken = path(line([0, 0], [50, null], [100, 0]), 100);
  assert.equal(broken.match(/M/g)!.length, 2);
  assert.ok(!broken.includes('L'));
});

async function opened(debrief: Debrief, compare?: () => Promise<unknown>) {
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief, compare });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  return page;
}

test('a debrief without a real flight has no panel', async () => {
  const page = await opened(loadDebrief('example'));
  assert.equal(page.all('#real-title').length, 0);
  page.unmount();
});

test('the panel presses once, even twice, and reads the debrief again', async () => {
  const debrief = { ...loadDebrief('example'), real: real() };
  let release: () => void = () => {};
  const page = await opened(debrief, () => new Promise<void>((resolve) => { release = resolve; }));
  const button = page.button('Compare with the real flight (40 credits)');
  page.click(button);
  page.click(button);
  await act(async () => {});
  assert.deepEqual(page.compared, [debrief.id]);
  await act(async () => release());
  page.unmount();
});

test('a cleared real flight says so in one line, offers nothing, and keeps the comparison', async () => {
  const gone = { number: null, type: null, day: null, summary: null };
  const debrief = { ...loadDebrief('example'), real: real({ ...gone, compare: { state: 'noTrack', credits: 40 } }) };
  let page = await opened(debrief);
  assert.equal(page.text('section[aria-labelledby="real-title"]'), "The real flightThe real flight's details are no longer kept.");
  assert.equal(page.all('section[aria-labelledby="real-title"] button').length, 0);
  page.unmount();
  page = await opened({ ...debrief, real: real({ ...gone, compare: { state: 'done', credits: 40 }, lines: [{ topic: 'airTime', words: 'In the air: yours 92 min, the real flight 88 min.' }] }) });
  assert.match(page.text('section[aria-labelledby="real-title"]'), /no longer kept\.In the air: yours 92 min, the real flight 88 min\.$/);
  page.unmount();
});

test('a refusal of the comparison is shown in the banner', async () => {
  const debrief = { ...loadDebrief('example'), real: real() };
  const page = await opened(debrief, async () => { throw new Error('This would pass your monthly ceiling of 2,000 credits.'); });
  page.click(page.button('Compare with the real flight (40 credits)'));
  await act(async () => {});
  assert.match(page.text('.wp-banner'), /monthly ceiling of 2,000 credits/);
  page.unmount();
});

test('after the comparison the panel draws the flown, plan and real lines and says the five differences', async () => {
  const profile = { flown: line([0, 0], [40, 20000], [65, 0]), plan: line([0, 0], [40, 25000], [66, 0]), real: line([0, 0], [41, 24000], [64, 0]) };
  const lines = ['airTime', 'distance', 'runway', 'climb', 'descent'].map((topic) => ({ topic, words: `${topic} sentence.` }));
  const page = await opened({ ...loadDebrief('example'), real: real({ compare: { state: 'done', credits: 40 }, lines, profile }) });
  assert.deepEqual(page.all('svg[aria-label^="Altitude over distance"] .wp-chart__line').map((e) => e.getAttribute('data-kind')).sort(), ['flown', 'plan', 'real']);
  assert.equal(page.all('[aria-label="How your flight differed"] li').length, 5);
  assert.equal(page.all('button').filter((b) => b.textContent!.startsWith('Compare with')).length, 0);
  page.unmount();
});
