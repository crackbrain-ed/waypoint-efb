// The reader of the version list, against saved answers. Nothing here touches the network: the fetching is handed in.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { HOST, KEEP, NotMade, REASONS, SIZE_LIMIT, SOURCES, TIME_LIMIT, allowed, compare, isList, main, make, seenWith } from './read.mjs';

const read = (name) => readFileSync(new URL(name, import.meta.url), 'utf8');
const row = ({ id, address }, verdict = 'ok') => `| ${id} | ${verdict} | ${address} | the rest |`;
const TERMS = ['| id | verdict | address |', '|---|---|---|', ...SOURCES.map((source) => row(source))].join('\n');
const TODAY = '2026-12-27';
const TOKEN = 'planted-token';
const VERSIONS = { any2gsx: '0.5.6', simtoolkitpro: '1.3.6', fsltl: '2.1.2' };
const RELEASES = ['simtoolkitpro', 'fsltl'];
const ADDRESSES = SOURCES.map((source) => source.address);
const source = (id) => SOURCES.find((one) => one.id === id);

/** The saved answers, with some of them changed; `asked` holds what was asked for. */
function web(changed = {}) {
  const asked = [];
  const get = async (address, how) => {
    asked.push({ address, how });
    const { id } = SOURCES.find((one) => one.address === address);
    return changed[id] ? changed[id]() : new Response(read(`fixtures/${id}.json`));
  };
  return { get, asked };
}

const app = (...seen) => ({ version: seen.at(-1)[0], seen: seen.map(([version, day]) => ({ version, day })) });
const OLD = {
  made: '2026-12-26',
  apps: {
    any2gsx: app(['0.5.4', '2026-12-01'], ['0.5.5', '2026-12-10']),
    simtoolkitpro: app(['1.3.5', '2026-12-02']),
    fsltl: app(['2.1.1', '2026-12-03']),
  },
};
const run = (changed, old = OLD) => make({ terms: TERMS, old, today: TODAY, get: web(changed).get });

const answer = (body) => () => new Response(typeof body === 'string' ? body : JSON.stringify(body));
const file = (text) => ({ encoding: 'base64', content: Buffer.from(text).toString('base64') });
const release = (tag, more) => ({ tag_name: tag, draft: false, prerelease: false, ...more });
/** This text in the place of the version, as each source would bring it. */
const planted = {
  any2gsx: (text) => answer(file(JSON.stringify({ Version: text }))),
  simtoolkitpro: (text) => answer(release(`v${text}`)),
  fsltl: (text) => answer(release(text)),
};

/** One source fails with this reason: it keeps what it had, and the others are read. */
async function fails(id, how, reason) {
  const { get, asked } = web({ [id]: how });
  const { list, failed } = await make({ terms: TERMS, old: OLD, today: TODAY, get });
  assert.deepEqual(failed, [{ id, reason }]);
  assert.ok(REASONS.includes(reason));
  assert.deepEqual(list.apps[id], OLD.apps[id]);
  for (const other of SOURCES.filter((one) => one.id !== id)) assert.equal(list.apps[other.id].version, VERSIONS[other.id]);
  assert.ok(isList(list));
  assert.deepEqual(asked.map((one) => one.address), ADDRESSES);
}

test('the saved answer of each source gives its version', async () => {
  const { list, failed } = await make({ terms: TERMS, firstRun: true, today: TODAY, get: web().get });
  assert.deepEqual(failed, []);
  assert.deepEqual(list, { made: TODAY, apps: Object.fromEntries(SOURCES.map(({ id }) => [id, app([VERSIONS[id], TODAY])])) });
});

test('each source is asked once, with a plain client name and a time limit, and nothing is followed', async (t) => {
  const limits = t.mock.method(AbortSignal, 'timeout');
  const { get, asked } = web();
  await make({ terms: TERMS, old: OLD, today: TODAY, get });
  assert.deepEqual(asked.map((one) => one.address), ADDRESSES);
  for (const { how } of asked) {
    assert.equal(how.redirect, 'manual');
    assert.deepEqual(Object.keys(how).sort(), ['headers', 'redirect', 'signal']);
    assert.deepEqual(Object.keys(how.headers), ['user-agent']);
    assert.ok(how.signal instanceof AbortSignal);
  }
  assert.deepEqual(limits.mock.calls.map((call) => call.arguments[0]), SOURCES.map(() => TIME_LIMIT));
});

