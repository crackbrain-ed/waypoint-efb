import assert from 'node:assert/strict';
import { test } from 'node:test';
import { briefBox, warningSay } from './brief.ts';
import { planFacts } from './stage/planFacts.ts';
import type { WarningAhead } from './state.ts';
import { load } from './testing/snapshots.ts';

Object.assign(globalThis, { __TABLET__: false });

test('the words of the warning change in steps of five minutes', () => {
  const w = (more: Partial<WarningAhead>): WarningAhead => ({ kind: 'turbulence', near: 'XAAAC', fromNm: 225, toNm: 300, text: '', ...more });
  assert.equal(warningSay(w({}), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 450 }), 450, 4), 'Severe turbulence near XAAAC in about 15 min.');
  assert.equal(warningSay(w({ fromNm: 215 }), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 4 }), 450), 'Severe turbulence near XAAAC in about 5 min.');
  assert.equal(warningSay(w({ fromNm: 0, kind: 'storms' }), 450), 'Thunderstorms warned here near XAAAC.');
  assert.equal(warningSay(w({ near: null }), null), 'Severe turbulence ahead.');
});

test("the plan's status names the plan once: in the briefing's line, and by the label of its row", () => {
  const s = load('starting-gone');
  s.flight!.brief = { kind: 'flight', lines: [], rows: [], foot: null } as unknown as NonNullable<typeof s.flight>['brief'];
  const row = { key: 'planStatus', icon: 'route', label: 'Plan', value: 'Not read again yet' };
  assert.equal(briefBox(s, [row])!.lines![0].text, 'Plan not read again yet.');
  assert.deepEqual(planFacts(s).filter((r) => r.wire === 'more.planStatus').map((r) => [r.label, r.text]), [['Plan', 'Not read again yet']]);
});
