// The tests that need no desktop, as .github/workflows/tests.yml runs them:
//   node tools/tests/run.mjs build   the .NET tests, against the stand-in for SimConnect
//   node tools/tests/run.mjs net     those tests, without the classes that need a desktop, and on GitHub without what is too slow there
//   node tools/tests/run.mjs page    the tests of the page and of the tools, after npm ci in src/web
// With 2/4 behind net or page: the second of four parts. Together the parts are the whole.
import { spawn, spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, globSync, mkdirSync, readFileSync, readdirSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
const WEB = join(ROOT, 'src/web');
export const TESTS = join(ROOT, 'tests/WayPoint.Tests');
const DLL = join(TESTS, 'bin/x64/Release/net10.0-windows/win-x64/WayPoint.Tests.dll');

/** The slow tests and those on the desktop, each with the areas it drives. A changed file is in every area with a path it starts with, the short and the long; one in no area may touch them all. */
export const DEAR = JSON.parse(readFileSync(new URL('./dear.json', import.meta.url), 'utf8'));
export const areasOf = (name, list = DEAR) => {
  const member = list.net[name] ?? list.desktop[name] ?? list.page[name] ?? [];
  return [member.area ?? member].flat();
};

/** Classes that need a desktop and are in no lane of WebView2Tests or WindowsProgramTests, each with its reason. */
export const NEEDS_DESKTOP = Object.fromEntries(Object.entries(DEAR.desktop).filter(([, member]) => member.why).map(([name, { why }]) => [`WayPoint.Tests.${name}`, why]));

/** Classes that GitHub's runner is too slow for, each with its reason. They are left out there only: by hand they run. */
export const TOO_SLOW_ON_GITHUB = {
  'WayPoint.Tests.LockHostTests+OnTheLiveChannel': 'The program closes a channel that answers too late, and there the test does.',
};

/** What takes longest, the longest on GitHub first: the parts share it out before the rest. A new one is not missed, only its part takes longer. */
export const LONG_NET = ['Plugins.PluginOffInFlightTests', 'Plugins.PluginOffBeforeTests', 'SessionRestartTests', 'BookingRestartTests', 'ReportKeptRestartTests', 'ReportKeptTests', 'ReportKeptLaterTests',
  'Plugins.ExampleWithoutTests', 'BackupHostTests', 'PlanSessionAwayTests', 'PlanSessionUnaskedTests', 'PlanSessionTests', 'PegasusTakenBackLaterHostTests', 'PegasusTakenBackLastHostTests',
  'PegasusTakenBackHostTests', 'PegasusOnePressRestartHostTests', 'Plugins.PluginFlightTests', 'PegasusHandlingHostTests', 'PilotNameTests', 'LogbookBookTests', 'VPilotHostTests', 'KeptPlansTests',
  'Plugins.PluginSwitchHostTests', 'PinnedHandledTests', 'PinnedUnsentReportTests', 'PinnedFlightTests', 'PinnedFlightSimBriefTests', 'PinnedFlightOfflineTests', 'Plugins.OwnProfilesTests',
  'Plugins.ExampleServicesTests', 'ToldAtLandingTests', 'Plugins.RoleMissingTests', 'PhoneHostTests', 'VamsysRunTests', 'PinnedAskPressesTests', 'Plugins.InventedFlightTests', 'GapsTests',
  'ClosingFlightTests'].map((name) => `WayPoint.Tests.${name}`);
export const LONG_PAGE = ['pages/onceInAView', 'pages/fly/before', 'pages/debrief/debriefScene', 'pages/fly/beforeCases', 'pages/onDevice', 'pages/logbook/FlightSet', 'wire/drawn/fly', 'wire/drawn/insights', 'wire/drawn/after', 'pages/fly/beforeOnce', 'lineRules',
  'pages/logbook/steps', 'stage/behind', 'pages/debrief/debrief', 'pages/settings/Plugins'].map((name) => `src/${name}.test.ts`);

/** The fewest cases that make a green run of the whole, a little under what there is: a filter or a list that drops too much is red. Lower one only with tests that were removed. */
export const LEAST_NET = 9200, LEAST_PAGE = 2500;

const WINDOW = /\bRuntime(Fact|Theory)\b|\bnew ([\w.]+\.)?UiThread\(|\bUiThread \w+.*= new\(|HeadlessEdge|DesktopRig|OwnTestWindow\./;

export const TEST = /^\s*\[.*\b\w*(Fact|Theory)\b/m;

/** The classes of one source file by their full names, a nested one as Outer+Inner, whether a mark puts it on the desktop, and whether its own lines open a window or hold a test. */
export function classesIn(source) {
  const space = source.match(/^namespace ([\w.]+)/m)?.[1];
  const found = [], around = [], open = [];
  let desktop = false;
  for (const line of source.split(/\r?\n/)) {
    if (/^\s*\[.*\bCollection\((WebView2Tests|WindowsProgramTests)\./.test(line)) desktop = true;
    const [, indent, name] = line.match(/^(\s*)(?:\[.*\]\s*)?(?:[a-z]+ )*class (\w+)/) ?? [];
    if (!name) {
      const own = open.at(-1);
      if (own && WINDOW.test(line)) own.found.opens = true;
      if (own && TEST.test(line)) own.found.tests = true;
      // The outermost stays open: a text over several lines may hold a brace at its start too.
      if (open.length > 1 && line === `${own.indent}}`) open.pop();
      continue;
    }
    while (around.length && around.at(-1).depth >= indent.length) around.pop();
    around.push({ depth: indent.length, name });
    while (open.length && open.at(-1).indent.length >= indent.length) open.pop();
    found.push({ name: `${space}.${around.map((a) => a.name).join('+')}`, desktop, opens: WINDOW.test(line.slice(line.indexOf(`class ${name}`) + 6 + name.length)) });
    open.push({ indent, found: found.at(-1) });
    desktop = false;
  }
  return found;
}

export const sourceFiles = () => new Map(readdirSync(TESTS, { recursive: true }).map((file) => file.replaceAll('\\', '/'))
  .filter((file) => file.endsWith('.cs') && !/^(bin|obj)\//.test(file)).map((file) => [file, readFileSync(join(TESTS, file), 'utf8')]));
export const sources = () => [...sourceFiles().values()];

/** The classes that need a desktop, by name, each with its reason. */
export const leftOut = (texts) => new Map([...texts.flatMap(classesIn).filter((c) => c.desktop).map((c) => [c.name, 'Opens a window or a browser.']), ...Object.entries(NEEDS_DESKTOP)].sort(([a], [b]) => (a < b ? -1 : 1)));

/** In a file: so many names don't fit on a command line. The dot keeps out a class whose name only starts the same, and the nested ones. */
export const settings = (classes) => `<RunSettings><RunConfiguration><TestCaseFilter>${classes.map((c) => `FullyQualifiedName~${c}.`).join('|')}</TestCaseFilter></RunConfiguration></RunSettings>`;

/** Shares names with their sizes out over parts: the long ones in turn, there and back, then each of the rest, the biggest first, where there is least. */
export function share(sizes, long, of) {
  const parts = Array.from({ length: of }, () => ({ names: [], size: 0 }));
  const put = (part, name) => { part.names.push(name); part.size += sizes.get(name); };
  const first = long.filter((name) => sizes.has(name));
  first.forEach((name, i) => put(parts[Math.floor(i / of) % 2 ? of - 1 - (i % of) : i % of], name));
  const rest = [...sizes.keys()].filter((name) => !first.includes(name)).sort((a, b) => sizes.get(b) - sizes.get(a) || (a < b ? -1 : 1));
  for (const name of rest) put(parts.reduce((least, part) => (part.size < least.size ? part : least)), name);
  return parts;
}

const plain = (text) => text.replace(/&#x([0-9a-f]+);/gi, (_, code) => String.fromCodePoint(parseInt(code, 16)))
  .replaceAll('&lt;', '<').replaceAll('&gt;', '>').replaceAll('&quot;', '"').replaceAll('&amp;', '&');

export function readTrx(text) {
  const of = (tag, name) => tag?.match(new RegExp(` ${name}="([^"]*)"`))?.[1];
  const counters = text.match(/<Counters [^>]*>/)?.[0];
  const [total, executed, passed] = ['total', 'executed', 'passed'].map((name) => Number(of(counters, name)));
  const cases = [...text.matchAll(/<UnitTestResult [^>]*>/g)].map(([tag]) => ({ name: plain(of(tag, 'testName')), outcome: of(tag, 'outcome') }));
  // Beside a line for each failed case, an error of the run itself: a host that crashed, or one that was ended.
  const errors = [...text.matchAll(/<RunInfo [^>]*outcome="Error"[^>]*>([\s\S]*?)<\/RunInfo>/g)].filter(([, said]) => !/\[FAIL\]\s*<\/Text>/.test(said));
  return {
    outcome: of(text.match(/<ResultSummary [^>]*>/)?.[0], 'outcome'), passed, failed: executed - passed, skipped: total - executed,
    names: cases.filter((c) => !['Passed', 'NotExecuted'].includes(c.outcome)).map((c) => c.name), stood: cases.filter((c) => c.outcome === 'Passed').map((c) => c.name), broken: errors.length > 0,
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
  if (result.broken) why.push('The run itself broke.');
  if (result.outcome !== 'Completed') why.push(`The result says ${result.outcome}.`);
  const ran = result.passed + result.failed;
  if (!(ran >= least)) why.push(`Only ${ran} ran, at least ${least} must.`);
  if (!(ran + result.skipped >= listed)) why.push(`${listed} were to run, the result holds ${ran + result.skipped}.`);
  return why;
}

const NONE = 'None of the tests that are there was chosen.';
const WHOLE = { at: 1, of: 1 };
const named = (title, { at, of }) => (of > 1 ? `${title} ${at} of ${of}` : title);

function report(title, { result, why, out = null, classes = new Map(), later = [] }) {
  const commit = process.env.COMMIT ?? spawnSync('git', ['-C', ROOT, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).stdout.trim();
  const merged = process.env.GITHUB_EVENT_NAME === 'pull_request' ? ', merged into dev' : '';
  const { passed, failed, skipped, names } = result ?? { passed: '?', failed: '?', skipped: '?', names: [] };
  const lines = [`### ${title}: ${why.length ? 'red' : 'green'}`, '', `Commit ${commit}${merged}`, '',
    '| Passed | Failed | Skipped | Left out |', '|---|---|---|---|', `| ${passed} | ${failed} | ${skipped} | ${out === null ? 'none' : `${out} in ${classes.size} classes`} |`, '',
    ...why.map((line) => `- ${line}`), ''];
  if (later.length) lines.push('Passed only on its second run:', '', '~~~', ...later, '~~~', '');
  if (names.length) lines.push('~~~', ...names.slice(0, 200), ...(names.length > 200 ? [`and ${names.length - 200} more`] : []), '~~~', '');
  if (classes.size) lines.push('<details><summary>Left out</summary>', '', ...[...classes].map(([name, reason]) => `- ${name}: ${reason}`), '', '</details>', '');
  console.log(lines.join('\n'));
  // GitHub shows this line beside the run. A line break would end it, so that goes in code.
  if (later.length) console.log(`::warning::Passed only on its second run: ${later.join(', ').replaceAll('%', '%25').replaceAll('\r', '%0D').replaceAll('\n', '%0A')}`);
  if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${lines.join('\n')}\n`);
  return why.length ? 1 : 0;
}

/** Without the stand-in for SimConnect it is the build one flies with. */
export function build(standIn = true) {
  const { status } = spawnSync('dotnet', ['build', TESTS, '-c', 'Release', '-p:Platform=x64', ...(standIn ? ['-p:SimConnectStandIn=true'] : []), `-p:NodeDir=${dirname(process.execPath)}`,
    '-nologo', '--disable-build-servers'], { cwd: ROOT, stdio: 'inherit' });
  return status === 0 ? 0 : report('Build of the .NET tests', { result: null, why: [`The build ended with ${status}.`] });
}

/** The class of a case that is listed or has run, by its full name. */
const classOf = (name) => name.match(/^(WayPoint\.[\w.+]+)\.\w+/)?.[1];

const dotnet = (args, options) => spawnSync('dotnet', args, { cwd: ROOT, ...options });

/** `only` says by its full name whether a class runs, one that needs a desktop too; without it all run but those. */
export function net(part = WHOLE, start = dotnet, out = join(ROOT, 'TestResults/net'), only) {
  const title = named('.NET tests', part);
  // A result of an earlier run must never stand for this one.
  rmSync(out, { recursive: true, force: true });
  mkdirSync(out, { recursive: true });
  const list = start(['test', DLL, '--list-tests'], { encoding: 'utf8', maxBuffer: 1e8 });
  const desktop = new Map([...leftOut(sources())].filter(([name]) => !only?.(name))), slow = new Map(process.env.GITHUB_ACTIONS && !only ? Object.entries(TOO_SLOW_ON_GITHUB) : []);
  const classes = new Map([...desktop, ...slow]), sizes = new Map();
  let kept = 0, away = 0;
  for (const name of (list.stdout ?? '').split(/\r?\n/).filter((line) => line.startsWith('    ')).map((line) => classOf(line.slice(4)))) {
    if (!name) continue;
    if (!desktop.has(name)) kept++;
    if (only && !only(name) && !classes.has(name)) classes.set(name, 'Not chosen.');
    if (classes.has(name)) away++;
    else sizes.set(name, (sizes.get(name) ?? 0) + 1);
  }
  // Without the whole list nobody knows what to leave out, so nothing is started.
  if (list.status !== 0 || kept < LEAST_NET) {
    return report(title, { result: null, why: [`The list of the tests ended with ${list.status} and holds ${kept}, at least ${LEAST_NET} must be there.`], out: away, classes });
  }
  const mine = share(sizes, LONG_NET, part.of)[part.at - 1];
  // A filter without a name would run every class, the windows too.
  if (only && !mine.names.length) return report(title, { result: null, why: [NONE], out: away, classes });
  const run = (name, these) => {
    const file = join(out, `${name}.runsettings`), trx = join(out, `${name}.trx`);
    writeFileSync(file, settings(these));
    // Each test is said as it ends, so a run that is cut off shows how far it came.
    const { status } = start(['test', DLL, '--settings', file, '--logger', `trx;LogFileName=${name}.trx`, '--logger', 'console;verbosity=normal', '--results-directory', out,
      '--blame-hang', '--blame-hang-timeout', '5m', '--blame-hang-dump-type', 'none'], { stdio: 'inherit' });
    return { code: status, result: existsSync(trx) ? readTrx(readFileSync(trx, 'utf8')) : null };
  };
  const first = run('net', mine.names), least = { least: only ? 1 : Math.floor(LEAST_NET / part.of), listed: mine.size };
  const why = whyRed({ ...first, ...least }), failed = first.result?.names ?? [];
  // One more run for a few that failed, and only where nothing else is wrong. Rows of a theory have no filter, so their whole classes run.
  const mended = { ...first.result, passed: first.result?.passed + failed.length, failed: first.result?.failed - failed.length, outcome: 'Completed', names: [] };
  const again = [...new Set(failed.map(classOf))];
  const byItself = first.code === 1 && first.result?.outcome === 'Failed' && !first.result.broken;
  if (byItself && failed.length >= 1 && failed.length <= 5 && again.every((name) => mine.names.includes(name)) && !whyRed({ code: 0, result: mended, ...least }).length) {
    const second = run('again', again);
    if (!whyRed(second).length && failed.every((name) => second.result.stood.includes(name))) return report(title, { result: mended, why: [], out: away, classes, later: failed });
    why.push('The second run of the classes that failed did not pass either.');
  }
  return report(title, { result: first.result, why, out: away, classes });
}

/** The files npm test names, each with the number of tests one can see in it. */
export function pageFiles() {
  const { test } = JSON.parse(readFileSync(join(WEB, 'package.json'), 'utf8')).scripts;
  const files = [...test.matchAll(/"([^"]+)"/g)].flatMap(([, pattern]) => globSync(pattern, { cwd: WEB })).map((file) => file.replaceAll('\\', '/'));
  return new Map(files.map((file) => [file, readFileSync(join(WEB, file), 'utf8').match(/^\s*(await )?(t\.)?(test|it)\(/gm)?.length ?? 1]));
}

const node = (files) => spawn(process.execPath, ['--test', ...files], { cwd: WEB, stdio: ['ignore', 'pipe', 'inherit'] });

export async function page(part = WHOLE, start = node, echo = (text) => process.stdout.write(text), only = undefined) {
  const { names } = share(new Map([...pageFiles()].filter(([name]) => !only || only(name))), LONG_PAGE, part.of)[part.at - 1];
  // Without a file node would look for tests by itself.
  if (only && !names.length) return report(named('Page tests', part), { result: null, why: [NONE] });
  let text = '';
  const run = start(names);
  run.stdout.setEncoding('utf8').on('data', (more) => { text += more; echo(more); });
  const code = await new Promise((done) => run.on('close', done).on('error', () => done(-1)));
  const result = readNode(text);
  return report(named('Page tests', part), { result, why: whyRed({ code, result, least: only ? 1 : Math.floor(LEAST_PAGE / part.of), listed: only ? names.length : 0 }) });
}

/** "2/4" as { at: 2, of: 4 }, the whole without a word, null for anything else. */
export function partOf(word) {
  if (word === undefined) return WHOLE;
  const [, at, of] = word.match(/^([1-9])\/([1-9])$/)?.map(Number) ?? [];
  return at <= of ? { at, of } : null;
}

// Real paths: the folder may be reached through a junction.
if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) {
  const what = { build: () => build(), net, page }[process.argv[2]], part = partOf(process.argv[3]);
  if (!what || !part) console.error('node tools/tests/run.mjs build | net [2/4] | page [2/3]');
  process.exitCode = what && part ? await what(part) : 2;
}
