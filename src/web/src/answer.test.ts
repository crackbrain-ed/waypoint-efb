import assert from 'node:assert/strict';
import { mock, test } from 'node:test';
import { CoreError, credentials, getAnswerPage, getAnswers, getApproaches, postAnswer, postSeen, postSetup, request, type SetupPost } from './answer.ts';
import { siteHost } from './setup.ts';
import { load } from './testing/snapshots.ts';
import { newest } from './useLiveState.ts';
// These tests are of the PC's page; pages/keptTablet.test.ts has the tablet's.
Object.assign(globalThis, { __TABLET__: false });

const question = load('interrupted-sim-closed').flight!.interruption!;
const reply = (result: () => Promise<Response>) => mock.method(globalThis, 'fetch', result);

test('an answer posts the question it answers and returns the new snapshot', async () => {
  const fetched = reply(async () => Response.json({ ok: 1 }));
  assert.deepEqual(await postAnswer('abc', 'resume', question), { ok: 1 });
  const [url, init] = fetched.mock.calls[0].arguments as [string, RequestInit];
  assert.equal(url, '/api/flights/abc/resume');
  assert.equal(init.method, 'POST');
  assert.deepEqual(init.headers, { 'Content-Type': 'application/json' });
  assert.deepEqual(JSON.parse(init.body as string), question);
  fetched.mock.restore();
});

test('a refusal is thrown in the core\'s words, silence as not answering', async () => {
  for (const [result, words] of [
    [async () => Response.json({ error: { message: 'The question changed.' } }, { status: 409 }), /The question changed\./],
    [async () => new Response('', { status: 500 }), /isn't answering/],
    [async () => { throw new TypeError('offline'); }, /isn't answering/],
  ] as const) {
    const fetched = reply(result);
    await assert.rejects(postAnswer('abc', 'end', question), words);
    fetched.mock.restore();
  }
});

test('an older snapshot is ignored, so a late message can\'t bring back the previous page', () => {
  const at = (now: string) => ({ ...load('sim-off'), now });
  const held = at('2026-01-10T10:00:05+00:00');
  assert.equal(newest(held, at('2026-01-10T10:00:04+00:00')), held);
  const same = at(held.now);
  assert.equal(newest(held, same), same);
  assert.equal(newest(null, held), held);
});

test('every setup post sends the version it was shown', async () => {
  const posts: SetupPost[] = [
    ['scenarios', { scenarios: ['justFly'] }], ['tools', { ticked: [] }], ['simbrief', { value: 'example-pilot', from: 'firstRun' }],
    ['simbrief/skip'], ['done', { later: true }],
  ];
  for (const what of posts) {
    const fetched = reply(async () => Response.json({ ok: 1 }));
    await postSetup('example-version', ...what);
    const [url, init] = fetched.mock.calls[0].arguments as [string, RequestInit];
    assert.equal(url, `/api/setup/${what[0]}`);
    assert.deepEqual(JSON.parse(init.body as string), { ...what[1], version: 'example-version' });
    fetched.mock.restore();
  }
});

test('a refusal carries its status, code and wait, and a token is sent only when there is one', async () => {
  const fetched = reply(async () => Response.json({ error: { code: 'pin-wait', message: 'Wait 30 s, then try again.' }, waitSeconds: 30 }, { status: 429 }));
  const error = await request('/api/lock/unlock').catch((e) => e);
  assert.ok(error instanceof CoreError);
  assert.deepEqual([error.message, error.status, error.code, error.waitSeconds], ['Wait 30 s, then try again.', 429, 'pin-wait', 30]);
  assert.equal((fetched.mock.calls[0].arguments[1] as RequestInit | undefined)?.headers, undefined);
  credentials.token = 'tok';
  await request('/api/state').catch(() => {});
  assert.deepEqual((fetched.mock.calls[1].arguments[1] as RequestInit).headers, { 'X-WayPoint-Token': 'tok' });
  credentials.token = null;
  fetched.mock.restore();
});

test('a type is encoded wherever an answer is asked for', async () => {
  const fetched = reply(async () => Response.json({})), type = 'X&Y =1';
  for (const ask of [() => getAnswerPage('landing', { type, range: 'all' }), () => getAnswers(type), () => postSeen('landing', type), () => getApproaches(type, 21, 'all')]) await ask();
  assert.deepEqual(fetched.mock.calls.map((c) => c.arguments[0 as never]), ['/landing?type=X%26Y%20%3D1&range=all', 's?type=X%26Y%20%3D1', '/landing/seen?type=X%26Y%20%3D1', '-'].map((end) => (end === '-' ? '/api/insights/approaches?type=X%26Y%20%3D1&count=21&range=all' : `/api/insights/answer${end}`)));
  fetched.mock.restore();
});

test('the core\'s one-line fix reaches the error the page throws', async () => {
  const real = globalThis.fetch;
  globalThis.fetch = (async () => new Response(JSON.stringify({ error: { code: 'phone-unavailable', message: 'Port in use.' }, fix: 'Start wayPoint with another --port.' }), { status: 503 })) as typeof fetch;
  try {
    const { postPhone } = await import('./answer.ts');
    await assert.rejects(postPhone(true), (e: { code: string; fix: string | null }) => e.code === 'phone-unavailable' && e.fix === 'Start wayPoint with another --port.');
  } finally { globalThis.fetch = real; }
});

test('the address of a crew site is shown by its host, one that is no address as it is', () => {
  assert.equal(siteHost('https://va.example.com/crew'), 'va.example.com');
  assert.equal(siteHost('https://site.1'), 'https://site.1');
  assert.equal(siteHost(null), undefined);
});
