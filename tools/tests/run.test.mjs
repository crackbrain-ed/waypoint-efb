// What .github/workflows/tests.yml may do, what tools/tests/run.mjs leaves out, and when a run is red.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { LEAST_NET, LEAST_PAGE, NEEDS_DESKTOP, classesIn, leftOut, net, page, readNode, readTrx, settings, sources } from './run.mjs';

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
    'github.event.pull_request.head.sha || github.sha', '!cancelled()']));
}

function pinned(text) {
  const uses = all(text, /^.*\buses:.*$/gm);
  assert.ok(uses.length > 0);
  for (const line of uses) assert.match(line, /^ +(- )?uses: actions\/[\w-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$/);
}

function honest(text) {
  const code = bare(text);
  assert.match(code, /^defaults:\n {2}run:\n {4}shell: bash\n\S/m);
  for (const key of all(code.slice(code.indexOf('\njobs:')), /^ {4}([\w-]+):/gm)) assert.ok(['name', 'runs-on', 'timeout-minutes', 'permissions', 'steps'].includes(key), key);
  const every = steps(text);
  for (const { name, uses, run, with: _, 'working-directory': __, ...more } of every) {
    // One plain command to a step, so its own exit code is the step's.
    if (run !== undefined) assert.doesNotMatch(run, /[\n|&;<>$]/);
    assert.deepEqual(more, uses?.startsWith('actions/upload-artifact@') ? { if: '${{ !cancelled() }}' } : {});
  }
  for (const what of ['build', 'net', 'page']) assert.equal(every.filter((s) => s.run === `node tools/tests/run.mjs ${what}`).length, 1, what);
}

function limited(text) {
  assert.equal(all(text, /^ {4}timeout-minutes: [1-3]\d$/gm).length, all(text, /^ {4}runs-on: /gm).length);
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
  ['run.mjs net', 'run.mjs ${{ github.event.pull_request.title }}']));

test('R2: every action is GitHub\'s own and pinned to one commit', () => refused(pinned,
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1', '@v7'],
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1', '@3d3c42e'],
  ['actions/upload-artifact@', 'someone/upload-artifact@']));

test('R3: no step hides a failure or is passed over', () => refused(honest,
  ['run.mjs net', 'run.mjs net | tee net.txt'],
  ['run.mjs net\n', 'run.mjs net\n          || true\n'],
  ['run.mjs net\n', 'run.mjs net\n\n          || true\n'],
  ['run: node tools/tests/run.mjs page', 'run: |\n          node tools/tests/run.mjs page\n          echo done'],
  ['      - name: Test\n', '      - name: Test\n        continue-on-error: true\n'],
  ['      - name: Test\n', '      - name: Test\n        if: false\n'],
  ['      - name: Test\n', '      - if: false\n        name: Test\n'],
  ['      - name: Test\n', '      - name: Test\n        shell: bash {0} || true\n'],
  ['    timeout-minutes: 30\n', '    timeout-minutes: 30\n    continue-on-error: true\n'],
  ['    shell: bash\n', '    shell: bash +e {0}\n']));

test('R4: every job has a time limit', () => refused(limited, ['    timeout-minutes: 30\n', '']));

/** A folder for results; what the runs say goes there and not into the summary of a real run. */
function quiet(t) {
  const folder = mkdtempSync(join(tmpdir(), 'wp-tests-')), before = process.env.GITHUB_STEP_SUMMARY;
  process.env.GITHUB_STEP_SUMMARY = join(folder, 'summary.md');
  t.mock.method(console, 'log', () => {});
  t.after(() => {
    if (before === undefined) delete process.env.GITHUB_STEP_SUMMARY; else process.env.GITHUB_STEP_SUMMARY = before;
    rmSync(folder, { recursive: true, force: true, maxRetries: 5 });
  });
  return folder;
}

const trx = ({ passed = LEAST_NET, failed = 0, skipped = 0, outcome = 'Completed' }) => `${'<UnitTestResult testName="A.Fell(text: &quot;&lt;&quot;)" outcome="Failed">'.repeat(failed)}
  <UnitTestResult testName="A.Waits" outcome="NotExecuted" /><ResultSummary outcome="${outcome}"><Counters total="${passed + failed + skipped}" executed="${passed + failed}" passed="${passed}" />`;