test('L1-R1, L2-R4: each source has its row with "ok" in sources.md', () => {
  allowed(SOURCES, read('sources.md'));
});

/** The run stops before anything is asked. */
async function stops(sources, terms) {
  const { get, asked } = web();
  await assert.rejects(make({ sources, terms, old: OLD, today: TODAY, get, token: TOKEN }), NotMade);
  assert.deepEqual(asked, []);
}

test('L1-R1, L2-R4: a source without its own row with "ok" stops the run before anything is asked', async () => {
  const fsltl = source('fsltl');
  await stops([...SOURCES, { ...fsltl, id: 'planted' }], TERMS);
  await stops([{ ...fsltl, address: `${HOST}repos/example/other/releases/latest` }], TERMS);
  await stops(SOURCES, TERMS.replace(row(fsltl), row(fsltl, 'no')));
  await stops(SOURCES, TERMS.replace(row(fsltl), row(fsltl, 'ok, waits for question 1')));
  await stops(SOURCES, `${TERMS}\n${row(fsltl, 'no')}`);
  await stops(SOURCES, '');
});

test('L1-R1, L2-R4: a row counts however it is written, and not in a comment or a code block', async () => {
  const fsltl = source('fsltl');
  const ok = row(fsltl);
  const no = row(fsltl, 'no');
  for (const other of [`  ${no}`, `\t${no}`, no.slice(2, -2), no.replace('fsltl', '**fsltl**'), no.replace('fsltl', '`fsltl`'), ok.replace('fsltl', '__fsltl__')]) await stops(SOURCES, `${TERMS}\n${other}`);
  for (const hidden of [`<!-- ${ok} -->`, `<!--\n${ok}\n-->`, `<!--\n${ok}`, `\`\`\`\n${ok}\n\`\`\``, `~~~text\n${ok}\n~~~`, `\`\`\`\n${ok}`]) await stops(SOURCES, TERMS.replace(ok, hidden));
  allowed(SOURCES, `\`\`\`\n${no}\n\`\`\`\n<!-- ${no} -->\n${TERMS.replace(ok, `  ${ok.replace('fsltl', '**fsltl**')}`)}`);
});

test('the token goes to the one host alone, as the authorization header', async () => {
  const { get, asked } = web();
  await make({ terms: TERMS, old: OLD, today: TODAY, get, token: TOKEN });
  for (const { address, how } of asked) {
    assert.equal(new URL(address).origin, 'https://api.github.com');
    assert.ok(!address.includes(TOKEN));
    assert.deepEqual(Object.keys(how.headers).sort(), ['authorization', 'user-agent']);
    assert.equal(how.headers.authorization, `Bearer ${TOKEN}`);
    assert.ok(!how.headers['user-agent'].includes(TOKEN));
  }
  for (const address of ['https://example.com/releases/latest', 'http://api.github.com/repos/a/b/releases/latest', 'https://api.github.com.example.com/x', 'https://api.github.com@example.com/x']) {
    const other = { ...source('fsltl'), address };
    await stops([other], row(other));
  }
});

test('L2-R1: text in the place of the version never reaches the list', async () => {
  for (const { id } of SOURCES) {
    for (const text of ['<script>alert(1)</script>', 'https://example.com/x', '1.2.3 <b>', '1.2.3-beta', '1.2', '1.2.3.4', '01.2.3', '1.2.3\n', '9'.repeat(60), `1.2.${'9'.repeat(58)}`]) {
      await fails(id, planted[id](text), 'misfit');
    }
  }
  await fails('simtoolkitpro', answer(release('1.3.7')), 'misfit');
});

