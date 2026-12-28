// What tools/tests/affected.mjs chooses for a change, on made-up lists, and that it can't be told to run less.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { changed, choose, main, wordsOf } from './affected.mjs';
import { DEAR, LEAST_NET, classesIn, pageFiles, sources } from './run.mjs';

const LIST = {
  areas: { sky: ['src/Sky/'], wind: ['src/Sky/Wind'], gate: ['src/Gate/'], answers: ['tests/fixtures/kept/'], 'page-sky': ['src/web/src/sky/'], text: ['docs/'] },
  net: { SkyTests: 'sky', WindTests: ['wind', 'gate'], KeptTests: 'answers' },
  desktop: { SkyWindowTests: { area: 'sky', why: 'It opens a window.' }, GateWindowTests: 'gate' },
  page: { 'src/sky/sky.test.ts': 'page-sky', 'src/kept.test.ts': 'answers' },
};
const source = (name, { body = '', mark = '', test = '[Fact]' } = {}) => `using WayPoint.Tests.Rig;\nnamespace WayPoint.Tests;\n${mark}public class ${name}\n{\n    ${test}\n    public void Case() { ${body} }\n}\n`;
const SOURCES = {
  'SkyTests.cs': source('SkyTests'), 'WindTests.cs': source('WindTests', { body: 'Read("day.json"); new Rig();' }), 'KeptTests.cs': source('KeptTests', { body: 'QuickTests.Make();' }),
  'QuickTests.cs': source('QuickTests'), 'RigTests.cs': source('RigTests'), 'SkyWindowTests.cs': source('SkyWindowTests'), 'GateWindowTests.cs': source('GateWindowTests', { mark: '[Collection(WebView2Tests.One)]\n' }),
  'Rig.cs': source('Rig', { test: '', body: 'RigTests.Make();' }), 'Order.cs': source('Order', { test: '', body: '_ = [typeof(SkyTests), "WayPoint.Tests.SkyTests"]; // SkyTests' }), 'OrderTests.cs': source('OrderTests', { body: 'new Order();' }),
};
const PAGES = { 'src/sky/sky.test.ts': '', 'src/kept.test.ts': "read('night.json')", 'src/quick.test.ts': '', '../../tools/quick.test.mjs': '' };

const chosen = (files, { sources = SOURCES, texts = {}, ...more } = {}) => choose(files, {
  list: LIST, sources: new Map(Object.entries(sources)), pages: new Map(Object.entries(PAGES)), read: (file) => texts[file] ?? sources[file.replace('tests/WayPoint.Tests/', '')] ?? '', ...more,
});
const names = (choice) => [...choice.net, ...choice.page, ...choice.desktop, ...choice.needsDesktop].sort();
const ALL = [LIST.net, LIST.desktop, LIST.page].flatMap(Object.keys).sort();

test('rule 1: a file in no area, or a change nobody knows, runs everything', () => {
  for (const files of [null, ['Directory.Build.props'], ['src/Skyline.cs'], ['docs/a.md', '.github/a.yml'], ['tests/WayPoint.Tests/a.csproj']]) {
    const choice = chosen(files);
    assert.deepEqual([choice.everything, names(choice), choice.leftOut.net, choice.leftOut.page], [true, ALL, [], []], String(files));
  }
  assert.deepEqual(chosen(['docs/a.md', 'src/new.cs']).beyond, ['src/new.cs']);
});

test('rules 2 and 4: a file is in every area with a path it starts with, the short and the long, and their members run', () => {
  const choice = chosen(['src/Sky/Wind.cs']);
  assert.deepEqual([choice.areas, names(choice), choice.everything], [['sky', 'wind'], ['SkyTests', 'SkyWindowTests', 'WindTests'], false]);
  assert.deepEqual([...choice.why], [['SkyTests', 'sky'], ['WindTests', 'wind'], ['SkyWindowTests', 'sky']]);
  assert.deepEqual(names(chosen(['src/Sky/Sun.cs'])), ['SkyTests', 'SkyWindowTests']);
  assert.deepEqual(names(chosen(['src/Gate/A.cs'])), ['GateWindowTests', 'WindTests']);
  assert.deepEqual([names(chosen(['docs/a.md'])), names(chosen([]))], [[], []]);
});

