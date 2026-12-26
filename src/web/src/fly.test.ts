import assert from 'node:assert/strict';
import { test } from 'node:test';
import { listCalls } from './answer.ts';
import { chainFor, chainProgress, durationWords, flownMeta, hoursWords, nationalPrefix } from './flyModel.ts';
import { load } from './testing/snapshots.ts';

Object.assign(globalThis, { __TABLET__: false });

test("the events presses post wayPoint's own fixed routes, without an address", async () => {
  const posted: [string, string | undefined][] = [];
  const real = globalThis.fetch;
  globalThis.fetch = (async (path: string, init?: RequestInit) => {
    posted.push([path, init?.body as string | undefined]);
    return new Response('{}', { status: 200, headers: { 'Content-Type': 'application/json' } });
  }) as typeof fetch;
  try {
    await listCalls.readEvents!(true);
    await listCalls.readNetworkEvents!();
    await listCalls.open!();
  } finally { globalThis.fetch = real; }
  assert.deepEqual(posted.map(([path]) => path), ['/api/airline/events/read', '/api/events/read', '/api/airline/open']);
  for (const [, body] of posted) assert.doesNotMatch(body ?? '', /:\/\/|host|url/);
  assert.equal(posted[0][1], '{"again":true}');
});

test('the chain follows the flight: booking, plan, filing, starting and connect, each from what the flight says', () => {
  for (const [name, states] of [
    ['vamsys-window-working', ['working', 'waiting']],
    ['vamsys-window-stopped', ['needs', 'waiting']],
    ['vamsys-window-booked', ['done', 'working']],
  ] as const) {
    const s = load(name);
    assert.deepEqual(chainProgress(s, 'Sim').slice(0, 2).map((step) => step.state), states, name);
  }
  assert.deepEqual(chainFor('vamsysOffline', 'Sim').map((s) => s.id), ['book', 'plan', 'start']);
  assert.deepEqual(chainFor('justFly', 'Sim').map((s) => s.id), ['start', 'record']);
  assert.equal(durationWords('2:09'), '2 h 09');
  assert.equal(durationWords('about two hours'), 'about two hours');
  assert.equal(hoursWords(null), null);
  assert.equal(flownMeta({ from: 'A', to: 'B', times: 1, last: '2025-12-02', blockMinutes: null }), 'Once · 2 Dec');
});

test('a registration has a national part, with or without a hyphen', () => {
  assert.deepEqual(['X-EXMP', 'Y7123AB', 'YY-ABC', '123'].map(nationalPrefix), ['X', 'Y', 'YY', null]);
});
