import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  againstPlan, blockText, caughtText, dayName, dayText, goalName, milestoneText, rateTrend, RUN_RULE, shareText,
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
  assert.equal(goalName({ id: 'touchdown', from: null, to: null }), 'Soft or good touchdown');
  assert.equal(goalName({ id: 'rate', from: 100, to: 250 }), 'Landing rate 100 to 250 ft/min');
  assert.equal(goalName({ id: 'descent', from: null, to: null }), 'Top of descent within 2 min of plan');
  assert.equal(goalName({ id: 'pushback', from: null, to: null }), 'Off blocks within 45 min of Dispatch');
  assert.equal(goalName({ id: 'threshold', from: null, to: null }), 'Touchdown up to 2,500 ft past the threshold');
  assert.equal(goalName({ id: 'centreline', from: null, to: null }), 'Touchdown within 20 ft of the centreline');
});

const milestone = (over: Partial<InsightMilestone>): InsightMilestone => ({
  kind: 'firstFlight', date: '2026-05-09', code: null, from: null, to: null, value: null, count: null, type: null, ...over,
});

test('every milestone has a name and a when', () => {
  const told = (over: Partial<InsightMilestone>) => { const t = milestoneText(milestone(over), today); return [t.name, t.when]; };
  assert.deepEqual(told({ from: 'XAAA', to: 'XBBB' }), ['First flight in your logbook', 'Last night, XAAA to XBBB']);
  assert.deepEqual(told({}), ['First flight in your logbook', 'Last night']);
  assert.deepEqual(told({ kind: 'firstLanding', code: 'XBBB', value: 182 }), ['First landing with wayPoint at XBBB', 'Last night, 182 ft/min']);
  assert.deepEqual(told({ kind: 'firstLanding', code: 'XBBB' }), ['First landing with wayPoint at XBBB', 'Last night']);
  assert.deepEqual(told({ kind: 'firstType', type: 'XTWN', code: 'XX-ONE' }), ['First flight on the XTWN with wayPoint', 'Last night, XX-ONE']);
  assert.deepEqual(told({ kind: 'bandStreak', count: 9 }), ['9 soft or good in a row', 'Through last night']);
  assert.deepEqual(told({ kind: 'stableStreak', count: 5 }), ['5 stable approaches in a row', 'Through last night']);
  assert.deepEqual(told({ kind: 'flights', count: 50, date: '2026-04-02' }), ['50 flights', '2 Apr']);
  assert.deepEqual(told({ kind: 'hours', count: 100 }), ['100 hours in your logbook', 'Last night']);
  assert.deepEqual(told({ kind: 'bestScore', value: 97, code: 'XBBB' }), ['Best landing score so far: 97', 'Last night, into XBBB']);
  assert.deepEqual(told({ kind: 'bestScore', value: 97 }), ['Best landing score so far: 97', 'Last night']);
});

test('the rule of a run says that a run and a milestone can have changed once', () => {
  assert.match(RUN_RULE, /a run and its milestone can have changed once, and one already reached can be gone where its landings have no G\.$/);
});

test('what a check caught is told in words', () => {
  assert.equal(caughtText({ date: today, what: 'planRead', note: null, stillSo: false }).title, 'A newer plan was read');
  assert.equal(caughtText({ date: today, what: 'callsign', note: 'Example note', stillSo: true }).title, 'The callsign differed');
  assert.equal(caughtText({ date: today, what: 'somethingNew', note: null, stillSo: true }).title, 'A check found a difference');
});