test('rule 3: a file with a route touches the answers', () => {
  const texts = { 'src/Sky/Sun.cs': 'app.MapGet("/api/sun", Sun);', 'docs/a.md': '"/api/sun"' };
  assert.deepEqual(chosen(['src/Sky/Sun.cs'], { texts }).areas, ['answers', 'sky']);
  assert.deepEqual(chosen(['docs/a.md'], { texts }).areas, ['text']);
  assert.deepEqual(chosen(['src/Sky/Sun.cs'], { was: (file) => texts[file] }).areas, ['answers', 'sky'], 'its last route is gone');
});

test('rule 5: a changed test runs itself and what uses it, a changed helper runs everything', () => {
  const of = (file, how) => { const choice = chosen([file], how); return choice.everything ? 'everything' : names(choice); };
  // Order.cs only names SkyTests, so it is no user of it.
  assert.deepEqual(of('tests/WayPoint.Tests/SkyTests.cs'), ['SkyTests']);
  assert.deepEqual(of('tests/WayPoint.Tests/GateWindowTests.cs'), ['GateWindowTests']);
  assert.deepEqual(of('tests/WayPoint.Tests/QuickTests.cs'), ['KeptTests']);
  assert.equal(chosen(['tests/WayPoint.Tests/QuickTests.cs']).why.get('KeptTests'), 'uses QuickTests.cs');
  assert.deepEqual(of('src/web/src/kept.test.ts'), 'everything');
  assert.deepEqual(of('src/web/src/sky/sky.test.ts'), ['src/sky/sky.test.ts']);
  assert.equal(chosen(['src/web/src/sky/sky.test.ts']).why.get('src/sky/sky.test.ts'), 'changed');
  assert.equal(of('tests/WayPoint.Tests/Rig.cs'), 'everything');
  assert.equal(of('tests/WayPoint.Tests/RigTests.cs'), 'everything', 'a helper others use builds on it');
  // One that is gone is read as it was.
  const { 'SkyTests.cs': gone, ...sources } = SOURCES;
  assert.deepEqual(of('tests/WayPoint.Tests/SkyTests.cs', { sources, texts: { 'tests/WayPoint.Tests/SkyTests.cs': gone } }), ['SkyTests']);
  assert.equal(of('tests/WayPoint.Tests/SkyTests.cs', { sources }), 'everything');
});

test('rule 5: every kind of type a test file gives away is followed, and a static using too', () => {
  for (const kind of ['public class', 'internal static class', 'public record', 'public readonly record struct', 'public sealed record class', 'internal struct', 'public interface', 'internal enum']) {
    const sources = { ...SOURCES, 'QuickTests.cs': `${source('QuickTests')}\n${kind} Given { }\n`, 'KeptTests.cs': source('KeptTests', { body: 'Take<Given>();' }) };
    assert.deepEqual(names(chosen(['tests/WayPoint.Tests/QuickTests.cs'], { sources })), ['KeptTests'], kind);
  }
  for (const [line, users] of [['using static WayPoint.Tests.QuickTests;', ['KeptTests']], ['using Q = WayPoint.Tests.QuickTests;', ['KeptTests']], ['using WayPoint.QuickTests;', []]]) {
    const sources = { ...SOURCES, 'KeptTests.cs': `${line}\n${source('KeptTests')}` };
    assert.deepEqual(names(chosen(['tests/WayPoint.Tests/QuickTests.cs'], { sources })), users, line);
  }
});

