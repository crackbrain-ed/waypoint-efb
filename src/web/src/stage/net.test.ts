// The online state: every case has exactly one, and one that can't be read is never said to be online or offline.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import '../testing/plugins.ts';
import { netState, netWords, type NetFacts, type NetState } from './net.ts';

const both = [true, false];
test('every case gives the first row that fits', () => {
  const seen = new Set<NetState>();
  for (const onNetwork of both) for (const connecting of both) for (const away of both) for (const dropped of both) for (const state of ['online', 'notConnected', 'unknown', undefined] as const) {
    const facts: NetFacts = { onNetwork, connecting, away, state, dropped };
    const rows: [NetState, boolean][] = [
      ['offline', !onNetwork], ['connecting', connecting], ['away', away], ['unknown', state === 'unknown' || state === undefined], ['online', state === 'online'],
      ['lost', state === 'notConnected' && dropped], ['notYet', state === 'notConnected' && !dropped],
    ];
    assert.equal(netState(facts), rows.find(([, fits]) => fits)![0], JSON.stringify(facts));
    seen.add(netState(facts));
  }
  assert.equal(seen.size, Object.keys(netWords).length, 'each state has a case and its words');
});