test('an answer that holds no version', async () => {
  for (const { id } of SOURCES) {
    for (const body of ['', '{', 'null', '[]', '{}', '<html>1.2.3</html>', '{"message":"9.9.9"}']) await fails(id, answer(body), 'noVersion');
  }
  for (const id of RELEASES) for (const tag of ['', null, 9, ['9.9.9']]) await fails(id, answer(release(tag)), 'noVersion');
  for (const text of ['', '9.9.9', 'null', '{"Release":"9.9.9"}', '{"Version":9}']) await fails('any2gsx', answer(file(text)), 'noVersion');
  await fails('any2gsx', answer({ ...file('{"Version":"9.9.9"}'), encoding: 'none' }), 'noVersion');
});

test('a draft or a pre-release is not taken, and neither is one that does not say', async () => {
  const tags = { simtoolkitpro: 'v9.9.9', fsltl: '9.9.9' };
  for (const id of RELEASES) {
    for (const more of [{ draft: true }, { prerelease: true }, { draft: undefined }, { prerelease: undefined }]) await fails(id, answer(release(tags[id], more)), 'noVersion');
  }
});

/** An endless answer that counts how much of it was taken. */
function endless(status, headers) {
  const taken = { bytes: 0, ended: false };
  const body = new ReadableStream({
    pull(to) { taken.bytes += 65536; to.enqueue(new Uint8Array(65536).fill(32)); },
    cancel() { taken.ended = true; },
  }, { highWaterMark: 0 });
  return { taken, answer: () => new Response(body, { status, headers }) };
}

test('L2-R2: a redirect is a failure, on the same host too, and nothing of it is read', async () => {
  for (const { id, address } of SOURCES) {
    for (const location of ['https://example.com/setup.exe', address, `${HOST}repositories/1/releases/latest`]) {
      for (const status of [301, 302, 307, 308]) {
        const large = endless(status, { location });
        await fails(id, large.answer, 'redirect');
        assert.deepEqual(large.taken, { bytes: 0, ended: true });
      }
    }
  }
});

test('L2-R2: an answer above the size limit is cut off', async () => {
  for (const { id } of SOURCES) {
    const large = endless(200);
    await fails(id, large.answer, 'tooLarge');
    assert.ok(large.taken.ended);
    assert.ok(large.taken.bytes <= SIZE_LIMIT + 65536);
    // A whole answer of 2 MiB with a good version in it.
    await fails(id, answer(read(`fixtures/${id}.json`).padEnd(2 * 1024 * 1024)), 'tooLarge');
  }
});

test('L2-R3: a source that can not be reached keeps its version and days, and the others go on', async () => {
  for (const { id } of SOURCES) {
    await fails(id, () => { throw new Error('planted text'); }, 'notReached');
    for (const status of [401, 403, 404, 429, 500]) await fails(id, () => new Response('', { status }), 'notReached');
    await fails(id, () => new Response(new ReadableStream({ pull(to) { to.error(new Error('planted text')); } })), 'notReached');
  }
});

test('a source that never answered yet is not in the list, and a source that was taken out leaves it', async () => {
  const { any2gsx, ...rest } = OLD.apps;
  const { list } = await run({ any2gsx: answer('') }, { made: OLD.made, apps: { ...rest, gone: any2gsx } });
  assert.deepEqual(Object.keys(list.apps), RELEASES);
});

test('a new version is added with today, and the eleventh pushes the first out', async () => {
  const { list } = await run();
  assert.deepEqual(list.apps.any2gsx, app(['0.5.4', '2026-12-01'], ['0.5.5', '2026-12-10'], ['0.5.6', TODAY]));
  const full = Array.from({ length: KEEP }, (_, i) => ({ version: `1.0.${i}`, day: '2026-12-01' }));
  assert.deepEqual(seenWith(full, '1.0.10', TODAY), [...full.slice(1), { version: '1.0.10', day: TODAY }]);
});

test('the same version changes nothing', async () => {
  const old = { made: OLD.made, apps: { ...OLD.apps, any2gsx: app(['0.5.5', '2026-12-10'], ['0.5.6', '2026-12-20']) } };
  assert.deepEqual((await run({}, old)).list.apps.any2gsx, old.apps.any2gsx);
});