test('rule 5: a changed helper of the page tests runs what imports it, through others and by the names of a part', () => {
  const at = 'src/web/src/testing/', list = { ...LIST, areas: { ...LIST.areas, text: ['docs/', at] }, page: Object.fromEntries(['direct', 'through', 'part', 'open', 'any', 'none'].map((name) => [`src/a/${name}.test.ts`, 'page-sky'])) };
  const texts = {
    direct: "import { a } from '../testing/ground.ts';", through: "await import('../testing/views.ts');", part: "import { part } from '../testing/drawnPart.ts';\nawait part('sky', ['sun', 'sun.set']);",
    open: "import { part } from '../testing/drawnPart.ts';\nawait part('sky', names);", any: 'await import(`../testing/covered/${file}.ts`);', none: '',
  };
  const web = () => new Map([[`${at}views.ts`, "export * from './deep.ts';"], [`${at}deep.ts`, "import './ground.ts';"], [`${at}drawnPart.ts`, 'import(`./covered/${from}.ts`);'], [`${at}covered/sun.set.ts`, "import '../moon.ts';"]]);
  const of = (file) => chosen([at + file], { list, web, pages: new Map([...Object.entries(texts).map(([name, text]) => [`src/a/${name}.test.ts`, text]), ['src/quick.test.ts', "import './testing/quick.ts';"], ['src/testing/own.test.ts', '']]) }).page.map((name) => name.slice(6, -8));
  assert.deepEqual(of('ground.ts'), ['direct', 'through']);
  assert.deepEqual(of('drawnPart.ts'), ['part', 'open']);
  assert.deepEqual(of('covered/sun.ts'), ['part', 'open', 'any']);
  assert.deepEqual(of('covered/rain.ts'), ['open', 'any']);
  assert.deepEqual(of('moon.ts'), ['part', 'open', 'any']);
  assert.deepEqual([of('quick.ts'), of('own.test.ts')], [[], []]);
  assert.deepEqual(of('page.html'), Object.keys(texts), 'nobody says who takes it');
});

test('rule 6: a changed fixture runs what names it, beside its area', () => {
  assert.deepEqual(names(chosen(['tests/fixtures/kept/day.json'])), ['KeptTests', 'WindTests', 'src/kept.test.ts']);
  const choice = chosen(['tests/fixtures/kept/night.json'], { list: { ...LIST, areas: { ...LIST.areas, answers: ['src/Answers/'], text: ['docs/', 'tests/fixtures/kept/'] } } });
  assert.deepEqual([names(choice), choice.why.get('src/kept.test.ts')], [['src/kept.test.ts'], 'names night.json']);
});

test('rule 7: what is asked for runs besides, and only known names count', () => {
  const choice = chosen(['docs/a.md'], { add: ['SkyTests', 'src/kept.test.ts', 'gate', 'QuickTests', 'src/quick.test.ts'] });
  assert.deepEqual([names(choice), choice.unknown], [['GateWindowTests', 'SkyTests', 'WindTests', 'src/kept.test.ts'], []]);
  assert.deepEqual([choice.why.get('SkyTests'), choice.why.get('WindTests')], ['asked for', 'gate']);
  assert.deepEqual(chosen([], { add: ['Sky', 'toString', ''] }).unknown, ['Sky', 'toString', '']);
});

test('rule 8: every quick test runs, whatever changed, and a new one with them', () => {
  const sources = { ...SOURCES, 'NewTests.cs': source('NewTests') };
  for (const files of [[], ['docs/a.md'], ['src/Sky/Wind.cs'], null]) {
    assert.deepEqual(chosen(files, { sources }).cheap, { net: ['QuickTests', 'RigTests', 'OrderTests', 'NewTests'], page: ['src/quick.test.ts', '../../tools/quick.test.mjs'] });
  }
});

test('rule 9: a class that needs a desktop runs only when that is asked for', () => {
  const [without, with_] = [false, true].map((desktop) => chosen(['src/Sky/Sun.cs'], { desktop }));
  assert.deepEqual([without.desktop, without.needsDesktop, without.leftOut.desktop], [[], ['SkyWindowTests'], ['SkyWindowTests', 'GateWindowTests']]);
  assert.deepEqual([with_.desktop, with_.needsDesktop, with_.leftOut.desktop], [['SkyWindowTests'], [], ['GateWindowTests']]);
  // One with a mark that is not on the list yet is no quick class.
  const sources = { ...SOURCES, 'NewWindowTests.cs': source('NewWindowTests', { mark: '[Collection(WebView2Tests.One)]\n' }) };
  const choice = chosen([], { sources });
  assert.ok(choice.leftOut.desktop.includes('NewWindowTests') && !choice.cheap.net.includes('NewWindowTests'));
});

