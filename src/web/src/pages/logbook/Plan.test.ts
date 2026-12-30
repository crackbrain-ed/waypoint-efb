// The pages of the plan, the briefing and the route (E7): what they say of the flights, and what they never say.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { FlightPage, PlanOn, RoutePage } from '../../state.ts';
import { openPlan } from '../../testing/planPages.ts';
import { flightPage, planCases, planPage, side, type PlanCase } from '../../testing/planViews.ts';
import { close, source, window } from '../../testing/dom.ts';
import { latest, three } from '../../testing/homeViews.ts';
import { settle } from '../../testing/logbook.ts';

const { answerIn } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { planDrawn } = await source('/src/stage/insights/plan.ts') as typeof import('../../stage/insights/plan.ts');
const { routeDrawn } = await source('/src/stage/insights/route.ts') as typeof import('../../stage/insights/route.ts');
const { toldCell, weatherDrawn, windDrawn } = await source('/src/stage/insights/told.ts') as typeof import('../../stage/insights/told.ts');
let end = () => {};
after(close);
afterEach(async () => { end(); end = () => {}; await settle(); window.history.replaceState(null, '', '/'); });
const open = async (one: PlanCase, options: Parameters<typeof openPlan>[1] = {}) => { const line = await openPlan(one, options); ({ end } = line); return line.page; };

test('risk 1: where the weather of the sim may not be that of the plan the pages say so, and that those flights count', async () => {
  for (const [name, other] of [['plan', 'the plan was made for other weather'], ['told', 'the briefing told of other weather']] as const) {
    const page = await open(planCases[name]());
    page.click(page.find('[data-v="ins.answer.how"] button'));
    await settle();
    assert.ok(page.app.ownerDocument.body.textContent!.includes(`With live weather off or a preset, ${other}. wayPoint doesn't know which was set, so those flights count too.`), name);
    end();
  }
});