test('a version taken back drops the higher ones, and keeps its day when it was seen', () => {
  const { seen } = app(['1.0.8', '2026-12-01'], ['1.0.9', '2026-12-05'], ['1.0.10', '2026-12-09'], ['1.1.0', '2026-12-12']);
  assert.deepEqual(seenWith(seen, '1.0.9', TODAY), seen.slice(0, 2));
  assert.deepEqual(seenWith(seen, '1.0.7', TODAY), [{ version: '1.0.7', day: TODAY }]);
  assert.deepEqual(seenWith([seen[0], seen[3]], '1.0.9', TODAY), [seen[0], { version: '1.0.9', day: TODAY }]);
});

test('versions are compared as numbers', () => {
  assert.equal(compare('1.0.10', '1.0.9'), 1);
  assert.equal(compare('1.9.9', '2.0.0'), -1);
  assert.equal(compare('1.2.0', '1.2.0'), 0);
});

test('only ids, versions and days make a list', () => {
  assert.ok(isList(OLD));
  const entry = { version: '1.0.0', day: '2026-12-01' };
  const list = (apps) => ({ made: '2026-12-26', apps });
  const one = (changed) => list({ example: { version: '1.0.0', seen: [entry], ...changed } });
  assert.ok(isList(one({})));
  for (const broken of [
    null, [], 'text', {}, { made: '2026-12-26' }, list({}), list(null), list([]), list([one({}).apps.example]),
    { ...OLD, made: '2026-02-30' }, { ...OLD, made: '2026-13-01' }, { ...OLD, made: 'today' }, { ...OLD, made: '2026-12-01' }, { ...OLD, more: 1 },
    list({ 'an id': app(['1.0.0', '2026-12-01']) }), list({ example: null }),
    one({ name: 'x' }), one({ version: '1.0.1' }), one({ seen: [] }), one({ seen: {} }), one({ seen: [null] }), one({ seen: [{ ...entry, address: 'x' }] }),
    one({ version: '1.0.0b', seen: [{ ...entry, version: '1.0.0b' }] }), one({ version: 1, seen: [{ ...entry, version: 1 }] }),
    one({ version: '1.0.0.0.0.0.0.0.0.0.0.0.0', seen: [{ ...entry, version: '1.0.0.0.0.0.0.0.0.0.0.0.0' }] }), one({ seen: [{ ...entry, day: '2026-12-27' }] }),
    one({ seen: [entry, entry] }), one({ seen: [{ ...entry, version: '1.0.1' }, entry] }), one({ seen: [{ version: '0.9.0', day: '2026-12-02' }, entry] }),
    one({ version: '11.0.0', seen: Array.from({ length: KEEP + 1 }, (_, i) => ({ ...entry, version: `${i + 1}.0.0` })) }),
  ]) assert.ok(!isList(broken), JSON.stringify(broken));
});

/** A run of the script in a folder of its own, with the old list as a text or left out. */
async function called(t, { old, args = [], changed, today = TODAY, terms = TERMS, before = () => {} }) {
  const folder = mkdtempSync(join(tmpdir(), 'wp-app-versions-'));
  t.after(() => rmSync(folder, { recursive: true, force: true }));
  const out = join(folder, 'new.json');
  if (old !== undefined) writeFileSync(join(folder, 'old.json'), old);
  if (terms !== null) writeFileSync(join(folder, 'terms.md'), terms);
  before(out);
  const said = [];
  const say = (line) => said.push(line);
  const { get, asked } = web(changed);
  const code = await main(['--out', out, ...args.map((arg) => ({ OLD: join(folder, 'old.json'), OUT: out }[arg] ?? arg))], { get, token: TOKEN, termsFile: join(folder, 'terms.md'), today, say, complain: say });
  return { code, said, asked, written: existsSync(out) ? readFileSync(out, 'utf8') : null };
}