test('rule 10: what runs and what is left out are the whole list, and nothing is in both', () => {
  for (const files of [null, [], ['src/Sky/Wind.cs'], ['tests/fixtures/kept/day.json'], ['docs/a.md']]) for (const desktop of [false, true]) {
    const { net, page, desktop: windows, leftOut } = chosen(files, { desktop });
    assert.deepEqual([...net, ...page, ...windows, ...Object.values(leftOut).flat()].sort(), ALL);
  }
});

test('risk 1: git tells of a change in every form, and one it can\'t tell of is not taken for none', (t) => {
  const folder = mkdtempSync(join(tmpdir(), 'wp-tests-'));
  t.after(() => rmSync(folder, { recursive: true, force: true, maxRetries: 5 }));
  const git = (args) => spawnSync('git', ['-c', 'user.name=a', '-c', 'user.email=a@example.org', '-c', 'commit.gpgsign=false', ...args], { cwd: folder, encoding: 'utf8' });
  const write = (name, text) => { mkdirSync(dirname(join(folder, name)), { recursive: true }); writeFileSync(join(folder, name), text); };
  const commit = () => { git(['add', '-A']); assert.equal(git(['commit', '-qm', 'a']).status, 0); };
  git(['init', '-q', '-b', 'dev']);
  for (const name of ['same', 'gone', 'old', 'edited', 'staged', 'committed']) write(name, `${name}\n`.repeat(20));
  commit();
  git(['checkout', '-qb', 'feature']);
  write('committed', 'new');
  git(['mv', 'old', 'renamed']);
  rmSync(join(folder, 'gone'));
  commit();
  // What came into the base since then is no change of the branch.
  git(['checkout', '-q', 'dev']); write('later', 'a'); commit(); git(['checkout', '-q', 'feature']);
  write('edited', 'new'); write('staged', 'new'); git(['add', 'staged']); write('ü new/a b', 'a');
  assert.deepEqual(changed('dev', git).sort(), ['committed', 'edited', 'gone', 'old', 'renamed', 'staged', 'ü new/a b']);
  assert.equal(changed('nowhere', git), null);
  for (const failing of [0, 1]) { let at = 0; assert.equal(changed('dev', () => ({ status: at++ === failing ? 128 : 0, stdout: '' })), null); }
});

test('risk 2: no word takes a test out, and a change of the list or of these scripts runs everything', () => {
  for (const words of [['--skip', 'a'], ['net'], ['--add'], ['--add', '--print'], ['--base'], ['--base', '--output=x'], ['--base', '--output=origin/x'], ['--base', 'origin/a b'], ['--base', 'origin/a;b'], ['--base', 'origin/'], ['--base', 'HEAD'], ['--base', 'dev'], ['--base', 'c0ffee'], ['--again']]) assert.equal(wordsOf(words), null, words.join(' '));
  assert.deepEqual(wordsOf(['--base', 'origin/x-1.0', '--add', 'a,b', '--add', 'c', '--desktop']), { base: 'origin/x-1.0', add: ['a', 'b', 'c'], desktop: true });
  for (const files of [null, [], ['src/Sky/Wind.cs'], ['src/Gate/A.cs', 'docs/a.md']]) for (const add of [['SkyTests'], ['gate'], ['QuickTests'], ['page-sky', 'src/kept.test.ts']]) {
    const more = names(chosen(files, { add }));
    assert.deepEqual(names(chosen(files)).filter((name) => !more.includes(name)), []);
  }
  for (const name of ['dear.json', 'run.mjs', 'affected.mjs']) assert.ok(choose([`tools/tests/${name}`], { list: DEAR, sources: new Map(), pages: new Map(), read: () => '' }).everything, name);
});

const COMMIT = 'c0ffee';
const FEW = 40, ORDER = Object.keys(DEAR.net);