test('E7.1: the air time is counted within 2 min with the wind and without it, and of the last flight alone it says the two parts', () => {
  const says = (of: number, change: (one: PlanOn, n: number) => Partial<PlanOn> = () => ({})) => { const view = of < 5 ? three() : latest(); return planDrawn(planPage(view, of, change), view).says.join(' '); };
  assert.equal(says(20), '9 of 20 flights were at most 2 min from the planned air time. With the wind taken out it is 14.');
  assert.match(says(20, (_, n) => (n < 3 ? { calm: null } : {})), /With the wind taken out it is 1\d of the 17 whose wind can be compared\.$/);
  assert.match(says(20, () => ({ calm: null })), /wayPoint doesn't know how much of it was the wind\.$/);
  assert.deepEqual([true, false].map((all) => planDrawn(planPage(latest(), 20), latest(), all).title), ['Against the plan, all 20 flights with this type', 'Against the plan, last 20 flights with this type']);
  const waits = latest();
  answerIn(waits, 'plan')!.values = { minutes: null, within: 13, wind: { minutes: null, within: null, told: null, met: null, count: 0, of: 20, toGo: 3 } };
  assert.equal(planDrawn(planPage(waits, 20, (_, n) => (n < 3 ? { calm: null } : {})), waits).says.at(-1), 'The wind is still being worked out: 3 flights to go.');
  // Where the time itself can't be told the flight is in no count.
  assert.match(says(20, (_, n) => (n < 15 ? { air: null, calm: null } : {})), / of 5 flights were at most/);
  assert.equal(says(1, () => ({ air: -4, calm: 1 })), '4 min less than planned: wind \u22125, the rest +1.');
  assert.equal(says(3, (_, n) => (n ? {} : { air: 0, calm: null })), "As planned. wayPoint doesn't know how much of it was the wind.");
  assert.equal(says(3, (_, n) => (n ? {} : { air: null, calm: null })), "wayPoint doesn't know the last flight's air time against the plan.");
});

test('E7.1: beside the drawing, which is not picked from, stands the way to the last flight, and what can not be told is counted', async () => {
  const page = await open(planCases['plan gaps']());
  assert.equal(page.text('[data-v="ins.plan.left"]'), 'Flights compared: Air time 19 of 20; Taxi in 16 of 20; Off blocks 19 of 20; On stand 15 of 20. 1 flight ended at another airport than planned.');
  assert.equal(page.all('[data-v="ins.plan.tens"]').length, 0);
  assert.equal(page.all('[role="tabpanel"] :is([data-tone="caution"], [data-tone="failed"])').length, 0);
  assert.equal(page.text('#plan'), 'Against the plan, last 20 flights with this type');
  page.click(page.find('[data-press="ins.plan.open"]'));
  await settle();
  assert.equal(new URL(window.location.href).searchParams.get('flight'), latest().logbook[0].id);
});

test('E7.1b: every mix of told, met, not kept and can not be told has its own words, and none says that the briefing was wrong', () => {
  const sides = { yes: side(1), no: side(0), kept: side(null, 'notKept'), why: side(null, 'notRead'), later: side(null) };
  const at = (told: keyof typeof sides, met: keyof typeof sides) => { const { text, under, strong, quiet } = toldCell(sides[told], sides[met]); return [text, under ?? '', strong ? 'strong' : quiet ? 'quiet' : ''].join(' | '); };
  const WHY = "wayPoint couldn't read all of it.", LATER = 'It is still being worked out.';
  const wanted: [keyof typeof sides, keyof typeof sides, string][] = [
    ['yes', 'yes', 'told, came |  | strong'], ['yes', 'no', 'told, did not come |  | strong'], ['no', 'yes', 'not told, came |  | strong'], ['no', 'no', 'none told, none came |  | quiet'],
    ['yes', 'why', `told | wayPoint doesn't know if it came. ${WHY} | `], ['yes', 'later', `told | wayPoint doesn't know if it came. ${LATER} | `], ['no', 'why', `not told | wayPoint doesn't know if it came. ${WHY} | quiet`],
    ['kept', 'yes', 'came | What was told was not recorded. | strong'], ['kept', 'no', 'did not come | What was told was not recorded. | quiet'], ['kept', 'kept', 'not recorded |  | quiet'],
    ['why', 'yes', `came | What was told is not known. ${WHY} | strong`], ['why', 'kept', `not known | ${WHY} It was not recorded with this flight. | quiet`], ['later', 'later', `not known | ${LATER} | quiet`],
  ];
  for (const [told, met, says] of wanted) assert.equal(at(told, met), says, `${told}, ${met}`);
  assert.equal(weatherDrawn({ newest: 'a', flights: [], of: 1 }, { count: 1 }, three()).sub, 'No storm or rough air is known for the last flight, told or met.');
  for (const told of Object.keys(sides)) for (const met of Object.keys(sides)) assert.doesNotMatch(at(told as never, met as never), /wrong|undefined|null/);
});

test('E7.1b: the wind says what it gave or cost only where both are of one way, and why a side is missing', () => {
  const says = (change: (page: FlightPage) => void = () => {}) => windDrawn(flightPage(latest(), change), latest()).says.join(' '), minutes = (n: number | null) => (page: FlightPage) => { const air = page.account.parts.find((p) => p.id === 'air')!; if (n === null) Object.assign(air, { inside: [], whole: 'goAround' }); else air.inside[0].shown = n; };
  assert.equal(says(), 'Told 18 kt ahead, met 12 kt ahead. That gave 5 min back.');
  assert.match(says(minutes(4)), /That cost 4 min\.$/);
  assert.match(says(minutes(0)), /That changed the air time by less than a minute\.$/);
  assert.match(says(minutes(null)), /wayPoint doesn't know what it did to the air time\. There was a go-around in it\.$/);
  assert.doesNotMatch(says((p) => { p.wind.ofOneWay = false; }), /\d/);
  assert.equal(says((p) => { p.wind.met = side(null, 'noWind'); }), "Told 18 kt ahead. wayPoint doesn't know what was met. Too little wind was recorded.");
  assert.equal(says((p) => { p.wind = { points: [], told: side(null, 'noPlanWind'), met: side(20), ofOneWay: false, reason: 'noPlan' }; }), 'Met 20 kt behind. What was told is not known. There is no plan.');
  assert.equal(says((p) => { p.wind = { points: [], told: side(null, 'noPlan'), met: side(null, 'noWind'), ofOneWay: false, reason: 'noPlan' }; }), 'There is no plan. Too little wind was recorded.');
});

test('E7.1b: a wind that can not be read is read again, and the flights under it stand all the same', async () => {
  const one = planCases['told mixed']();
  let ready = false;
  const page = await open(one, { flightPage: async () => { if (!ready) throw new Error('Gone.'); return one.flight as FlightPage; } });
  assert.match(page.text('#logbook-part'), /The wind of this flight was not read\..*Gone\./);
  assert.equal(page.text('[data-v="ins.told.of"]'), 'The answer counts all 31 flights that kept a briefing. Here are those of the last 20 with a storm or rough air, told or met.');
  assert.equal(page.all('[data-press="ins.told.open"]').length, 10);
  page.click(page.find('[data-press="ins.told.all"]'));
  assert.equal(page.all('[data-press="ins.told.open"]').length, 12);
  ready = true;
  page.click(page.find('[data-press="ins.told.again"]'));
  await settle(); await settle();
  assert.match(page.text('[data-v="ins.told.gave"]'), /cover different parts of the way/);
});

test('E7.1c: the route stands newest first, and one that was planned to another airport has no plan', async () => {
  const page = await open(planCases['route gaps']()), rows = () => page.all('[data-v="ins.route.flights"] :is(tbody tr, li)').map((r) => r.textContent!);
  assert.equal(rows().length, 10);
  page.click(page.find('[data-press="ins.route.all"]'));
  assert.equal(rows().length, 12);
  const { insights, given } = planCases['route gaps'](), { flights } = given.page as { flights: { id: string }[] };
  assert.equal(flights.at(-1)!.id, insights.logbook[0].id);
  assert.match(rows()[0], /1:41.*1:45.*12 kt ahead.*6 min late.*1\.24 G.*18 min late/);
  assert.match(rows()[5], /planned to another airport.*no plan.*no plan.*no plan/);
  assert.equal(rows().filter((r) => /no plan/.test(r)).length, 1);
  // It had no airport to go to: that is not another one.
  insights.logbook[5].toReason = 'noAirport';
  assert.doesNotMatch(JSON.stringify(routeDrawn(given.page as RoutePage, insights)), /another airport|no plan/);
});