test('L2-R5: without the list of the day before, or with a broken one, nothing is written', async (t) => {
  for (const how of [
    {}, { args: ['--old', 'OLD'] }, { args: ['--old', ''] }, { args: ['--old', 'OLD', '--first-run'], old: JSON.stringify(OLD) }, { args: ['--first'] },
    ...['', '{', 'null', '{}', '404: Not Found', '{"made":"2026-12-26","apps":{}}', JSON.stringify(OLD).replace('2026-12-10', 'planted text')].map((old) => ({ old, args: ['--old', 'OLD'] })),
  ]) {
    const { code, said, asked, written } = await called(t, how);
    assert.equal(code, 1);
    assert.equal(written, null);
    assert.deepEqual(asked, []);
    assert.equal(said.length, 1);
    assert.doesNotMatch(said[0], /planted|404|JSON|old\.json/);
  }
});

test('a list that does not fit is not written: nothing read on the first run, or a day after today', async (t) => {
  const nothing = Object.fromEntries(SOURCES.map(({ id }) => [id, () => new Response('', { status: 500 })]));
  for (const how of [{ args: ['--first-run'], changed: nothing }, { args: ['--old', 'OLD'], old: JSON.stringify(OLD), today: '2026-12-05' }]) {
    const { code, written } = await called(t, how);
    assert.equal(code, 1);
    assert.equal(written, null);
  }
});

test('the run writes the list and names a failed source by its id and its reason alone', async (t) => {
  const { code, said, written } = await called(t, { args: ['--old', 'OLD'], old: JSON.stringify(OLD), changed: { fsltl: planted.fsltl('planted-text') } });
  assert.equal(code, 0);
  assert.deepEqual(said, ['fsltl misfit']);
  assert.doesNotMatch(written, /planted/);
  assert.deepEqual(JSON.parse(written).apps.fsltl, OLD.apps.fsltl);
  const first = await called(t, { args: ['--first-run'] });
  assert.equal(first.code, 0);
  assert.deepEqual(first.said, []);
  assert.equal(JSON.parse(first.written).made, TODAY);
});

test('the list is written whole or not at all, also over the old one', async (t) => {
  const old = JSON.stringify(OLD);
  // The writing beside the list fails here: what stood there stays.
  const broken = await called(t, { args: ['--old', 'OLD'], old, before: (out) => { writeFileSync(out, old); mkdirSync(`${out}.tmp`); } });
  assert.deepEqual([broken.code, broken.written, broken.said], [1, old, ['The list could not be made.']]);
  let at;
  const over = await called(t, { args: ['--old', 'OUT'], before: (out) => { at = out; writeFileSync(out, old); } });
  assert.equal(over.code, 0);
  assert.equal(JSON.parse(over.written).made, TODAY);
  assert.ok(!existsSync(`${at}.tmp`));
});

test('without sources.md the run ends with one fixed line', async (t) => {
  const { code, said, asked, written } = await called(t, { args: ['--first-run'], terms: null });
  assert.deepEqual([code, said, asked, written], [1, ['The list could not be made.'], [], null]);
});

test('the token is in no output, no error and no list, even when an answer or an error holds it', async (t) => {
  const printed = [];
  for (const method of ['log', 'info', 'warn', 'error', 'debug']) t.mock.method(console, method, (...what) => printed.push(...what));
  const throws = () => { throw new Error(`Headers: Bearer ${TOKEN}`); };
  for (const changed of [{ fsltl: planted.fsltl(TOKEN) }, { fsltl: throws }, Object.fromEntries(SOURCES.map(({ id }) => [id, throws]))]) {
    const { said, asked, written } = await called(t, { args: ['--first-run'], changed });
    assert.equal(asked[0].how.headers.authorization, `Bearer ${TOKEN}`);
    assert.ok(said.length > 0);
    assert.ok(!JSON.stringify([said, written]).includes(TOKEN));
  }
  assert.deepEqual(printed, []);
});

test('called without its options the script itself ends with 1', () => {
  const { status, stdout, stderr } = spawnSync(process.execPath, [fileURLToPath(new URL('read.mjs', import.meta.url))], { encoding: 'utf8', env: { ...process.env, GITHUB_TOKEN: TOKEN } });
  assert.equal(status, 1);
  assert.equal(stdout, '');
  assert.match(stderr, /^Call it with --out/);
  assert.ok(!stderr.includes(TOKEN));
});