/** The whole command with stand-ins: git tells of `files`, dotnet lists quick and slow classes and leaves a result, node says what the page tests said. */
function rig(t, files, { fell = [], pageCode = 0, short = 0, status = 0, was = null, list = DEAR } = {}) {
  const folder = mkdtempSync(join(tmpdir(), 'wp-tests-')), before = process.env.GITHUB_STEP_SUMMARY, out = join(folder, 'TestResults');
  delete process.env.GITHUB_STEP_SUMMARY;
  if (before !== undefined) t.after(() => { process.env.GITHUB_STEP_SUMMARY = before; });
  for (const name of ['log', 'error']) t.mock.method(console, name, () => {});
  t.after(() => rmSync(folder, { recursive: true, force: true, maxRetries: 5 }));
  const did = { git: [], builds: 0, net: [], page: [], kept: [] }, kept = join(out, 'affected.json');
  const listed = [...Array.from({ length: LEAST_NET }, (_, i) => `Quick${i % FEW}Tests`), ...ORDER, ...Object.keys(DEAR.desktop)];
  const run = {
    list, out, echo: () => {},
    git: (args) => {
      did.git.push(args);
      if (args[0] === 'rev-parse') return { status: 0, stdout: args.includes('--abbrev-ref') ? 'feature/mine\n' : `${COMMIT}\n` };
      if (args[0] === 'show') return { status: was === null ? 128 : 0, stdout: was ?? '' };
      return { status, stdout: args[0] === 'diff' ? files.join('\0') : '' };
    },
    build: () => { did.builds++; did.kept.push(existsSync(kept)); return 0; },
    dotnet: (args) => {
      if (args.includes('--list-tests')) return { status: 0, stdout: listed.map((name) => `    WayPoint.Tests.${name}.Case`).join('\n') };
      const after = (name) => args[args.indexOf(name) + 1], asked = [...readFileSync(after('--settings'), 'utf8').matchAll(/~WayPoint\.Tests\.([\w.+]+)\.(?=[|<])/g)].map((m) => m[1]);
      did.net.push(asked);
      const count = listed.filter((name) => asked.includes(name)).length - short, bad = fell.filter((name) => asked.includes(name));
      writeFileSync(join(after('--results-directory'), after('--logger').split('LogFileName=')[1]), `${bad.map((name) => `<UnitTestResult testName="WayPoint.Tests.${name}.Case" outcome="Failed">`).join('')}
        <ResultSummary outcome="${bad.length ? 'Failed' : 'Completed'}"><Counters total="${count}" executed="${count}" passed="${count - bad.length}" />`);
      return { status: bad.length ? 1 : 0 };
    },
    node: (names) => {
      did.page.push(names);
      const said = `ℹ pass ${names.length}\nℹ fail ${pageCode}\nℹ cancelled 0\nℹ skipped 0\nℹ todo 0\n`;
      return spawn(process.execPath, ['-e', `process.stdout.write(${JSON.stringify(said)}); process.exitCode = ${pageCode}`]);
    },
  };
  return { did, main: (...words) => main(words, run), result: () => JSON.parse(readFileSync(kept, 'utf8')), kept, printed: () => console.log.mock.calls.map((c) => c.arguments[0]).join('\n') };
}
const QUICK = Array.from({ length: FEW }, (_, i) => `Quick${i}Tests`), REPORT = Object.keys(DEAR.net).filter((name) => [DEAR.net[name]].flat().includes('report'));

test('the command builds, runs the quick tests with the chosen ones, and says what it left out', async (t) => {
  const { did, main: run, result, printed } = rig(t, ['src/WayPoint.Core/Report/A.cs']);
  assert.equal(await run(), 0);
  assert.ok(REPORT.length > 0 && REPORT.length < ORDER.length);
  assert.deepEqual([did.builds, did.net.length, did.net[0].sort()], [1, 1, [...QUICK, ...REPORT].sort()]);
  const slow = Object.keys(DEAR.page).filter((name) => [DEAR.page[name]].flat().includes('report'));
  assert.deepEqual(did.page[0].sort(), [...pageFiles().keys()].filter((name) => !DEAR.page[name] || slow.includes(name)).sort());
  const { leftOut, runs, commit, needsDesktop } = result();
  assert.deepEqual([commit, runs.net.passed, runs.page.passed, leftOut.net.length], [COMMIT, LEAST_NET + REPORT.length, did.page[0].length, ORDER.length - REPORT.length]);
  for (const name of [...leftOut.net, ...leftOut.page, ...leftOut.desktop, ...needsDesktop]) assert.ok(printed().includes(name), name);
  assert.match(printed(), new RegExp(`\n${COMMIT} \\| node tools/tests/affected.mjs \\| passed \\d+ \\| failed 0 \\| left out \\d+ \\| \\d+ s$`));
});

