// The daily run, .github/workflows/app-versions.yml: who may do what, and its scripts run for real against a repository in a temp folder.
// Nothing here touches the network: GitHub's git is a bare repository, its API a server on this PC, and the sources give saved answers.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { describe, test } from 'node:test';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { Script } from 'node:vm';
import { REASONS, SOURCES, isList } from './read.mjs';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
const TEXT = readFileSync(join(ROOT, '.github/workflows/app-versions.yml'), 'utf8').replaceAll('\r\n', '\n');
const TOKEN = 'planted-token';
const DAY = 86_400_000;
const day = (ago) => new Date(Date.now() - ago * DAY).toISOString().slice(0, 10);

/** The small part of YAML the workflow is written in: maps, lists of maps, one-line values and blocks after "|". Anything else is an error. */
function yaml(text) {
  const lines = text.split('\n');
  let at = 0;
  const depth = (line) => line.match(/^ */)[0].length;
  const skip = () => { while (at < lines.length && /^ *(#.*)?$/.test(lines[at])) at++; };
  const value = (raw) => {
    const quoted = raw.match(/^'([^']*)'(?: +#.*)?$/);
    if (quoted) return quoted[1];
    const plain = raw.replace(/ +#.*$/, '');
    if (plain === '{}') return {};
    if (/^[&*!|>{}[\]"'%@`]/.test(plain) || /: |:$/.test(plain)) throw new Error(`Not read here: ${raw}`);
    return plain;
  };
  const block = (indent) => {
    const taken = [];
    for (; at < lines.length && (lines[at] === '' || depth(lines[at]) >= indent); at++) taken.push(lines[at].slice(indent));
    return `${taken.join('\n').trimEnd()}\n`;
  };
  function node(indent) {
    if (lines[at].startsWith('- ', indent)) {
      const list = [];
      for (skip(); at < lines.length && depth(lines[at]) === indent && lines[at].startsWith('- ', indent); skip()) {
        lines[at] = `${lines[at].slice(0, indent)}  ${lines[at].slice(indent + 2)}`;
        list.push(node(indent + 2));
      }
      return list;
    }
    const map = {};
    for (skip(); at < lines.length && depth(lines[at]) === indent; skip()) {
      const [, key, raw] = lines[at].slice(indent).match(/^([\w.:/-]+):(?: +(.*))?$/) ?? [];
      if (!key || Object.hasOwn(map, key)) throw new Error(`Not read here: ${lines[at]}`);
      at++;
      if (raw === '|') map[key] = block(indent + 2);
      else if (raw && !raw.startsWith('#')) map[key] = value(raw);
      else {
        skip();
        map[key] = at < lines.length && depth(lines[at]) > indent ? node(depth(lines[at])) : '';
      }
    }
    return map;
  }
  skip();
  const all = node(0);
  if (at < lines.length) throw new Error(`Not read here: ${lines[at]}`);
  return all;
}

const without = (object, ...keys) => Object.fromEntries(Object.entries(object).filter(([key]) => !keys.includes(key)));
const count = (text, what) => text.split(what).length - 1;

/** Who may do what. Throws at the first thing that is not as it must be. */
function check(text) {
  const flow = yaml(text);
  assert.deepEqual(Object.keys(flow), ['name', 'on', 'permissions', 'concurrency', 'defaults', 'env', 'jobs']);
  assert.deepEqual(flow.on, { schedule: [{ cron: '37 4 * * *' }], workflow_dispatch: '' });
  assert.deepEqual(flow.permissions, {});
  assert.deepEqual(flow.concurrency, { group: 'app-versions', 'cancel-in-progress': 'false' });
  assert.deepEqual(flow.env, { REPOSITORY: 'https://github.com/crackbrain-ed/waypoint-efb', GIT_TERMINAL_PROMPT: '0' });
  assert.deepEqual(Object.keys(flow.jobs), ['read', 'write']);
  const { read, write } = flow.jobs;
  const own = { 'runs-on': 'ubuntu-24.04' };

  assert.deepEqual(without(read, 'steps', 'timeout-minutes'), {
    ...own, if: "github.repository == 'crackbrain-ed/waypoint-efb'", permissions: { contents: 'read' },
    outputs: { on: '${{ steps.old.outputs.on }}', base: '${{ steps.old.outputs.base }}', list: '${{ steps.new.outputs.list }}', failed: '${{ steps.new.outputs.failed }}' },
  });
  assert.deepEqual(without(write, 'steps', 'timeout-minutes'), {
    ...own, needs: 'read', if: "needs.read.outputs.on == 'true'", permissions: { contents: 'write', issues: 'write' },
  });

  // The token: the reader gets the one that only reads; the push and the issues get the one that writes.
  const [old, fetched, tests, sources] = read.steps;
  assert.equal(read.steps.length, 4);
  const on = "steps.old.outputs.on == 'true'";
  assert.deepEqual(without(old, 'name', 'run'), { id: 'old' });
  assert.deepEqual(without(fetched, 'name', 'uses'), { if: on, with: { ref: 'dev', 'sparse-checkout': 'tools/app-versions', 'persist-credentials': 'false' } });
  assert.deepEqual(without(tests, 'name'), { if: on, run: 'node --test tools/app-versions/read.test.mjs' });
  assert.deepEqual(without(sources, 'name', 'run'), { if: on, id: 'new', env: { FIRST: '${{ steps.old.outputs.first }}', GITHUB_TOKEN: '${{ github.token }}' } });
  const [shape, push, issues] = write.steps;
  assert.equal(write.steps.length, 3);
  const bot = { NAME: 'github-actions[bot]', EMAIL: '41898282+github-actions[bot]@users.noreply.github.com' };
  assert.deepEqual(without(shape, 'name', 'run'), { shell: 'node {0}', env: { LIST: '${{ needs.read.outputs.list }}' } });
  assert.deepEqual(without(push, 'name', 'run'), {
    env: {
      BASE: '${{ needs.read.outputs.base }}', TOKEN: '${{ github.token }}',
      GIT_CONFIG_COUNT: '1', GIT_CONFIG_KEY_0: 'credential.https://github.com.helper', GIT_CONFIG_VALUE_0: '!f() { echo username=x-access-token; echo "password=$TOKEN"; }; f',
      GIT_AUTHOR_NAME: bot.NAME, GIT_AUTHOR_EMAIL: bot.EMAIL, GIT_COMMITTER_NAME: bot.NAME, GIT_COMMITTER_EMAIL: bot.EMAIL,
    },
  });
  assert.deepEqual(without(issues, 'name', 'run'), {
    shell: 'node {0}',
    env: { FAILED: '${{ needs.read.outputs.failed }}', ISSUES: 'https://api.github.com/repos/crackbrain-ed/waypoint-efb/issues', TOKEN: '${{ github.token }}' },
  });
  assert.doesNotMatch(text, /secrets/i);

  // Every action is pinned by its commit, and the job that writes has none.
  const steps = [...read.steps, ...write.steps];
  for (const { uses } of steps.filter((step) => 'uses' in step)) assert.match(uses, /^actions\/checkout@[0-9a-f]{40}$/);
  assert.equal(steps.filter((step) => 'uses' in step).length, 1);
  // Nothing foreign is put into a script, and none installs or fetches a program.
  for (const { run } of steps.filter((step) => 'run' in step)) {
    assert.ok(!run.includes('${{'));
    assert.doesNotMatch(run, /\b(npm|npx|pip|apt|apt-get|curl|wget|gh|eval)\b/);
  }

  // What writes runs no file of the repository and lays none out.
  const commands = push.run.replace(/^#.*/gm, '').split(/\n|\$\(|[;|&`]+/).map((part) => part.trim().replace(/^(if|then|else) /, '').match(/^(git )?[^\s)]+/)?.[0])
    .filter((command) => command && !/^\w+=$/.test(command));
  assert.deepEqual([...new Set(commands)].sort(), ['[', 'cd', 'echo', 'exit', 'fi', 'git commit-tree', 'git fetch', 'git hash-object', 'git init', 'git push', 'git read-tree', 'git rev-parse', 'git update-index', 'git write-tree', 'then']);
  assert.deepEqual([...`${shape.run}${issues.run}`.matchAll(/require\(.*?\)|\bimport\b/g)].map(([what]) => what), ["require('node:fs')"]);
  assert.doesNotMatch(`${shape.run}${issues.run}`, /child_process|getBuiltinModule/);
  // One push, to the one branch, and never by force. One file.
  assert.equal(count(text, 'git push'), 1);
  assert.ok(push.run.endsWith('\ngit push --quiet "$REPOSITORY" "$commit:refs/heads/app-versions"\n'));
  assert.equal(count(text, 'git update-index'), 1);
  assert.ok(push.run.includes('\ngit update-index --add --cacheinfo "100644,$blob,app-versions.json"\n'));
  return flow;
}

const FLOW = check(TEXT);
const [OLD_STEP, , , READ_STEP] = FLOW.jobs.read.steps;
const [SHAPE_STEP, PUSH_STEP, ISSUE_STEP] = FLOW.jobs.write.steps;

test('L3-R1, L3-R2, L3-R3: a workflow that may do more, writes elsewhere or takes an unpinned action is refused', () => {
  const changes = [
    ['permissions: {}', 'permissions: write-all'],
    ['      contents: read\n', '      contents: write\n'],
    ['      contents: read\n', '      contents: read\n      issues: write\n'],
    ['      issues: write\n', '      issues: write\n      actions: write\n'],
    ['persist-credentials: false', 'persist-credentials: true'],
    ['          persist-credentials: false\n', ''],
    ['          FIRST: ${{', '          KEY: ${{ secrets.KEY }}\n          FIRST: ${{'],
    ['        run: node --test', '        env:\n          GITHUB_TOKEN: ${{ github.token }}\n        run: node --test'],
    ['@3d3c42e5aac5ba805825da76410c181273ba90b1', '@v7'],
    ['@3d3c42e5aac5ba805825da76410c181273ba90b1', '@3d3c42e'],
    ['    steps:\n      - name: Check the list', '    steps:\n      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1\n      - name: Check the list'],
    ['$commit:refs/heads/app-versions"', '$commit:refs/heads/main"'],
    ['"$commit:refs', '"+$commit:refs'],
    ['git push --quiet', 'git push --quiet --force'],
    ['git push --quiet "$REPOSITORY"', 'git push --quiet "$REPOSITORY" "$commit:refs/heads/dev"\n          git push --quiet "$REPOSITORY"'],
    ['$blob,app-versions.json"', '$blob,README.md"'],
    ['          git read-tree "$base"\n', '          git read-tree "$base"\n          git checkout "$base" -- .\n'],
    ['          git read-tree "$base"\n', '          git read-tree "$base"\n          bash run.sh\n'],
    ['          git read-tree "$base"\n', '          git read-tree "$base"\n          x=$(node tools/app-versions/read.mjs)\n'],
    ["require('node:fs')", "require('./tools/app-versions/read.mjs')"],
    ['if [ "$base" != "$BASE" ]', 'if [ "$base" != "${{ needs.read.outputs.base }}" ]'],
    ['cancel-in-progress: false', 'cancel-in-progress: true'],
    ['  workflow_dispatch:\n', '  workflow_dispatch:\n  pull_request_target:\n'],
  ];
  for (const [from, to] of changes) {
    assert.ok(TEXT.includes(from), from);
    assert.throws(() => check(TEXT.replace(from, () => to)), undefined, to);
  }
});

test('the workflow knows the ids and the reasons of the reader', () => {
  const listed = (name) => [...ISSUE_STEP.run.match(new RegExp(`^const ${name} = \\[(.*)\\];$`, 'm'))[1].matchAll(/'(\w+)'/g)].map(([, word]) => word);
  assert.deepEqual(listed('IDS'), SOURCES.map(({ id }) => id));
  assert.deepEqual(listed('REASONS'), REASONS);
});

// Git's own bash on Windows, never another one that stands in the path.
const BASH = process.platform === 'win32' ? resolve(spawnSync('git', ['--exec-path'], { encoding: 'utf8' }).stdout.trim(), '../../../bin/bash.exe') : 'bash';

function folder(t) {
  const path = mkdtempSync(join(tmpdir(), 'wp-app-versions-')).replaceAll('\\', '/');
  t.after(() => rmSync(path, { recursive: true, force: true, maxRetries: 5 }));
  writeFileSync(`${path}/no-config`, '');
  return path;
}

/** The surroundings of a step: nothing of this PC's git and nothing of a job this test itself runs in. */
const clean = (temp) => ({
  ...Object.fromEntries(Object.entries(process.env).filter(([name]) => !/^(GIT_|GITHUB_|NODE_)/i.test(name))),
  GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: `${temp}/no-config`,
});

/** Runs a step's own script as the runner does. `values` holds what its expressions give. */
async function step(temp, { run, env = {}, shell }, { values = {}, set = {}, cwd = temp } = {}) {
  mkdirSync(temp, { recursive: true });
  const [script, output] = [`${temp}/script`, `${temp}/output`];
  writeFileSync(script, run);
  writeFileSync(output, '');
  const given = Object.fromEntries(Object.entries(env).map(([name, text]) => [name, text.replace(/\$\{\{ (.*?) \}\}/g, (_, what) => {
    assert.ok(what in values, what);
    return values[what];
  })]));
  const child = spawn(shell ? process.execPath : BASH, shell ? [script] : ['--noprofile', '--norc', '-eo', 'pipefail', script], {
    cwd, env: { ...clean(temp), ...FLOW.env, ...given, RUNNER_TEMP: temp, GITHUB_OUTPUT: output, ...set },
  });
  let said = '';
  child.stdout.on('data', (text) => { said += text; });
  child.stderr.on('data', (text) => { said += text; });
  const code = await new Promise((done, fail) => child.on('error', fail).on('close', done));
  const outputs = Object.fromEntries(readFileSync(output, 'utf8').split('\n').filter(Boolean).map((line) => [line.slice(0, line.indexOf('=')), line.slice(line.indexOf('=') + 1)]));
  return { code, said, outputs };
}

/** A bare repository with main and dev, and the branch app-versions when `files` are given. */
function repository(t, files) {
  const temp = folder(t);
  const bare = `${temp}/github.git`;
  const git = (args, input) => {
    const { status, stdout, stderr } = spawnSync('git', ['-C', bare, '-c', 'user.name=Example', '-c', 'user.email=example@example.invalid', ...args], { encoding: 'utf8', input, env: clean(temp) });
    assert.equal(status, 0, stderr);
    return stdout.trim();
  };
  const put = (branch, content, parent) => {
    const tree = git(['mktree'], Object.entries(content).map(([name, text]) => `100644 blob ${git(['hash-object', '-w', '--stdin'], text)}\t${name}\n`).join(''));
    git(['update-ref', `refs/heads/${branch}`, git(['commit-tree', tree, '-m', 'Example', ...(parent ? ['-p', parent] : [])])]);
  };
  mkdirSync(bare);
  git(['init', '--quiet', '--bare', '--initial-branch=main']);
  put('main', { 'main.txt': 'main' });
  put('dev', { 'dev.txt': 'dev' });
  if (files) put('app-versions', files);
  const refs = () => Object.fromEntries(git(['for-each-ref', '--format=%(refname:short) %(objectname)']).split('\n').map((line) => line.split(' ')));
  return { temp, git, put, refs, address: pathToFileURL(bare).href, list: () => git(['show', 'app-versions:app-versions.json']) };
}

const README = 'app-versions.json is the list of the newest versions.\nAn action writes it once a day.\n';
const app = (...seen) => ({ version: seen.at(-1)[0], seen: seen.map(([version, first]) => ({ version, day: first })) });
const OLD = { made: day(1), apps: { any2gsx: app(['0.5.4', day(20)]), simtoolkitpro: app(['1.3.6', day(9)]), fsltl: app(['2.1.1', day(8)]) } };
const written = (list) => `${JSON.stringify(list, null, 2)}\n`;

/** Runs both jobs, all but the checkout and the reader's own tests. The reader is the real one; its sources give the saved answers, and those in `broken` an answer 500. */
async function daily(hub, { broken = [], between = () => {}, api } = {}) {
  const set = { REPOSITORY: hub.address };
  const runs = (daily.runs = (daily.runs ?? 0) + 1);
  const temp = (job) => `${hub.temp}/${job}-${runs}`;
  const old = await step(temp('read'), OLD_STEP, { set });
  if (old.code || old.outputs.on !== 'true') return { old, code: old.code };
  const web = `${hub.temp}/web.mjs`;
  writeFileSync(web, `import { readFileSync } from 'node:fs';
    globalThis.fetch = async (address, { headers }) => {
      const { id } = ${JSON.stringify(SOURCES)}.find((source) => source.address === address);
      if (headers.authorization !== 'Bearer ${TOKEN}' || ${JSON.stringify(broken)}.includes(id)) return new Response('planted text', { status: 500 });
      return new Response(readFileSync(new URL(id + '.json', '${new URL('fixtures/', import.meta.url)}')));
    };`);
  const read = await step(temp('read'), READ_STEP, {
    cwd: ROOT, set: { ...set, NODE_OPTIONS: `--import=${pathToFileURL(web)}` }, values: { 'steps.old.outputs.first': old.outputs.first, 'github.token': TOKEN },
  });
  if (read.code) return { old, read, code: read.code };
  await between();
  const values = { 'needs.read.outputs.list': read.outputs.list, 'needs.read.outputs.base': old.outputs.base, 'needs.read.outputs.failed': read.outputs.failed, 'github.token': TOKEN };
  for (const [name, one] of [['shape', SHAPE_STEP], ['push', PUSH_STEP], ...(api ? [['issues', ISSUE_STEP]] : [])]) {
    const done = await step(temp('write'), one, { set: { ...set, ...(api && { ISSUES: api }) }, values });
    if (done.code) return { old, read, [name]: done, code: done.code };
    if (name === 'push') read.push = done;
  }
  return { old, read, push: read.push, code: 0 };
}

// Most of the time goes into waiting for bash and git, so these run side by side.
describe('the scripts, run for real', { concurrency: true }, () => {
  test('the branch made as README.md says holds the README alone, under the project\'s own address', (t) => {
    const hub = repository(t);
    const before = hub.refs();
    const lines = readFileSync(new URL('README.md', import.meta.url), 'utf8').replaceAll('\r\n', '\n').match(/```bash\n([\s\S]*?)```/)[1];
    // Someone's own name and address stand in this clone's settings.
    const { status, stderr } = spawnSync(BASH, ['--noprofile', '--norc', '-eo', 'pipefail', '-c', lines.replace('https://github.com/crackbrain-ed/waypoint-efb', hub.address)], {
      cwd: `${hub.temp}/github.git`, encoding: 'utf8', env: { ...clean(hub.temp), GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: 'user.name', GIT_CONFIG_VALUE_0: 'planted', GIT_CONFIG_KEY_1: 'user.email', GIT_CONFIG_VALUE_1: 'planted@example.invalid' },
    });
    assert.equal(status, 0, stderr);
    assert.equal(hub.git(['log', '--format=%an %ae %cn %ce', 'app-versions']), Array(2).fill('crackbrain-ed crackbrain-ed@users.noreply.github.com').join(' '));
    assert.equal(hub.git(['ls-tree', '--name-only', 'app-versions']), 'README.md');
    assert.equal(hub.git(['show', 'app-versions:README.md']).split('\n').length, 2);
    assert.deepEqual(without(hub.refs(), 'app-versions'), before);
  });

  test('without the branch the run ends green with one line, and nothing is made', async (t) => {
    const hub = repository(t);
    const before = hub.refs();
    const { code, old } = await daily(hub);
    assert.equal(code, 0);
    assert.equal(old.said, 'The branch app-versions does not exist, so this job is switched off.\n');
    assert.deepEqual(old.outputs, {});
    assert.deepEqual(hub.refs(), before);
  });

  test('the branch without a list is the first run, and the next day carries the list on', async (t) => {
    const hub = repository(t, { 'README.md': README });
    const before = hub.refs();
    const first = await daily(hub);
    assert.equal(first.code, 0, JSON.stringify(first));
    assert.equal(first.old.outputs.first, 'true');
    const list = JSON.parse(hub.list());
    assert.ok(isList(list));
    assert.deepEqual(Object.keys(list.apps), SOURCES.map(({ id }) => id));
    assert.deepEqual(list.apps.fsltl, app(['2.1.2', list.made]));
    // One commit on top of the branch, its README kept, and nothing else moved.
    assert.equal(hub.git(['rev-parse', 'app-versions^']), before['app-versions']);
    assert.equal(hub.git(['diff', '--name-status', 'app-versions^', 'app-versions']), 'A\tapp-versions.json');
    assert.deepEqual(without(hub.refs(), 'app-versions'), without(before, 'app-versions'));

    // A second run on the same day finds the same and commits nothing.
    const at = hub.refs();
    const again = await daily(hub);
    assert.equal(again.code, 0);
    assert.equal(again.old.outputs.first, 'false');
    if (day(0) === list.made) {
      assert.equal(again.push.said, 'The list is the same.\n');
      assert.deepEqual(hub.refs(), at);
    }
  });

  test('L3-R5: a list that stands there is carried on, and a failed source keeps its days', async (t) => {
    const hub = repository(t, { 'README.md': README, 'app-versions.json': written(OLD) });
    const { code, read } = await daily(hub, { broken: ['fsltl'] });
    assert.equal(code, 0);
    assert.equal(read.outputs.failed, 'fsltl notReached,');
    const list = JSON.parse(hub.list());
    assert.deepEqual(list.apps, { any2gsx: app(['0.5.4', day(20)], ['0.5.6', list.made]), simtoolkitpro: OLD.apps.simtoolkitpro, fsltl: OLD.apps.fsltl });
    assert.equal(hub.git(['diff', '--name-only', 'app-versions^', 'app-versions']), 'app-versions.json');
  });

  test('L3-R5: a repository that can not be asked, a broken list or a damaged branch is a failed run, never a first one', async (t) => {
    const hub = repository(t, { 'README.md': README });
    const none = await step(`${hub.temp}/none`, OLD_STEP, { set: { REPOSITORY: `${hub.address}-none` } });
    assert.equal(none.code, 1);
    assert.deepEqual(none.outputs, {});
    assert.match(none.said, /The repository could not be asked for its branch\.\n$/);

    for (const text of ['', '{"made":', written({ ...OLD, more: 1 })]) {
      hub.put('app-versions', { 'README.md': README, 'app-versions.json': text });
      const before = hub.refs();
      const { code, old, read } = await daily(hub);
      assert.equal(old.outputs.first, 'false');
      assert.equal(code, 1);
      assert.deepEqual(read.outputs, {});
      assert.deepEqual(hub.refs(), before);
    }

    // The branch is named, but its commit is gone: the asking works and the fetch fails.
    const commit = hub.refs()['app-versions'];
    rmSync(`${hub.temp}/github.git/objects/${commit.slice(0, 2)}/${commit.slice(2)}`, { force: true });
    const damaged = await step(`${hub.temp}/damaged`, OLD_STEP, { set: { REPOSITORY: hub.address } });
    assert.notEqual(damaged.code, 0);
    assert.deepEqual(damaged.outputs, {});
  });

  test('two runs do not harm each other: a branch that moved meanwhile is left as it is', async (t) => {
    const hub = repository(t, { 'README.md': README, 'app-versions.json': written(OLD) });
    let moved;
    const { code, push } = await daily(hub, { between: () => { hub.put('app-versions', { 'README.md': 'changed by hand\n', 'app-versions.json': written(OLD) }, hub.refs()['app-versions']); moved = hub.refs(); } });
    assert.equal(code, 1);
    assert.equal(push.said, 'The branch changed while the sources were read. Nothing is written.\n');
    assert.deepEqual(hub.refs(), moved);
  });

  test('a branch that moves in the last moment refuses the push', async (t) => {
    const hub = repository(t, { 'README.md': README, 'app-versions.json': written(OLD) });
    const base = hub.refs()['app-versions'];
    const temp = `${hub.temp}/late`;
    mkdirSync(temp);
    writeFileSync(`${temp}/app-versions.json`, written({ ...OLD, made: day(0) }));
    // Another commit lands right before the push.
    hub.put('other', { 'README.md': 'another run\n' }, base);
    const other = hub.refs().other;
    const run = PUSH_STEP.run.replace('git push', () => `git --git-dir="${hub.temp}/github.git" update-ref refs/heads/app-versions ${other}\ngit push`);
    const { code, said } = await step(temp, { ...PUSH_STEP, run }, { set: { REPOSITORY: hub.address }, values: { 'needs.read.outputs.base': base, 'github.token': TOKEN } });
    assert.notEqual(code, 0);
    assert.match(said, /\[rejected\]/);
    assert.equal(hub.refs()['app-versions'], other);
  });

  test('a branch that was taken away while the sources were read is not made again', async (t) => {
    const hub = repository(t, { 'README.md': README });
    const { code } = await daily(hub, { between: () => hub.git(['update-ref', '-d', 'refs/heads/app-versions']) });
    assert.notEqual(code, 0);
    assert.ok(!('app-versions' in hub.refs()));
  });

  test('the token is given to github.com alone, and stands in no file', async (t) => {
    const temp = folder(t);
    const asked = (host) => step(temp, { ...PUSH_STEP, run: `printf 'protocol=https\\nhost=${host}\\n\\n' | git credential fill` }, { values: { 'needs.read.outputs.base': '', 'github.token': TOKEN } });
    const own = await asked('github.com');
    assert.equal(own.code, 0);
    assert.match(own.said, /^username=x-access-token\npassword=planted-token$/m);
    const other = await asked('github.com.example.invalid');
    assert.notEqual(other.code, 0);
    assert.ok(!other.said.includes(TOKEN));

    const hub = repository(t, { 'README.md': README, 'app-versions.json': written(OLD) });
    const done = await daily(hub);
    assert.equal(done.code, 0);
    assert.ok(!JSON.stringify(done).includes(TOKEN));
    const job = `${hub.temp}/${readdirSync(hub.temp).find((name) => name.startsWith('write-'))}`;
    for (const entry of readdirSync(job, { recursive: true, withFileTypes: true })) {
      if (entry.isFile()) assert.ok(!readFileSync(join(entry.parentPath, entry.name)).includes(TOKEN), entry.name);
    }
  });

  const GOOD = { made: '2026-12-27', apps: { fsltl: app(['2.1.1', '2026-12-03'], ['2.1.2', '2026-12-20']) } };
  const withApp = (one) => ({ ...GOOD, apps: { fsltl: one } });
  const shaped = async (temp, text) => {
    rmSync(`${temp}/app-versions.json`, { force: true });
    const { code, said } = await step(temp, SHAPE_STEP, { values: { 'needs.read.outputs.list': text } });
    return { code, said, file: existsSync(`${temp}/app-versions.json`) ? readFileSync(`${temp}/app-versions.json`, 'utf8') : null };
  };

  /** The same script in this process, for the many lists. */
  const SHAPE = new Script(SHAPE_STEP.run);
  function shapedHere(text) {
    const done = { code: 0, said: '', file: null };
    const ended = new Error('ended');
    try {
      SHAPE.runInNewContext({
        process: { env: { LIST: text, RUNNER_TEMP: 'temp' }, exit: (code) => { done.code = code; throw ended; } },
        console: { log: (line) => { done.said += `${line}\n`; } },
        require: (name) => { assert.equal(name, 'node:fs'); return { writeFileSync: (_, written) => { done.file = written; } }; },
        Buffer,
      });
    } catch (error) {
      if (error !== ended) throw error;
    }
    return done;
  }

  test('the second job writes a good list anew, in its own form', async (t) => {
    const temp = folder(t);
    for (const list of [GOOD, withApp(app(['26166', '2026-12-27'])), withApp(app(...Array.from({ length: 10 }, (_, i) => [`1.${i}`, '2026-12-01']))), { ...GOOD, apps: { ...GOOD.apps, newApp: app(['1.0', '2026-12-27']) } }]) {
      assert.ok(isList(list));
      assert.deepEqual(await shaped(temp, `  ${JSON.stringify(list)}`), { code: 0, said: '', file: written(list) });
    }
  });

  test('L3-R4: the second job refuses every list the reader refuses, and says nothing of it', async (t) => {
    const temp = folder(t);
    const seen = GOOD.apps.fsltl.seen;
    const bad = [
      null, [], 'planted', 7, {}, { made: GOOD.made }, { apps: GOOD.apps }, { ...GOOD, note: 'planted' }, { ...GOOD, apps: {} }, { ...GOOD, apps: [] }, { ...GOOD, apps: null }, { ...GOOD, apps: [GOOD.apps.fsltl] },
      ...['', 'planted', '2026-12-32', '2026-02-30', '2026-13-01', '27.12.2026', '2026-12-27T00:00:00Z', '2026-12-27\n', 20261227, null].map((made) => ({ ...GOOD, made })),
      ...['', 'planted id', '<b>', '@example', 'a.b', '__proto__', 'x'.repeat(41), 'fsltl\n', '\u0131d'].map((id) => ({ ...GOOD, apps: Object.fromEntries([[id, GOOD.apps.fsltl]]) })),
      ...[null, [], 'planted', {}, { version: '2.1.2' }, { seen }, { version: '2.1.2', seen, address: 'planted' }, { version: '2.1.2', seen: [] }, { version: '2.1.2', seen: {} }, { version: '2.1.2', seen: null }, { version: '2.1.1', seen }, { version: '2.1.3', seen }].map(withApp),
      ...['', 'planted', 'v2.1.2', '2.1.2 ', '2.1.2\n', '2..1', '.2', '2.', '2.1-beta', '1234567890', '1.'.repeat(12) + '10', '\u0662.1', 2.1, null, ['2.1.2']].map((version) => withApp({ version, seen: [{ version, day: '2026-12-20' }] })),
      ...[null, [], 'planted', {}, { version: '2.1.2' }, { day: '2026-12-20' }, { version: '2.1.2', day: '2026-12-20', link: 'planted' }, { version: '2.1.2', day: '2026-12-28' }, { version: '2.1.2', day: '2026-02-30' }, { version: '2.1.2', day: null }].map((entry) => withApp({ version: '2.1.2', seen: [entry] })),
      withApp(app(['2.1.2', '2026-12-03'], ['2.1.1', '2026-12-20'])), withApp(app(['2.1', '2026-12-03'], ['2.1.0', '2026-12-20'])), withApp(app(['2.1.9', '2026-12-03'], ['2.1.10', '2026-12-02'])),
      withApp(app(...Array.from({ length: 11 }, (_, i) => [`1.${i}`, '2026-12-01']))),
      { ...GOOD, apps: { ...GOOD.apps, other: { version: 'planted', seen } } },
    ];
    const texts = [...bad.map((list) => { assert.ok(!isList(list), JSON.stringify(list)); return JSON.stringify(list); }), '', '{', `${JSON.stringify(GOOD)}planted`];
    // Good in its shape, but larger than wayPoint takes.
    texts.push(JSON.stringify({ ...GOOD, apps: Object.fromEntries(Array.from({ length: 500 }, (_, i) => [`app${i}`, GOOD.apps.fsltl])) }));
    const refused = { code: 1, said: 'What the first job handed over is not a list. Nothing is written.\n', file: null };
    for (const text of texts) assert.deepEqual(shapedHere(text), refused, text.slice(0, 200));
    // The same as a real step: one list that is refused, and one that is not.
    assert.deepEqual(await shaped(temp, texts.find((text) => text.includes('planted'))), refused);
    assert.deepEqual(shapedHere(JSON.stringify(GOOD)), await shaped(temp, JSON.stringify(GOOD)));
  });

  /** GitHub's issues, on this PC. */
  async function issues(t, { open = [], status = 200 } = {}) {
    const asked = [];
    const opened = [];
    const server = createServer(async (request, response) => {
      let body = '';
      for await (const part of request) body += part;
      asked.push({ method: request.method, address: request.url, token: request.headers.authorization });
      if (request.method === 'POST') opened.push(JSON.parse(body));
      response.writeHead(status, { 'content-type': 'application/json' }).end(JSON.stringify(request.method === 'POST' ? {} : [...open, ...opened]));
    });
    await new Promise((done) => server.listen(0, '127.0.0.1', done));
    t.after(() => server.close());
    const address = `http://127.0.0.1:${server.address().port}/issues`;
    const tell = (failed) => step(folder(t), ISSUE_STEP, { set: { ISSUES: address }, values: { 'needs.read.outputs.failed': failed, 'github.token': TOKEN } });
    return { asked, opened, address, tell };
  }
  const TITLE = 'App versions: fsltl could not be read';

  test('a source that failed opens one issue, and an open one is left as it is', async (t) => {
    const { asked, opened, tell } = await issues(t);
    assert.deepEqual(await tell('fsltl misfit,any2gsx notReached,fsltl misfit,'), { code: 0, said: '', outputs: {} });
    const body = (reason) => `The reason: ${reason}. The list keeps what it knew of this app. How a source is repaired stands in tools/app-versions/README.md.`;
    assert.deepEqual(opened, [{ title: TITLE, body: body('misfit') }, { title: 'App versions: any2gsx could not be read', body: body('notReached') }]);
    assert.deepEqual(asked[0], { method: 'GET', address: '/issues?state=open&creator=github-actions%5Bbot%5D&per_page=100', token: `Bearer ${TOKEN}` });
    await tell('fsltl redirect,');
    assert.equal(opened.length, 2);
  });

  test('L3-R4: an id or a reason with any other text opens no issue and is not told', async (t) => {
    const { asked, opened, tell } = await issues(t);
    for (const failed of ['', ',', 'planted misfit,', 'fsltl planted,', 'fsltl @example,', 'fsltl misfit planted,', 'fsltl  misfit,', ' fsltl misfit,', 'fsltl misfit\n,', 'fsltl,', 'misfit fsltl,', '__proto__ misfit,', 'fsltl constructor,', '[planted](https://example.invalid) misfit,', '$(echo planted) misfit,', 'FSLTL misfit,']) {
      assert.deepEqual(await tell(failed), { code: 0, said: '', outputs: {} }, failed);
    }
    assert.deepEqual([asked, opened], [[], []]);
    await tell('planted misfit,fsltl misfit,any2gsx @example,');
    assert.deepEqual(opened.map(({ title }) => title), [TITLE]);
  });

  test('the run stays green when the issue can not be opened, after the list was written', async (t) => {
    const { asked, address, opened } = await issues(t, { status: 500 });
    const hub = repository(t, { 'README.md': README, 'app-versions.json': written(OLD) });
    const { code } = await daily(hub, { broken: ['fsltl'], api: address });
    assert.equal(code, 0);
    assert.equal(asked.length, 1);
    assert.deepEqual(opened, []);
    assert.notDeepEqual(JSON.parse(hub.list()), OLD);
  });
});
