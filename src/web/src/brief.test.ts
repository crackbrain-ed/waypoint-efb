import assert from 'node:assert/strict';
import { test } from 'node:test';
import { warningSay } from './brief.ts';
import type { WarningAhead } from './state.ts';

test('the words of the warning change in steps of five minutes', () => {
  const w = (more: Partial<WarningAhead>): WarningAhead => ({ kind: 'turbulence', near: 'XAAAC', fromNm: 225, toNm: 300, text: '', ...more });
  assert.equal(warningSay(w({}), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 215 }), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 4 }), 450), 'Severe turbulence near XAAAC in about 5 min.');
  assert.equal(warningSay(w({ fromNm: 0, kind: 'storms' }), 450), 'Thunderstorms warned here near XAAAC.');
  assert.equal(warningSay(w({ near: null }), null), 'Severe turbulence ahead.');
});
