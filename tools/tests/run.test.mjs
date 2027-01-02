// What .github/workflows/tests.yml may do, what tools/tests/run.mjs leaves out, and when a run is red.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { DEAR, LEAST_NET, LEAST_PAGE, LONG_NET, LONG_PAGE, NEEDS_DESKTOP, TOO_SLOW_ON_GITHUB, areasOf, classesIn, leftOut, net, page, pageFiles, partOf, readNode, readTrx, settings, share, sources } from './run.mjs';

const FLOW = readFileSync(new URL('../../.github/workflows/tests.yml', import.meta.url), 'utf8').replaceAll('\r\n', '\n');
const all = (text, what) => [...text.matchAll(what)].map((m) => m[1] ?? m[0]);
const bare = (text) => text.replace(/(^|\s)#.*$/gm, '$1').replace(/^\s*\n/gm, '');

/** Each step as its keys; a value holds every deeper line below its key. */
const steps = (text) => bare(text).split(/^ {6}- /m).slice(1).map((step) => {
  const found = {};
  let key;
  for (const line of `        ${step.split(/\n {0,4}\S/)[0]}`.trimEnd().split('\n')) {
    const at = line.match(/^ {8}([\w-]+):(.*)$/);
    if (at) found[key = at[1]] = at[2].trim();
    else found[key] += `\n${line.trim()}`;
  }
  return found;
});

function rights(text) {
  const code = bare(text);
  assert.deepEqual(all(code, /^(\S+?):/gm), ['name', 'on', 'permissions', 'concurrency', 'defaults', 'env', 'jobs']);
  assert.doesNotMatch(code, /pull_request_target|workflow_run|secrets|token/i);
  // Nothing at the top, reading in each job, and no other line about rights.
  const jobs = all(code, /^ {4}runs-on:/gm).length;
  assert.match(code, /^permissions: \{\}$/m);
  assert.equal(all(code, /^ {4}permissions:\n {6}contents: read\n {4}\w/gm).length, jobs);
  assert.equal(all(code, /permissions/g).length, jobs + 1);
  for (const step of steps(text)) if (step.uses?.includes('/checkout@')) assert.equal(step.with, '\npersist-credentials: false');
  // Every expression there is; none of them holds words that a pull request can choose.
  assert.deepEqual(new Set(all(code, /\$\{\{ *(.*?) *\}\}/g)), new Set(['github.event.pull_request.number || github.run_id', "github.event_name == 'pull_request'",
    'github.event.pull_request.head.sha || github.sha', '!cancelled()', 'matrix.part', 'runner.temp']));
}

function pinned(text) {
  const uses = all(text, /^.*\buses:.*$/gm);
  assert.ok(uses.length > 0);
  for (const line of uses) assert.match(line, /^ +(- )?uses: actions\/[\w-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$/);
}

function honest(text) {
  const code = bare(text);
  assert.match(code, /^defaults:\n {2}run:\n {4}shell: bash\n\S/m);
  for (const key of all(code.slice(code.indexOf('\njobs:')), /^ {4}([\w-]+):/gm)) assert.ok(['name', 'runs-on', 'timeout-minutes', 'permissions', 'strategy', 'defaults', 'steps'].includes(key), key);
  assert.deepEqual(all(code, /^ {4}defaults:\n((?: {5,}.*\n)+)/gm), ['      run:\n        shell: cmd\n']);
  const every = steps(text);
  for (const { name, uses, run, with: _, env, 'working-directory': __, ...more } of every) {
    // One plain command to a step, so its own exit code is the step's.
    if (env !== undefined) assert.equal(env, '\nTEMP: ${{ runner.temp }}\nTMP: ${{ runner.temp }}');
    if (run !== undefined) assert.doesNotMatch(run.replace('${{ matrix.part }}', ''), /[\n|&;<>$]/);
    assert.deepEqual(more, uses?.startsWith('actions/upload-artifact@') ? { if: '${{ !cancelled() }}' } : {});
  }
  assert.equal(every.filter((s) => s.run === 'node tools/tests/run.mjs build').length, 1);
  // Every part runs, under its name, and one that fails does not end the others.
  for (const [what, title, of, run = `tools/tests/run.mjs ${what} `] of [['net', '.NET tests', 6], ['page', 'Page tests', 3], ['align', 'Alignment', 6, 'src/web/scripts/align.mjs --part ']]) {
    const parts = Array.from({ length: of }, (_, i) => i + 1).join(', ');
    assert.ok(code.includes(`  ${what}:\n    name: ${title} \${{ matrix.part }} of ${of}\n    strategy:\n      fail-fast: false\n      matrix:\n        part: [${parts}]\n    runs-on:`), what);
    assert.equal(every.filter((s) => s.run === `node ${run}\${{ matrix.part }}/${of}`).length, 1, what);
  }
}

function limited(text) {
  assert.equal(all(text, /^ {4}timeout-minutes: (?:[1-3]\d|40)$/gm).length, all(text, /^ {4}runs-on: /gm).length);
}

const refused = (check, ...changes) => {
  check(FLOW);
  for (const [from, to] of changes) {
    assert.ok(FLOW.includes(from), from);
    assert.throws(() => check(FLOW.replace(from, () => to)), assert.AssertionError, `not noticed: ${to}`);
  }
};

test('R1: the workflow can only read, and no secret reaches a pull request', () => refused(rights,
  ['  pull_request:', '  pull_request_target:'],
  ['  workflow_dispatch:\n', '  workflow_dispatch:\n\n  pull_request_target:\n    branches: [dev]\n'],
  ['permissions: {}', 'permissions: write-all'],
  ['      contents: read', '      contents: read\n      checks: write'],
  ['          persist-credentials: false\n', ''],
  ['  DOTNET_NOLOGO: 1', '  KEY: ${{ secrets.KEY }}'],
  ['  DOTNET_NOLOGO: 1', '  KEY: ${{ toJSON(github) }}'],
  ['run.mjs net ${{ matrix.part }}/6', 'run.mjs ${{ github.event.pull_request.title }}']));

test('R2: every action is GitHub\'s own and pinned to one commit', () => refused(pinned,
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1', '@v7'],
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1', '@3d3c42e'],
  ['actions/upload-artifact@', 'someone/upload-artifact@']));

test('R3: no step hides a failure or is passed over', () => refused(honest,
  ['run.mjs net ${{ matrix.part }}/6', 'run.mjs net ${{ matrix.part }}/6 | tee net.txt'],
  ['run.mjs net ${{ matrix.part }}/6\n', 'run.mjs net ${{ matrix.part }}/6\n          || true\n'],
  ['run.mjs net ${{ matrix.part }}/6\n', 'run.mjs net ${{ matrix.part }}/6\n\n          || true\n'],
  ['run: node tools/tests/run.mjs page ${{ matrix.part }}/3', 'run: |\n          node tools/tests/run.mjs page ${{ matrix.part }}/3\n          echo done'],
  ['part: [1, 2, 3, 4, 5, 6]', 'part: [1, 2, 3, 4, 5]'],
  ['align.mjs --part ${{ matrix.part }}/6', 'align.mjs --part ${{ matrix.part }}/7'],
  ['align.mjs --part ${{ matrix.part }}/6', 'align.mjs before'],
  ['matrix.part }}/6', 'matrix.part }}/7'],
  ['          TMP: ${{ runner.temp }}\n', '          NODE_OPTIONS: --test-only\n'],
  ['fail-fast: false', 'fail-fast: true'],
  ['      - name: Test\n', '      - name: Test\n        continue-on-error: true\n'],
  ['      - name: Test\n', '      - name: Test\n        if: false\n'],
  ['      - name: Test\n', '      - if: false\n        name: Test\n'],
  ['      - name: Test\n', '      - name: Test\n        shell: bash {0} || true\n'],
  ['    timeout-minutes: 25\n', '    timeout-minutes: 25\n    continue-on-error: true\n'],
  ['    shell: bash\n', '    shell: bash +e {0}\n'],
  ['        shell: cmd\n', '        shell: cmd /c {0} & exit 0\n']));

test('R4: every job has a time limit', () => refused(limited, ['    timeout-minutes: 25\n', '']));

/** A folder for results; what the runs say goes there and not into the summary of a real run. */
function quiet(t) {
  const folder = mkdtempSync(join(tmpdir(), 'wp-tests-')), before = { ...process.env };
  delete process.env.GITHUB_ACTIONS;
  process.env.GITHUB_STEP_SUMMARY = join(folder, 'summary.md');
  t.mock.method(console, 'log', () => {});
  t.after(() => {
    for (const name of ['GITHUB_STEP_SUMMARY', 'GITHUB_ACTIONS']) if (before[name] === undefined) delete process.env[name]; else process.env[name] = before[name];
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  });
  return folder;
}

const quoted = (name) => name.replaceAll('"', '&quot;').replaceAll('<', '&lt;');
const trx = ({ passed = LEAST_NET, failed = 0, skipped = 0, outcome = 'Completed', fell = Array(failed).fill('A.Fell(text: "<")'), stood = [], error }) => `
  ${fell.map((name) => `<UnitTestResult testName="${quoted(name)}" outcome="Failed">`).join('')}${stood.map((name) => `<UnitTestResult testName="${quoted(name)}" outcome="Passed" />`).join('')}
  <UnitTestResult testName="A.Waits" outcome="NotExecuted" /><ResultSummary outcome="${outcome}"><Counters total="${passed + failed + skipped}" executed="${passed + failed}" passed="${passed}" />
  <RunInfos>${fell.map((name) => `<RunInfo computerName="PC" outcome="Error"><Text>[xUnit.net 00:00:01.00]     ${quoted(name)} [FAIL]</Text></RunInfo>`).join('')}
  ${error ? `<RunInfo computerName="PC" outcome="Error"><Text>${error}</Text></RunInfo>` : ''}</RunInfos>`;

const AWAY = [...leftOut(sources()).keys()], SLOW = Object.keys(TOO_SLOW_ON_GITHUB);

/** What dotnet lists: `count` cases in ten classes, a class that needs a desktop, and one whose name only starts the same. */
const listOf = (count) => [...Array.from({ length: count - 1 }, (_, i) => `    WayPoint.Tests.Example${i % 10}.Case(at: "a.b(${i})")`),
  '    WayPoint.Tests.Example1+Inner.Case', `    ${AWAY[0]}.Case`].join('\r\n');

/** A .NET run with a stand-in for dotnet: it lists the cases, looks at how the run is asked for, and leaves a result unless that is null. `again` is what a second run does. */
function netRun(out, result, { status = 0, list = listOf(LEAST_NET), listStatus = 0, part, only, asked = [], again = { status: 1, result: null } } = {}) {
  let next = { status, result };
  return net(part, (args) => {
    if (args.includes('--list-tests')) return { status: listStatus, stdout: list };
    const after = (name) => args[args.indexOf(name) + 1];
    asked.push(all(readFileSync(after('--settings'), 'utf8'), /FullyQualifiedName~([\w.+]+)\.(?=[|<])/g));
    assert.ok(args.includes('--blame-hang'));
    assert.equal(after('--blame-hang-timeout'), '5m');
    const now = next, file = join(after('--results-directory'), after('--logger').split('LogFileName=')[1]);
    next = again;
    assert.ok(!existsSync(file), 'each run has a result of its own');
    if (now.result) writeFileSync(file, trx(now.result));
    return { status: now.status };
  }, out, only);
}

test('R3, R4: a .NET run is green only when all that was listed ran and passed', (t) => {
  const folder = quiet(t), out = join(folder, 'net'), run = (result, how) => netRun(out, result, how);
  assert.equal(run({}), 0);
  assert.match(readFileSync(process.env.GITHUB_STEP_SUMMARY, 'utf8'), new RegExp(`\\| ${LEAST_NET} \\| 0 \\| 0 \\| 1 in \\d+ classes \\|`));
  assert.ok(existsSync(join(out, 'net.trx')));
  // The green result above is still there.
  assert.equal(run(null), 1, 'no result');
  assert.equal(run(null, { status: 1 }), 1, 'a crash');
  assert.equal(run({}, { status: 1 }), 1, 'the exit code');
  assert.equal(run({}, { status: null }), 1, 'ended from outside');
  assert.equal(run({ failed: 1 }), 1, 'one failed');
  assert.equal(run({ outcome: 'Aborted' }), 1, 'aborted');
  assert.equal(run({ passed: 0, skipped: LEAST_NET }), 1, 'all skipped');
  assert.equal(run({}, { list: listOf(LEAST_NET + 1) }), 1, 'fewer than listed');
  assert.equal(run({ passed: Math.floor(LEAST_NET / 4) - 1 }, { part: { at: 1, of: 4 } }), 1, 'a part too small');
  // Without the whole list nothing is started, as a window class could be among it.
  const asked = [];
  for (const how of [{ list: listOf(LEAST_NET - 1) }, { list: '' }, { listStatus: 1 }]) assert.equal(run({}, { ...how, asked }), 1, 'the list');
  assert.deepEqual(asked, []);
});

test('R3: a few that failed get one second run, and what passed only there is said', (t) => {
  const folder = quiet(t), out = join(folder, 'net'), fell = ['WayPoint.Tests.Example1.Case(at: "a.b(1)")', 'WayPoint.Tests.Example1+Inner.Case(at: "5%\n::error::")'];
  const first = { passed: LEAST_NET - 2, failed: 2, fell, outcome: 'Failed' }, good = { passed: 9, stood: [...fell, 'WayPoint.Tests.Example1.Case(at: "a.b(11)")'] };
  const run = (result, how) => {
    const asked = [];
    console.log.mock.resetCalls();
    const code = netRun(out, result, { status: 1, ...how, asked });
    return { code, asked: asked.slice(1), summary: readFileSync(process.env.GITHUB_STEP_SUMMARY, 'utf8').split('### ').at(-1), warned: console.log.mock.calls.map((c) => c.arguments[0]).filter((line) => line.startsWith('::warning::')) };
  };
  const passed = run(first, { again: { status: 0, result: good } });
  assert.equal(passed.code, 0);
  assert.deepEqual(passed.asked, [['WayPoint.Tests.Example1', 'WayPoint.Tests.Example1+Inner']]);
  assert.match(passed.summary, new RegExp(`\\| ${LEAST_NET} \\| 0 \\| 0 \\|`));
  assert.ok(passed.summary.includes(`Passed only on its second run:\n\n~~~\n${fell.join('\n')}\n~~~`));
  assert.deepEqual(passed.warned, [`::warning::Passed only on its second run: ${fell.join(', ').replace('5%\n', '5%25%0A')}`]);

  for (const [what, status, result] of [
    ['fails again', 1, { passed: 8, failed: 1, fell: [fell[0]], stood: [fell[1]], outcome: 'Failed' }],
    ['another case of the class fails', 1, { passed: 8, failed: 1, fell: ['WayPoint.Tests.Example1.Case(at: "a.b(11)")'], stood: fell, outcome: 'Failed' }],
    ['a failed case is missing', 0, { passed: 8, stood: [fell[0]] }],
    ['the exit code', 1, good],
    ['no result', 1, null],
  ]) {
    const { code, asked, summary, warned } = run(first, { again: { status, result } });
    assert.deepEqual([code, asked.length, warned.length], [1, 1, 0], what);
    assert.match(summary, new RegExp(`\\| ${LEAST_NET - 2} \\| 2 \\| 0 \\|`), what);
    assert.doesNotMatch(summary, /Passed only/, what);
  }

  const six = Array.from({ length: 6 }, (_, i) => `WayPoint.Tests.Example${i}.Case(at: "a.b(${i})")`);
  for (const [what, result, how] of [
    ['more than five', { passed: LEAST_NET - 6, failed: 6, fell: six, outcome: 'Failed' }],
    ['red without a failed case', { passed: LEAST_NET, outcome: 'Failed' }],
    ['a crash without a result', null],
    ['a crash after the last case', { ...first, error: 'The active Test Run was aborted because the host process exited unexpectedly.' }],
    ['a crash that says it is complete', { passed: LEAST_NET, error: 'The host process exited unexpectedly.' }, { status: 0 }],
    ['ended before its end', { ...first, outcome: 'Aborted' }],
    ['fewer than listed', { ...first, passed: LEAST_NET - 3 }],
    ['ended from outside', first, { status: null }],
    ['a class that was not to run', { ...first, fell: [fell[0], `${AWAY[0]}.Case`] }],
    ['no whole list', first, { list: '' }],
  ]) {
    const { code, asked, warned } = run(result, { again: { status: 0, result: good }, ...how });
    assert.deepEqual([code, asked.length, warned.length], [1, 0, 0], what);
  }
});

test('R3: what is too slow on GitHub is left out there only, counted and named', (t) => {
  const out = join(quiet(t), 'net'), classes = new Set(sources().flatMap(classesIn).map((c) => c.name));
  const list = [listOf(LEAST_NET - SLOW.length), ...SLOW.map((name) => `    ${name}.Case`)].join('\r\n'), asked = [];
  for (const name of SLOW) assert.ok(classes.has(name) && !AWAY.includes(name), `${name} is gone or left out anyway: take it off the list`);
  assert.equal(netRun(out, {}, { list, asked }), 0);
  for (const name of SLOW) assert.ok(!readFileSync(process.env.GITHUB_STEP_SUMMARY, 'utf8').includes(name), name);
  process.env.GITHUB_ACTIONS = 'true';
  assert.equal(netRun(out, {}, { list, asked }), 0);
  assert.deepEqual(asked[0].filter((name) => !asked[1].includes(name)).sort(), [...SLOW].sort());
  const summary = readFileSync(process.env.GITHUB_STEP_SUMMARY, 'utf8').split('### ').at(-1);
  assert.match(summary, new RegExp(`\\| ${1 + SLOW.length} in ${AWAY.length + SLOW.length} classes \\|`));
  for (const reason of [NEEDS_DESKTOP, TOO_SLOW_ON_GITHUB].flatMap(Object.values)) assert.match(reason, /\w+ \w+ \w+/);
  for (const [name, reason] of Object.entries(TOO_SLOW_ON_GITHUB)) assert.ok(summary.includes(`- ${name}: ${reason}\n`));
});

test('R3: the parts together are the whole, and nothing is in two', async (t) => {
  const out = join(quiet(t), 'net'), whole = [], parts = [], files = [];
  netRun(out, {}, { asked: whole });
  assert.deepEqual(whole[0].sort(), [...Array.from({ length: 10 }, (_, i) => `WayPoint.Tests.Example${i}`), 'WayPoint.Tests.Example1+Inner'].sort());
  for (let at = 1; at <= 4; at++) netRun(out, {}, { part: { at, of: 4 }, asked: parts });
  assert.deepEqual(parts.flat().sort(), whole[0]);
  for (let at = 1; at <= 3; at++) await page({ at, of: 3 }, (names) => { files.push(names); return spawn(process.execPath, ['-e', '0']); }, () => {});
  assert.deepEqual(files.flat().sort(), [...pageFiles().keys()].sort());
  assert.ok(files.flat().includes('../../tools/tests/run.test.mjs') && files.flat().includes('tablet/built.test.ts'));

  // What takes longest does not meet, and the rest evens the sizes out.
  const sizes = new Map([...'abcdefgh'].map((name, i) => [name, i + 1]));
  assert.deepEqual(share(sizes, ['a', 'gone', 'b', 'c'], 2), [{ names: ['a', 'h', 'f', 'd'], size: 19 }, { names: ['b', 'c', 'g', 'e'], size: 17 }]);
  const classes = new Set(sources().flatMap(classesIn).map((c) => c.name));
  for (const name of LONG_NET) assert.ok(classes.has(name), name);
  for (const name of LONG_PAGE) assert.ok(pageFiles().has(name), name);
  assert.deepEqual([undefined, '2/4', '4/4', '5/4', '0/4', '2', ''].map(partOf), [{ at: 1, of: 1 }, { at: 2, of: 4 }, { at: 4, of: 4 }, null, null, null, null]);
});

test('R3: a run of chosen tests holds all that was chosen, and a window only by name', async (t) => {
  const out = join(quiet(t), 'net'), one = LEAST_NET / 10, asked = [];
  const run = (result, only, how) => netRun(out, result, { asked, ...how, only: (name) => only.includes(name) });
  assert.equal(run({ passed: one }, ['WayPoint.Tests.Example2']), 0);
  assert.equal(run({ passed: one - 1 }, ['WayPoint.Tests.Example2']), 1, 'fewer than chosen');
  assert.equal(run({ passed: 2 }, [AWAY[0], 'WayPoint.Tests.Example1+Inner']), 0);
  assert.deepEqual(asked.map((names) => names.sort()), [['WayPoint.Tests.Example2'], ['WayPoint.Tests.Example2'], [AWAY[0], 'WayPoint.Tests.Example1+Inner'].sort()]);
  // No filter at all would start every class.
  assert.equal(run({}, []), 1);
  assert.equal(run({ passed: one }, ['WayPoint.Tests.Example2'], { list: listOf(LEAST_NET - 1) }), 1, 'the list');
  assert.equal(asked.length, 3);
  process.env.GITHUB_ACTIONS = 'true';
  assert.equal(run({ passed: 1 }, [SLOW[0]], { list: [listOf(LEAST_NET), `    ${SLOW[0]}.Case`].join('\n') }), 0);

  const files = [], names = [...pageFiles().keys()].slice(0, 3);
  const pages = (only, passed) => page(undefined, (these) => { files.push(these); return spawn(process.execPath, ['-e', `process.stdout.write(${JSON.stringify(said({ passed }))})`]); }, () => {}, (name) => only.includes(name));
  assert.deepEqual([await pages(names, 3), await pages(names, 1), await pages([], 3)], [0, 1, 1]);
  assert.deepEqual(files.map((these) => [...these].sort()), [[...names].sort(), [...names].sort()]);
});

const said = ({ passed = LEAST_PAGE, failed = 0, end = 'ℹ skipped 1\nℹ todo 0\n' } = {}) => `ℹ tests 9\nℹ pass ${passed}\nℹ fail ${failed}\nℹ cancelled 0\n${end}`;

test('R3: a run of the page tests is green only when enough ran and all passed', async (t) => {
  const folder = quiet(t), script = join(folder, 'say.mjs');
  const run = (text, status = 0, part = undefined) => {
    writeFileSync(script, `process.stdout.write(${JSON.stringify(text)}); process.exitCode = ${status};`);
    return page(part, () => spawn(process.execPath, [script]), () => {});
  };
  assert.equal(await run(said()), 0);
  assert.equal(await run(said(), 1), 1);
  assert.equal(await run(said({ failed: 1 })), 1);
  assert.equal(await run(said({ passed: LEAST_PAGE - 1 })), 1);
  assert.equal(await run(said({ passed: Math.floor(LEAST_PAGE / 3) }), 0, { at: 1, of: 3 }), 0);
  assert.equal(await run(said({ passed: Math.floor(LEAST_PAGE / 3) - 1 }), 0, { at: 1, of: 3 }), 1);
  assert.equal(await run(said({ end: '' })), 1);
});

test('the two kinds of result are read', () => {
  assert.deepEqual(readTrx(trx({ passed: 1, failed: 1, skipped: 1, outcome: 'Failed' })), { outcome: 'Failed', passed: 1, failed: 1, skipped: 1, names: ['A.Fell(text: "<")'], stood: [], broken: false });
  // What a test prints itself comes first and does not count.
  assert.deepEqual(readNode(`${said({ passed: 7 })}${said({ passed: 1, failed: 1 })}\n✖ failing tests:\n\ntest at a.test.ts:1:1\n✖ fell (2.5ms)\n  Error: no\n`),
    { outcome: 'Completed', passed: 1, failed: 1, skipped: 1, names: ['fell'] });
});

test('R3: reached through a junction the script still runs, and ends with what it found', (t) => {
  const folder = mkdtempSync(join(tmpdir(), 'wp-tests-')), link = join(folder, 'tests');
  t.after(() => rmSync(folder, { recursive: true, force: true, maxRetries: 5 }));
  symlinkSync(fileURLToPath(new URL('.', import.meta.url)), link, 'junction');
  // Without a word it says how it is used and ends with 2.
  assert.equal(spawnSync(process.execPath, [join(link, 'run.mjs')]).status, 2);
  // Without dotnet in reach the build is red, and so is the script's own exit code.
  const { status, stdout } = spawnSync(process.execPath, [join(link, 'run.mjs'), 'build'], { encoding: 'utf8', env: { SystemRoot: process.env.SystemRoot, PATH: folder, COMMIT: 'none' } });
  assert.match(stdout, /Build of the \.NET tests: red/);
  assert.equal(status, 1);
});

test('R4: a class with a mark is left out by itself, and nothing beside it', () => {
  const source = `namespace A.B;
/// <summary>A class on the desktop.</summary>
[Collection(WebView2Tests.Shown)]
public sealed class Shown : IDisposable
{
    private sealed class Rig { }
    public sealed class WithoutBrowser { }
}
public class ShownToo
{
    [Collection(WindowsProgramTests.Name)]
    public sealed class Inner { }
}
`;
  assert.deepEqual(classesIn(source).map((c) => [c.name, c.desktop]),
    [['A.B.Shown', true], ['A.B.Shown+Rig', false], ['A.B.Shown+WithoutBrowser', false], ['A.B.ShownToo', false], ['A.B.ShownToo+Inner', true]]);
  assert.match(settings(['A.B.Shown', 'A.C']), /<TestCaseFilter>FullyQualifiedName~A\.B\.Shown\.\|FullyQualifiedName~A\.C\.<\/TestCaseFilter>/);
});

test('R3, R4: the list of what needs a desktop fits the sources', () => {
  const texts = sources(), classes = texts.flatMap(classesIn);
  const marks = texts.flatMap((text) => all(text, /^\s*\[.*\bCollection\((.*?)\)/gm));
  assert.ok(marks.length > 20);
  // A collection of another kind has to say here first whether it needs a desktop.
  for (const mark of marks) assert.match(mark, /^(WebView2Tests\.\w+|WindowsProgramTests\.Name)$/);
  for (const name of Object.keys(NEEDS_DESKTOP)) assert.ok(classes.some((c) => c.name === name && !c.desktop), `${name} is gone or has a mark: take its reason off the list`);
  assert.equal(leftOut(texts).size, marks.length + Object.keys(NEEDS_DESKTOP).length);
  assert.deepEqual(Object.keys(DEAR.desktop).map((name) => `WayPoint.Tests.${name}`).sort(), [...leftOut(texts).keys()].sort());
});

// ---- The list of the slow tests and those on the desktop, dear.json

test('each class on the list is one of the sources, and in one of the two lists', () => {
  const classes = new Set(sources().flatMap(classesIn).map((c) => c.name)), names = [...Object.keys(DEAR.net), ...Object.keys(DEAR.desktop)];
  assert.deepEqual(names.filter((name) => !classes.has(`WayPoint.Tests.${name}`)), []);
  assert.deepEqual(names.filter((name, i) => names.indexOf(name) !== i), []);
});

/** They open no window themselves, each with its reason. */
const NO_WINDOW = {
  'WayPoint.Tests.AirlinePickScriptTests+Browser': 'It is what the marked class around it starts.',
  'WayPoint.Tests.FakeFilingPageTests+Real': 'It is what the marked class around it starts.',
  'WayPoint.Tests.DesktopRig': 'It is the window the marked classes start.',
  'WayPoint.Tests.HeadlessEdge': 'It is the browser the marked classes start.',
  'WayPoint.Tests.TestRunShapeTests': 'It only looks the names up in the sources.',
  'WayPoint.Tests.QuietTestProgram': 'Its copy of the test program runs in the modes without a window only.',
};
const unmarked = (texts) => texts.flatMap(classesIn).filter((c) => c.opens && !c.desktop && !NEEDS_DESKTOP[c.name] && !NO_WINDOW[c.name]).map((c) => c.name);

test('a class that opens a window has a mark or a reason', () => {
  const texts = sources();
  assert.deepEqual(unmarked(texts), []);
  for (const name of Object.keys(NO_WINDOW)) assert.ok(texts.flatMap(classesIn).some((c) => c.name === name && c.opens), `${name} no longer needs a word here`);
  // Each way to a window is found, and belongs to the class it stands in.
  for (const line of ['[RuntimeFact]', '[RuntimeTheory(Skip = "x")]', '[Trait("a", "b"), RuntimeFact]', '[Fact, RuntimeTheory]', 'using var ui = new UiThread();', 'var ui = new WayPoint.Tests.UiThread();', 'private readonly UiThread _ui = new();', 'await using var edge = await HeadlessEdge.Open();', 'DesktopRig rig;', 'OwnTestWindow.Show();']) {
    const source = (outer, inner) => `namespace A;\npublic class Outer\n{\n    private class Inner\n    {\n        ${inner}\n    }\n    ${outer}\n}\n`;
    assert.deepEqual([unmarked([source('', line)]), unmarked([source(line, '')])], [['A.Outer+Inner'], ['A.Outer']], line);
  }
});

/** docs/ is the website: the tools' own tests look at it. */
const DOCUMENT = /^docs\/|\.md$|(^|\/)LICENSE$/;
/** Their own tests are quick, so they run after every change. */
const QUICK_ONLY = ['.github/', 'tools/release/', 'tools/site/'];

test('each area on the list has its paths, and each path is there and in one area', () => {
  const used = new Set();
  for (const name of [DEAR.net, DEAR.desktop, DEAR.page].flatMap(Object.keys)) {
    assert.ok(areasOf(name).length, `${name} has no area`);
    for (const area of areasOf(name)) assert.ok(used.add(area) && DEAR.areas[area]?.length, `${name}: ${area}`);
  }
  const files = spawnSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard'], { cwd: fileURLToPath(new URL('../../', import.meta.url)), encoding: 'utf8', maxBuffer: 1 << 26 }).stdout.split('\0');
  assert.ok(files.length > 1000);
  const paths = Object.values(DEAR.areas).flat();
  assert.deepEqual(paths.filter((path) => !path || !files.some((file) => file.startsWith(path))), []);
  assert.deepEqual(paths.filter((path, i) => paths.indexOf(path) !== i), []);
  // As wide as a whole project, a file nobody thought of would be in an area.
  const wide = [...files.filter((file) => file.endsWith('.csproj')).map((file) => file.slice(0, file.lastIndexOf('/') + 1)), 'src/web/src/', 'tests/fixtures/', 'tools/', 'design-system/'];
  assert.ok(wide.length > 8);
  assert.deepEqual(paths.filter((path) => wide.some((folder) => folder.startsWith(path))), []);
  // What a build is made of touches every test.
  const builds = files.filter((file) => /\.(csproj|slnx|props|targets)$|(^|\/)(package(-lock)?\.json|(vite\.config|tsconfig)[^/]*)$/.test(file));
  assert.ok(builds.length > 10);
  assert.deepEqual(builds.filter((file) => paths.some((path) => file.startsWith(path))), []);
  // An area without a member runs nothing slow: it may hold only what no test drives.
  const idle = Object.entries(DEAR.areas).filter(([area]) => !used.has(area)).flatMap(([, held]) => held);
  assert.deepEqual(files.filter((file) => idle.some((path) => file.startsWith(path)) && !DOCUMENT.test(file) && !QUICK_ONLY.some((path) => file.startsWith(path))), []);
  assert.deepEqual(DEAR.areas.tools, QUICK_ONLY);
  assert.deepEqual(paths.filter((path) => 'tools/tests/'.startsWith(path) || path.startsWith('tools/tests/')), []);
});

test('each page test on the list is there, and each that draws a page is on it', () => {
  const files = [...pageFiles().keys()], web = new URL('../../src/web/', import.meta.url);
  assert.deepEqual(Object.keys(DEAR.page).filter((name) => !files.includes(name)), []);
  const drawing = files.filter((name) => /testing\/dom\.ts/.test(readFileSync(new URL(name, web), 'utf8')));
  assert.ok(drawing.length > 100);
  assert.deepEqual(drawing.filter((name) => !DEAR.page[name]), []);
});

test('what the parts share out first is on the list', () => {
  assert.deepEqual(LONG_NET.filter((name) => !DEAR.net[name.replace('WayPoint.Tests.', '')]), []);
  assert.deepEqual(LONG_PAGE.filter((name) => !DEAR.page[name]), []);
});

test('the classes that watch over every change are never on the list', () => {
  const classes = new Set(sources().flatMap(classesIn).map((c) => c.name));
  for (const name of ['Plugins.ProductWordTests', 'OutsideCallsTests', 'WordsTests', 'PinnedFilesTests', 'TestRunShapeTests', 'FramingHeaderTests', 'OnlyOnAPressTests', 'WiringTests', 'PcOpenTests']) {
    assert.ok(classes.has(`WayPoint.Tests.${name}`), `${name} is gone`);
    for (const list of [DEAR.net, DEAR.desktop]) assert.ok(!Object.hasOwn(list, name), name);
  }
});

test('the list and its scripts name no place on a computer', () => {
  const place = /\b[A-Za-z]:[\\/]|\bUsers[\\/]|(?<![\w.])\/home\/|(?<![\w.:/\\*)\]])\/[A-Za-z]\/\w|%[A-Za-z]\w*%|(?<!\\)(\\\\){1,2}[A-Za-z][\w.-]*\\{1,2}[\w$]/;
  for (const name of readdirSync(new URL('.', import.meta.url))) assert.doesNotMatch(readFileSync(new URL(name, import.meta.url), 'utf8'), place, name);
  for (const path of [['C:', 'dev'], ['', 'Users', 'someone']]) for (const by of ['/', '\\']) assert.match(path.join(by), place);
  const by = '\\', name = 'PROFILE';
  for (const path of [['', 'c', 'dev'].join('/'), `"${['', 'd', 'x'].join('/')}"`, `%${name}%${by}x`, ['', '', 'server', 'share'].join(by), ['', '', 'server', 'share'].join(by + by)]) assert.match(path, place, path);
  for (const text of ['https://example.org/a/b', 'src/web/a/b.ts', '/\\w+\\.cs$/', '100 % of 5 %']) assert.doesNotMatch(text, place, text);
});