test('R3, R4: a .NET run is green only when all that was listed ran and passed', (t) => {
  const folder = quiet(t), out = join(folder, 'net'), [away] = leftOut(sources());
  const names = (count) => [...Array.from({ length: count }, (_, i) => `    WayPoint.Tests.Example.Case(at: ${i})`), `    ${away}.Case`].join('\r\n');
  /** Stands in for dotnet: lists the cases, checks how the run is asked for, and leaves a result unless it is null. */
  const run = (result, { status = 0, list = names(LEAST_NET), listStatus = 0 } = {}) => {
    const asked = [];
    const code = net((args) => {
      asked.push(args);
      if (args.includes('--list-tests')) return { status: listStatus, stdout: list };
      const after = (name) => args[args.indexOf(name) + 1];
      assert.equal(readFileSync(after('--settings'), 'utf8'), settings(leftOut(sources())));
      assert.ok(args.includes('--blame-hang'));
      assert.equal(after('--blame-hang-timeout'), '5m');
      if (result) writeFileSync(join(after('--results-directory'), after('--logger').split('LogFileName=')[1]), trx(result));
      return { status };
    }, out);
    assert.equal(asked.length, 2);
    return code;
  };
  assert.equal(run({}), 0);
  assert.match(readFileSync(process.env.GITHUB_STEP_SUMMARY, 'utf8'), new RegExp(`\\| ${LEAST_NET} \\| 0 \\| 0 \\| 1 in \\d+ classes \\|`));
  assert.ok(existsSync(join(out, 'net.trx')));
  // The green result above is still there.
  assert.equal(run(null, { status: 1 }), 1, 'a crash');
  run({});
  assert.equal(run(null), 1, 'no result');
  assert.equal(run({}, { status: 1 }), 1, 'the exit code');
  assert.equal(run({}, { status: null }), 1, 'ended from outside');
  assert.equal(run({ failed: 1 }), 1, 'one failed');
  assert.equal(run({ outcome: 'Aborted' }), 1, 'aborted');
  assert.equal(run({ passed: LEAST_NET - 1 }, { list: names(5) }), 1, 'too few');
  assert.equal(run({ passed: 0, skipped: LEAST_NET }), 1, 'all skipped');
  assert.equal(run({}, { list: names(LEAST_NET + 1) }), 1, 'fewer than listed');
  assert.equal(run({}, { list: '' }), 1, 'nothing listed');
  assert.equal(run({}, { listStatus: 1 }), 1, 'no list');
});

const said = ({ passed = LEAST_PAGE, failed = 0, end = 'ℹ skipped 1\nℹ todo 0\n' } = {}) => `ℹ tests 9\nℹ pass ${passed}\nℹ fail ${failed}\nℹ cancelled 0\n${end}`;

test('R3: a run of the page tests is green only when enough ran and all passed', async (t) => {
  const folder = quiet(t), script = join(folder, 'say.mjs');
  const run = (text, status = 0) => {
    writeFileSync(script, `process.stdout.write(${JSON.stringify(text)}); process.exitCode = ${status};`);
    return page(`node "${script}"`, () => {});
  };
  assert.equal(await run(said()), 0);
  assert.equal(await run(said(), 1), 1);
  assert.equal(await run(said({ failed: 1 })), 1);
  assert.equal(await run(said({ passed: LEAST_PAGE - 1 })), 1);
  assert.equal(await run(said({ end: '' })), 1);
});

test('the two kinds of result are read', () => {
  assert.deepEqual(readTrx(trx({ passed: 1, failed: 1, skipped: 1, outcome: 'Failed' })), { outcome: 'Failed', passed: 1, failed: 1, skipped: 1, names: ['A.Fell(text: "<")'] });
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
  assert.match(settings(['A.B.Shown', 'A.C']), /<TestCaseFilter>FullyQualifiedName!~A\.B\.Shown\.&amp;FullyQualifiedName!~A\.C\.<\/TestCaseFilter>/);
});

test('R3, R4: the list of what needs a desktop fits the sources', () => {
  const texts = sources(), classes = texts.flatMap(classesIn);
  const marks = texts.flatMap((text) => all(text, /^\s*\[.*\bCollection\((.*?)\)/gm));
  assert.ok(marks.length > 20);
  // A collection of another kind has to say here first whether it needs a desktop.
  for (const mark of marks) assert.match(mark, /^(WebView2Tests\.\w+|WindowsProgramTests\.Name)$/);
  for (const name of Object.keys(NEEDS_DESKTOP)) assert.ok(classes.some((c) => c.name === name && !c.desktop), `${name} is gone or has a mark: take it off the list`);
  assert.equal(leftOut(texts).length, marks.length + Object.keys(NEEDS_DESKTOP).length);
});
