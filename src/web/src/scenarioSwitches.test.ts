import assert from 'node:assert/strict';
import { test } from 'node:test';
import { scenarioFor, switchesOf, type FlightKind } from './viewModel.ts';

test('the two switches name every scenario and no other', () => {
  const all = (['airline', 'planned', 'free'] as FlightKind[]).flatMap((kind) => [true, false].map((online) => scenarioFor(kind, online)));
  assert.deepEqual([...new Set(all)], ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly']);
  for (const id of all) assert.equal(scenarioFor(switchesOf(id).kind, switchesOf(id).online), id);
});
