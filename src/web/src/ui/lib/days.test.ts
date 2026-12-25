import assert from 'node:assert/strict';
import { test } from 'node:test';
import { daysOf, lastWeeks, weeksOf } from './days.ts';

test('a week is a column from Monday to Sunday, also over the turn of a year and a leap day', () => {
  // 1 January 2026 is a Thursday.
  assert.deepEqual(daysOf('2025-12-31', '2026-01-05').map((d) => [d.date, d.week, d.day]), [['2025-12-31', 0, 2], ['2026-01-01', 0, 3], ['2026-01-02', 0, 4], ['2026-01-03', 0, 5], ['2026-01-04', 0, 6], ['2026-01-05', 1, 0]]);
  assert.deepEqual([weeksOf('2025-12-31', '2026-01-05'), weeksOf('2026-01-05', '2026-01-11'), weeksOf('2025-01-10', '2026-01-10')], [2, 1, 53]);
  assert.deepEqual(daysOf('2028-02-28', '2028-03-01').map((d) => d.date), ['2028-02-28', '2028-02-29', '2028-03-01']);
});

test('the last weeks start on a Monday, and never before the first day', () => {
  assert.equal(lastWeeks('2025-01-10', '2026-01-10', 26), '2025-07-14');
  assert.equal(weeksOf(lastWeeks('2025-01-10', '2026-01-10', 26), '2026-01-10'), 26);
  assert.equal(lastWeeks('2025-12-30', '2026-01-10', 26), '2025-12-30');
});
