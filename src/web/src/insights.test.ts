import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  againstPlan, blockText, caughtText, dayName, dayText, goalName, homeLead, milestoneText, rateTrend, shareText,
} from './insights.ts';
import type { InsightMilestone, WeekView } from './state.ts';

const today = '2026-05-10';

test('a day is tonight, last night or its date, with the year when it is another', () => {
  assert.equal(dayName('2026-05-10', today), 'Tonight');
  assert.equal(dayName('2026-05-09', today), 'Last night');
  assert.equal(dayName('2026-05-08', today), '8 May');
  assert.equal(dayText('2025-12-31', today), '31 Dec 2025');
  assert.equal(dayName('2025-12-31', '2026-01-01'), 'Last night');
});

test('block time is hours and minutes', () => {
  assert.equal(blockText(151), '2 h 31 min');
  assert.equal(blockText(58.4), '58 min');
  assert.equal(blockText(120), '2 h 00 min');
});

const week = (over: Partial<WeekView> = {}): WeekView => ({
  flights: 3, ratesJudged: 3, inBand: 3, approachesJudged: 3, stable: 2,
  latest: { date: '2026-05-09', from: 'XAAA', to: 'XBBB', rate: 150, stable1000: true }, ...over,
});

test('the week is told with what was met, never with a zero', () => {
  assert.equal(homeLead(week(), 9, today),
    'This week: 3 flights, every landing inside your healthy band, and stable by 1,000 ft on 2 of your 3 approaches.');
  assert.equal(homeLead(week({ inBand: 0, stable: 0 }), 9, today), 'This week: 3 flights.');
  assert.equal(homeLead(week({ flights: 1, ratesJudged: 1, inBand: 1, approachesJudged: 1, stable: 1 }), 9, today),
    'This week: 1 flight, the landing inside your healthy band, and stable by 1,000 ft on the approach.');
  assert.equal(homeLead(week({ flights: 2, ratesJudged: 2, inBand: 1, approachesJudged: 2, stable: 2 }), 9, today),
    'This week: 2 flights, 1 of 2 landings inside your healthy band, and stable by 1,000 ft on both approaches.');
  assert.equal(homeLead(week({ ratesJudged: 0, inBand: 0, approachesJudged: 0, stable: 0 }), 9, today),
    "This week: 3 flights. 3 landings and 3 approaches without a value.");
});

test('a landing or approach that could not be told is said, and nothing is "every" beside it', () => {
  assert.equal(homeLead(week({ ratesJudged: 2, inBand: 2, approachesJudged: 1, stable: 1 }), 9, today),
    "This week: 3 flights, 2 of 2 landings inside your healthy band, and stable by 1,000 ft on 1 of your 1 approaches. 1 landing and 2 approaches without a value.");
});

test('a week without flights names the latest one', () => {
  const quiet = week({ flights: 0 });
  assert.equal(homeLead({ ...quiet, latest: { ...quiet.latest!, date: '2026-04-01' } }, 9, today), 'Your latest flight was on 1 Apr, XAAA to XBBB.');
  assert.equal(homeLead({ ...quiet, latest: { date: '2026-04-01', from: null, to: null, rate: null, stable1000: null } }, 9, today),
    'Your latest flight was on 1 Apr.');
});

test('one to four flights are not yet compared with each other', () => {
  assert.equal(homeLead(week({ flights: 1 }), 1, today),
    'One flight in. From here on your flights are compared with you.');
  assert.equal(homeLead(week(), 4, today), '4 flights in. Trends start with your fifth.');
});

test('a trend says which way the numbers went', () => {
  assert.equal(rateTrend(180, 280), 'it was 280 over your first 10, so it came down');
  assert.equal(rateTrend(280, 180), 'it was 180 over your first 10, so it rose');
  assert.equal(rateTrend(182, 180), 'it was 180 over your first 10, so it stayed about the same');
  assert.equal(rateTrend(180, null), null);
});

test('a share says what could not be told', () => {
  assert.equal(shareText({ stable: 16, judged: 19, cantTell: 1 }), '16 of 19, 1 not judged');
  assert.equal(shareText({ stable: 2, judged: 2, cantTell: 0 }), '2 of 2');
  assert.equal(shareText({ stable: 0, judged: 0, cantTell: 3 }), 'Not judged');
  assert.equal(shareText({ stable: 0, judged: 0, cantTell: 0 }), 'Not enough flights yet');
});

test('block time against plan is over, under or as planned', () => {
  assert.equal(againstPlan(0.4), 'as planned');
  assert.equal(againstPlan(3), '3 min over plan');
  assert.equal(againstPlan(-4.2), '4 min under plan');
  assert.equal(againstPlan(null), 'no plan to compare');
});

test('goals are named in the pilot\'s words', () => {
  assert.equal(goalName({ id: 'stable', from: null, to: null }), 'Stable by 1,000 ft');
  assert.equal(goalName({ id: 'rate', from: 100, to: 250 }), 'Landing rate 100 to 250 ft/min');
  assert.equal(goalName({ id: 'descent', from: null, to: null }), 'Top of descent within 2 min of plan');
  assert.equal(goalName({ id: 'pushback', from: null, to: null }), 'Pushback within 45 min of Start');
});

const milestone = (over: Partial<InsightMilestone>): InsightMilestone => ({
  kind: 'firstFlight', date: '2026-05-09', code: null, from: null, to: null, value: null, count: null, type: null, ...over,
});

test('every milestone has a name and a when', () => {
  const told = (over: Partial<InsightMilestone>) => { const t = milestoneText(milestone(over), today); return [t.name, t.when]; };
  assert.deepEqual(told({ from: 'XAAA', to: 'XBBB' }), ['First flight in your logbook', 'Last night, XAAA to XBBB']);
  assert.deepEqual(told({}), ['First flight in your logbook', 'Last night']);
  assert.deepEqual(told({ kind: 'firstLanding', code: 'XBBB', value: 182 }), ['First landing at XBBB', 'Last night, 182 ft/min']);
  assert.deepEqual(told({ kind: 'firstLanding', code: 'XBBB' }), ['First landing at XBBB', 'Last night']);
  assert.deepEqual(told({ kind: 'firstType', type: 'XTWN', code: 'XX-ONE' }), ['First flight on the XTWN', 'Last night, XX-ONE']);
  assert.deepEqual(told({ kind: 'bandStreak', count: 9 }), ['9 landings in a row in your healthy band', 'Through last night']);
  assert.deepEqual(told({ kind: 'stableStreak', count: 5 }), ['5 stable approaches in a row', 'Through last night']);
  assert.deepEqual(told({ kind: 'flights', count: 50, date: '2026-04-02' }), ['50 flights', '2 Apr']);
  assert.deepEqual(told({ kind: 'hours', count: 100 }), ['100 hours in your logbook', 'Last night']);
  assert.deepEqual(told({ kind: 'bestScore', value: 97, code: 'XBBB' }), ['Best landing score so far: 97', 'Last night, into XBBB']);
  assert.deepEqual(told({ kind: 'bestScore', value: 97 }), ['Best landing score so far: 97', 'Last night']);
});

test('what a check caught is told in words', () => {
  assert.equal(caughtText({ date: today, what: 'planRead', note: null, stillSo: false }).title, 'A newer plan was read');
  assert.equal(caughtText({ date: today, what: 'callsign', note: 'Example note', stillSo: true }).title, 'The callsign differed');
  assert.equal(caughtText({ date: today, what: 'somethingNew', note: null, stillSo: true }).title, 'A check found a difference');
});
