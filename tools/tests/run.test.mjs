// What .github/workflows/tests.yml may do, what tools/tests/run.mjs leaves out, and when a run is red.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { LEAST_NET, NEEDS_DESKTOP, classesIn, leftOut, readNode, readTrx, settings, sources, whyRed } from './run.mjs';

const FLOW = readFileSync(new URL('../../.github/workflows/tests.yml', import.meta.url), 'utf8').replaceAll('\r\n', '\n');
const all = (text, what) => [...text.matchAll(what)].map((m) => m[1] ?? m[0]);

function rights(text) {
  assert.deepEqual(all(text, /^on:\n((?: .*\n)+)/gm), ['  pull_request:\n    branches: [dev]\n  push:\n    branches: [dev]\n  workflow_dispatch:\n']);
  // Nothing at the top, reading in each job, and no other line about rights.
  assert.equal(all(text, /^permissions: \{\}$/gm).length, 1);
  const jobs = all(text, /^ {4}runs-on: (.*)$/gm).length;
  assert.equal(all(text, /^ {4}permissions:\n {6}contents: read\n {4}steps:$/gm).length, jobs);
  assert.equal(all(text, /permissions/g).length, jobs + 1);
  assert.doesNotMatch(text, /secrets|token/i);
  assert.equal(all(text, /uses: actions\/checkout@.*\n {8}with:\n {10}persist-credentials: false\n/g).length, all(text, /actions\/checkout/g).length);
  // Every expression there is; none of them holds words that a pull request can choose.
  assert.deepEqual(new Set(all(text, /\$\{\{ (.*?) \}\}/g)), new Set(['github.event.pull_request.number || github.run_id', "github.event_name == 'pull_request'",
    'github.event.pull_request.head.sha || github.sha', '!cancelled()']));
}