test('rule 9: the command starts no window unless told to', async (t) => {
  const { did, main: run } = rig(t, ['src/WayPoint.Core/Report/A.cs']);
  await run('--no-build');
  await run('--no-build', '--desktop');
  const windows = Object.keys(DEAR.desktop).filter((name) => [DEAR.desktop[name].area ?? DEAR.desktop[name]].flat().includes('report'));
  assert.ok(windows.length > 0);
  assert.deepEqual([did.builds, ...did.net.map((asked) => asked.filter((name) => DEAR.desktop[name]).sort())], [0, [], windows.sort()]);
});

test('risk 3: fewer than were chosen is red, and so is a change without a quick test', async (t) => {
  assert.equal(await rig(t, ['docs/a.md'], { short: 1 }).main(), 1);
  assert.equal(await rig(t, ['docs/a.md'], { fell: ['Quick1Tests', ...QUICK.slice(2, 8)] }).main(), 1);
  assert.equal(await rig(t, ['docs/a.md'], { pageCode: 1 }).main(), 1);
  const text = (names) => Object.fromEntries(names.map((name) => [name, 'text']));
  const all = { net: text(sources().flatMap(classesIn).map((c) => c.name.slice('WayPoint.Tests.'.length))), page: text([...pageFiles().keys()]) };
  for (const part of ['net', 'page']) {
    const { did, main: run } = rig(t, [], { list: { ...DEAR, [part]: all[part] } });
    assert.deepEqual([await run(), did.net, did.page], [1, [], []], part);
  }
});

test('risk 4: a name from git or from a word is only compared', async (t) => {
  const { did, main: run } = rig(t, ['--help.cs', 'src/web/src/a&b.test.ts', '$(x)', 'tests/WayPoint.Tests/`x`.cs']);
  for (const words of [['--base', '--output=x'], ['--add', 'Nowhere'], ['--add', 'SkyTests;x'], ['--nothing']]) assert.equal(await run(...words), 2, words.join(' '));
  assert.deepEqual([did.builds, did.net, did.page], [0, [], []]);
  assert.equal(await run(), 0);
  for (const name of [...did.net.flat(), ...did.page.flat()]) assert.doesNotMatch(name, /^-|[&$`]/);
  // Only a file that is gone is asked for by its name, behind the base.
  for (const args of did.git.filter(([word]) => word === 'show')) assert.match(args[1], /^origin\/dev:/);
});

test('risk 5: the result is of this run, with what failed by name', async (t) => {
  const { did, main: run, result, kept } = rig(t, ['docs/a.md'], { fell: ['Quick3Tests'] });
  assert.equal(await run(), 1);
  assert.deepEqual([result().commit, result().runs.net.names, result().runs.net.failed], [COMMIT, ['WayPoint.Tests.Quick3Tests.Case'], 1]);
  await run();
  assert.deepEqual(did.kept, [false, false], 'gone before the build');
  assert.equal(await run('--print'), 0);
  assert.ok(existsSync(kept));
});

test('risk 1: no base hides what is committed', async (t) => {
  const { did, main: run } = rig(t, []);
  for (const base of ['HEAD', 'feature/mine', 'origin/feature/mine', 'origin/Feature/Mine']) assert.equal(await run('--base', base), 2, base);
  assert.deepEqual([did.builds, did.net, did.page], [0, [], []]);
  assert.equal(await run('--print', '--base', 'origin/feature/mine-too'), 0);
});

test('risk 1: a file that is gone is read as it was', async (t) => {
  const { did, main: run } = rig(t, ['tests/WayPoint.Tests/NoLongerThereTests.cs'], { was: source('NoLongerThereTests') });
  assert.equal(await run(), 0);
  assert.deepEqual(did.net[0].sort(), [...QUICK].sort());
});

test('risk 1: without an answer from git the command runs every slow test', async (t) => {
  const { did, main: run } = rig(t, [], { status: 128 });
  await run('--base', 'origin/nowhere');
  assert.deepEqual(did.net[0].filter((name) => DEAR.net[name]).sort(), [...ORDER].sort());
});
