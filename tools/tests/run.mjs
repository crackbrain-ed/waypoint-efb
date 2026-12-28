// The tests that need no desktop, as .github/workflows/tests.yml runs them:
//   node tools/tests/run.mjs build   the .NET tests, against the stand-in for SimConnect
//   node tools/tests/run.mjs net     those tests, without the classes that need a desktop
//   node tools/tests/run.mjs page    the tests of the page and of the tools, after npm ci in src/web
import { spawn, spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, readFileSync, readdirSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
export const TESTS = join(ROOT, 'tests/WayPoint.Tests');
const DLL = join(TESTS, 'bin/x64/Release/net10.0-windows/win-x64/WayPoint.Tests.dll');

/** Classes that need a desktop and are in no lane of WebView2Tests or WindowsProgramTests, each with its reason. */
export const NEEDS_DESKTOP = {
  'WayPoint.Tests.CrashLineTests': "Windows' crash dialog opens, in a child process.",
};

/** The fewest cases that make a green run, a little under what there is: a filter or a list that drops too much is red. Lower one only with tests that were removed. */
export const LEAST_NET = 9200, LEAST_PAGE = 2500;

/** The classes of one source file by their full names, a nested one as Outer+Inner, and whether a mark puts it on the desktop. */
export function classesIn(source) {
  const space = source.match(/^namespace ([\w.]+)/m)?.[1];
  const found = [], around = [];
  let desktop = false;
  for (const line of source.split(/\r?\n/)) {
    if (/^\s*\[.*\bCollection\((WebView2Tests|WindowsProgramTests)\./.test(line)) desktop = true;
    const [, indent, name] = line.match(/^(\s*)(?:\[.*\]\s*)?(?:[a-z]+ )*class (\w+)/) ?? [];
    if (!name) continue;
    while (around.length && around.at(-1).depth >= indent.length) around.pop();
    around.push({ depth: indent.length, name });
    found.push({ name: `${space}.${around.map((a) => a.name).join('+')}`, desktop });
    desktop = false;
  }
  return found;
}

export const sources = () => readdirSync(TESTS, { recursive: true }).map((file) => file.replaceAll('\\', '/'))
  .filter((file) => file.endsWith('.cs') && !/^(bin|obj)\//.test(file)).map((file) => readFileSync(join(TESTS, file), 'utf8'));

export const leftOut = (texts) => [...new Set([...texts.flatMap(classesIn).filter((c) => c.desktop).map((c) => c.name), ...Object.keys(NEEDS_DESKTOP)])].sort();

/** In a file: so many names don't fit on a command line. The dot keeps a class whose name only starts the same, and the nested ones. */
export const settings = (classes) => `<RunSettings><RunConfiguration><TestCaseFilter>${classes.map((c) => `FullyQualifiedName!~${c}.`).join('&amp;')}</TestCaseFilter></RunConfiguration></RunSettings>`;

const plain = (text) => text.replace(/&#x([0-9a-f]+);/gi, (_, code) => String.fromCodePoint(parseInt(code, 16)))
  .replaceAll('&lt;', '<').replaceAll('&gt;', '>').replaceAll('&quot;', '"').replaceAll('&amp;', '&');

export function readTrx(text) {
  const of = (tag, name) => tag?.match(new RegExp(` ${name}="([^"]*)"`))?.[1];
  const counters = text.match(/<Counters [^>]*>/)?.[0];
  const [total, executed, passed] = ['total', 'executed', 'passed'].map((name) => Number(of(counters, name)));
  return {
    outcome: of(text.match(/<ResultSummary [^>]*>/)?.[0], 'outcome'), passed, failed: executed - passed, skipped: total - executed,
    names: [...text.matchAll(/<UnitTestResult [^>]*>/g)].filter(([tag]) => !['Passed', 'NotExecuted'].includes(of(tag, 'outcome'))).map(([tag]) => plain(of(tag, 'testName'))),
  };
}

/** What node's own report says at its end, whatever a test printed before; null when it never got there. */
export function readNode(text) {
  const said = (name) => Number([...text.matchAll(new RegExp(`^\\S+ ${name} (\\d+)\\r?$`, 'gm'))].at(-1)?.[1] ?? NaN);
  const [passed, failed, cancelled, skipped, todo] = ['pass', 'fail', 'cancelled', 'skipped', 'todo'].map(said);
  if ([passed, failed, cancelled, skipped, todo].some(Number.isNaN)) return null;
  const list = failed + cancelled > 0 ? text.split(/^\S+ failing tests:\r?$/m).slice(1).at(-1) ?? '' : '';
  return { outcome: 'Completed', passed, failed: failed + cancelled, skipped: skipped + todo, names: [...list.matchAll(/^✖ (.*?)(?: \([\d.]+ms\))?\r?$/gm)].map((m) => m[1]) };
}

/** Why a run is red, in words; empty when it is green. */
export function whyRed({ code, result, least = 1, listed = 0 }) {
  if (!result) return [`The run ended with ${code} and left no result.`];
  const why = [];
  if (code !== 0) why.push(`The run ended with ${code}.`);
  if (!(result.failed === 0)) why.push(`${result.failed} failed.`);
  if (result.outcome !== 'Completed') why.push(`The run did not end by itself: ${result.outcome}.`);
  const ran = result.passed + result.failed;
  if (!(ran >= least)) why.push(`Only ${ran} ran, at least ${least} must.`);
  if (!(ran + result.skipped >= listed)) why.push(`${listed} were to run, the result holds ${ran + result.skipped}.`);
  return why;
}

function report(title, { result, why, out = null, classes = [] }) {
  const commit = process.env.COMMIT ?? spawnSync('git', ['-C', ROOT, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).stdout.trim();
  const merged = process.env.GITHUB_EVENT_NAME === 'pull_request' ? ', merged into dev' : '';
  const { passed, failed, skipped, names } = result ?? { passed: '?', failed: '?', skipped: '?', names: [] };
  const lines = [`### ${title}: ${why.length ? 'red' : 'green'}`, '', `Commit ${commit}${merged}`, '',
    '| Passed | Failed | Skipped | Left out, needs a desktop |', '|---|---|---|---|', `| ${passed} | ${failed} | ${skipped} | ${out === null ? 'none' : `${out} in ${classes.length} classes`} |`, '',
    ...why.map((line) => `- ${line}`), ''];
  if (names.length) lines.push('~~~', ...names.slice(0, 200), ...(names.length > 200 ? [`and ${names.length - 200} more`] : []), '~~~', '');
  if (classes.length) lines.push('<details><summary>Left out</summary>', '', ...classes.map((c) => `- ${c}`), '', '</details>', '');
  console.log(lines.join('\n'));
  if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${lines.join('\n')}\n`);
  return why.length ? 1 : 0;
}

function build() {
  const { status } = spawnSync('dotnet', ['build', TESTS, '-c', 'Release', '-p:Platform=x64', '-p:SimConnectStandIn=true', `-p:NodeDir=${dirname(process.execPath)}`,
    '-nologo', '--disable-build-servers'], { cwd: ROOT, stdio: 'inherit' });
  return status === 0 ? 0 : report('Build of the .NET tests', { result: null, why: [`The build ended with ${status}.`] });
}

const dotnet = (args, options) => spawnSync('dotnet', args, { cwd: ROOT, ...options });

export function net(start = dotnet, out = join(ROOT, 'TestResults/net')) {
  const file = join(out, 'net.runsettings'), trx = join(out, 'net.trx');
  // A result of an earlier run must never stand for this one.
  rmSync(out, { recursive: true, force: true });
  mkdirSync(out, { recursive: true });
  const classes = leftOut(sources());
  writeFileSync(file, settings(classes));
  const list = start(['test', DLL, '--list-tests'], { encoding: 'utf8', maxBuffer: 1e8 });
  const cases = [...(list.stdout ?? '').matchAll(/^ {4}(WayPoint\..*)$/gm)].map((m) => m[1]);
  const away = cases.filter((name) => classes.some((c) => name.startsWith(`${c}.`))).length;
  const { status } = start(['test', DLL, '--settings', file, '--logger', 'trx;LogFileName=net.trx', '--results-directory', out,
    '--blame-hang', '--blame-hang-timeout', '5m', '--blame-hang-dump-type', 'none'], { stdio: 'inherit' });
  const result = existsSync(trx) ? readTrx(readFileSync(trx, 'utf8')) : null;
  const why = whyRed({ code: status, result, least: LEAST_NET, listed: cases.length - away });
  if (list.status !== 0 || !cases.length) why.push(`The tests could not be listed: ${list.status}, ${cases.length} found.`);
  return report('.NET tests', { result, why, out: away, classes });
}

export async function page(command = 'npm test', echo = (part) => process.stdout.write(part)) {
  let text = '';
  const run = spawn(command, { cwd: join(ROOT, 'src/web'), shell: true, stdio: ['ignore', 'pipe', 'inherit'] });
  run.stdout.setEncoding('utf8').on('data', (part) => { text += part; echo(part); });
  const code = await new Promise((done) => run.on('close', done).on('error', () => done(-1)));
  const result = readNode(text);
  return report('Page tests', { result, why: whyRed({ code, result, least: LEAST_PAGE }) });
}

// Real paths: the folder may be reached through a junction.
if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) {
  const what = { build, net, page }[process.argv[2]];
  if (!what) console.error('node tools/tests/run.mjs build | net | page');
  process.exitCode = what ? await what() : 2;
}