function pinned(text) {
  const uses = all(text, /^.*\buses:.*$/gm);
  assert.ok(uses.length > 0);
  for (const line of uses) assert.match(line, /^ +(- )?uses: actions\/(checkout|setup-node|upload-artifact)@[0-9a-f]{40} # v\d+\.\d+\.\d+$/);
}

function honest(text) {
  // One command to a step, so its own exit code is the step's.
  assert.deepEqual(new Set(all(text, /^.*\brun: *(.*)$/gm).slice(1)), new Set(['git config --global core.autocrlf false', 'dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature',
    'node tools/tests/run.mjs build', 'node tools/tests/run.mjs net', 'npm ci --no-audit --no-fund', 'node tools/tests/run.mjs page']));
  assert.doesNotMatch(text, /continue-on-error/);
  assert.deepEqual(all(text, /^ +if: .*$/gm), ['        if: ${{ !cancelled() }}']);
}

const limited = (text) => assert.equal(all(text, /^ {4}timeout-minutes: [1-3]\d$/gm).length, all(text, /^ {4}runs-on: /gm).length);

const refused = (check, ...changes) => {
  check(FLOW);
  for (const [from, to] of changes) {
    assert.ok(FLOW.includes(from), from);
    assert.throws(() => check(FLOW.replace(from, () => to)), undefined, to);
  }
};

test('R1: the workflow can only read, and no secret reaches a pull request', () => refused(rights,
  ['  pull_request:', '  pull_request_target:'],
  ['permissions: {}', 'permissions: write-all'],
  ['permissions: {}\n', ''],
  ['      contents: read', '      contents: write'],
  ['      contents: read', '      contents: read\n      checks: write'],
  ['          persist-credentials: false\n', ''],
  ['persist-credentials: false', 'persist-credentials: true'],
  ['  DOTNET_NOLOGO: 1', '  KEY: ${{ secrets.KEY }}'],
  ['  DOTNET_NOLOGO: 1', '  KEY: ${{ github.token }}'],
  ['node tools/tests/run.mjs net', 'echo ${{ github.event.pull_request.title }}']));

test('R2: every action is GitHub\'s own and pinned to one commit', () => refused(pinned,
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1', '@v7'],
  ['@3d3c42e5aac5ba805825da76410c181273ba90b1', '@3d3c42e'],
  ['# v7.2.0', ''],
  ['actions/upload-artifact@', 'someone/upload-artifact@']));

test('R3: no step hides a failure', () => refused(honest,
  ['run.mjs net', 'run.mjs net | tee net.txt'],
  ['run.mjs net', 'run.mjs net || true'],
  ['run: node tools/tests/run.mjs page', 'run: |\n          node tools/tests/run.mjs page\n          echo done'],
  ['      - name: Test\n', '      - name: Test\n        continue-on-error: true\n'],
  ['      - name: Test\n', '      - name: Test\n        if: false\n']));

test('R3: a run is green only when enough ran and all of it passed', () => {
  const result = { outcome: 'Completed', passed: 10, failed: 0, skipped: 1, names: [] };
  assert.deepEqual(whyRed({ code: 0, result, least: 10, listed: 11 }), []);
  for (const bad of [
    { code: 1, result }, { code: null, result }, { code: 0, result: null }, { code: 0, result, least: 11 }, { code: 0, result, listed: 12 },
    { code: 0, result: { ...result, failed: 1 } }, { code: 0, result: { ...result, outcome: 'Aborted' } }, { code: 0, result: { ...result, passed: 0 } },
    { code: 0, result: { ...result, passed: NaN } }, { code: 0, result: readTrx('<TestRun>') },
  ]) assert.notDeepEqual(whyRed(bad), [], JSON.stringify(bad));
  assert.ok(LEAST_NET > 0);
});

test('the two kinds of result are read', () => {
  assert.deepEqual(readTrx(`<UnitTestResult executionId="1" testName="A.Fell(text: &quot;&lt;&quot;)" outcome="Failed"><UnitTestResult testName="A.Stood" outcome="Passed" />
    <UnitTestResult testName="A.Waits" outcome="NotExecuted" /><ResultSummary outcome="Failed"><Counters total="3" executed="2" passed="1" failed="1" />`),
  { outcome: 'Failed', passed: 1, failed: 1, skipped: 1, names: ['A.Fell(text: "<")'] });
  const ends = (rest) => `✖ fell (2.5ms)\nℹ tests 4\nℹ suites 0\nℹ pass 1\nℹ fail 1\nℹ cancelled 1\n${rest}`;
  assert.deepEqual(readNode(ends('ℹ skipped 1\nℹ todo 0\nℹ duration_ms 9\n\n✖ failing tests:\n\ntest at a.test.ts:1:1\n✖ fell (2.5ms)\n  Error: no\n')),
    { outcome: 'Completed', passed: 1, failed: 2, skipped: 1, names: ['fell'] });
  assert.equal(readNode(ends('')), null);
});

test('R4: every job has a time limit', () => refused(limited, ['    timeout-minutes: 30\n', '']));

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
  assert.deepEqual(classesIn(source).filter((c) => c.desktop).map((c) => c.name), ['A.B.Shown', 'A.B.ShownToo+Inner']);
  assert.deepEqual(classesIn(source).filter((c) => !c.desktop).map((c) => c.name), ['A.B.Shown+Rig', 'A.B.Shown+WithoutBrowser', 'A.B.ShownToo']);
  assert.equal(settings(['A.B.Shown', 'A.C']).match(/<TestCaseFilter>(.*)<\/TestCaseFilter>/)[1], 'FullyQualifiedName!~A.B.Shown.&amp;FullyQualifiedName!~A.C.');
});

test('R3, R4: the list of what needs a desktop fits the sources', () => {
  const texts = sources(), classes = texts.flatMap(classesIn), out = leftOut(texts);
  const marks = texts.flatMap((text) => all(text, /^\s*\[.*\bCollection\((.*?)\)/gm));
  assert.ok(marks.length > 20);
  // A collection of another kind has to say here first whether it needs a desktop.
  for (const mark of marks) assert.match(mark, /^(WebView2Tests\.\w+|WindowsProgramTests\.Name)$/);
  for (const [name, reason] of Object.entries(NEEDS_DESKTOP)) {
    assert.ok(classes.some((c) => c.name === name && !c.desktop), `${name} is gone or has a mark: take it off the list`);
    assert.ok(reason.length > 10, name);
  }
  assert.equal(out.length, marks.length + Object.keys(NEEDS_DESKTOP).length);
});
