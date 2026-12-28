// Runs the tests a change needs: every quick one, and of the slow ones on dear.json those in the areas it touches.
//   node tools/tests/affected.mjs [--print] [--add a,b] [--desktop] [--no-build] [--base origin/<branch>]
// --print only says what would run. --add runs more: classes, page files or areas. --desktop runs the chosen classes that open a window too.
// It compares with origin/dev or the --base, and nothing takes a test out.
import { spawnSync } from 'node:child_process';
import { existsSync, globSync, mkdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { join, posix } from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEAR, TEST, areasOf, build, classesIn, net, page, pageFiles, readNode, readTrx, sourceFiles } from './run.mjs';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
const SOURCES = 'tests/WayPoint.Tests/', SPACE = 'WayPoint.Tests.', TESTING = 'src/web/src/testing/';
const pagePath = (file) => (file.startsWith('src/web/') ? file.slice('src/web/'.length) : `../../${file}`);
const repoPath = (name) => (name.startsWith('../../') ? name.slice('../../'.length) : `src/web/${name}`);

/** What changed since the branch left its base, committed or not, a renamed file under both names; null when git can't tell. */
export function changed(base, git) {
  const said = [git(['diff', '--name-only', '--no-renames', '-z', '--merge-base', base, '--']), git(['ls-files', '-z', '--others', '--exclude-standard'])];
  return said.some(({ status }) => status !== 0) ? null : [...new Set(said.flatMap(({ stdout }) => stdout.split('\0')).filter(Boolean))];
}

/** The names a test file gives to others, and whether a text uses one. A list that only names it, as text or as typeof, does not. */
const typesOf = (text) => [...text.matchAll(/^(?:[a-z]+ )*(?:class|record|struct|interface|enum) (\w+)/gm)].map((m) => m[1]);
const uses = (text, types) => types.length > 0 && new RegExp(`\\b(${types.join('|')})\\b`).test(text.replace(/"[\w.+]*"|typeof\([\w.]+\)|^using [\w.]+;|\/\/.*/gm, ''));

/** Where a page file's imports lead, each with whether only the start of the path is known. */
function importsOf(file, text) {
  const found = [...text.matchAll(/\b(?:from|import)\s*\(?\s*['"`](\.[^'"`\n]+)/g)].map(([, to]) => [posix.join(posix.dirname(file), to.split('${')[0]), /\$\{|\/$/.test(to)]);
  // It imports what each part names in part(), so the part counts as the one that does.
  if (file === `${TESTING}drawnPart.ts`) return found.filter(([, open]) => !open);
  if (found.some(([to]) => to === `${TESTING}drawnPart.ts`)) for (const [, said] of text.matchAll(/\bpart\(([^)]*)\)/g)) {
    const names = said.match(/^\s*'[^']*',\s*\[((?:\s*'[\w.]+',?)*)\s*\]\s*,?\s*$/)?.[1].match(/[\w.]+/g);
    found.push(...(names?.map((name) => [`${TESTING}covered/${name}.ts`, false]) ?? [[`${TESTING}covered/`, true]]));
  }
  return found;
}

/** The page files that import a file, through others too. */
function importersOf(file, imports) {
  const reached = new Set([file]);
  for (const one of reached) for (const [from, leads] of imports) if (leads.some(([to, open]) => (open ? one.startsWith(to) : one === to))) reached.add(from);
  return reached;
}

/** `sources` and `pages` hold the text of every .NET and page test by its name, `web` gives that of every file of the page by its path, `read` that of a changed file, and `was` how it was. */
export function choose(files, { list, sources, pages, read, was = () => '', web = () => new Map(), add = [], desktop = false }) {
  const areas = Object.entries(list.areas);
  const classes = new Map([...sources].map(([file, text]) => [file, classesIn(text).map((c) => ({ ...c, name: c.name.slice(SPACE.length) }))]));
  const every = [...classes.values()].flat();
  // A class with a mark opens a window, on the list or not.
  const slow = { net: Object.keys(list.net), page: Object.keys(list.page), desktop: [...new Set([...Object.keys(list.desktop), ...every.filter((c) => c.desktop).map((c) => c.name)])] };
  const members = Object.values(slow).flat(), usersOf = (file, text) => [...sources].filter(([name, other]) => name !== file && uses(other, typesOf(text)));
  const unknown = add.filter((name) => !Object.hasOwn(list.areas, name) && !pages.has(name) && !every.some((c) => c.name === name));
  const touched = new Set(add.filter((name) => Object.hasOwn(list.areas, name))), why = new Map(), beyond = files ? [] : ['git does not say what changed'];
  const pick = (name, reason) => { if (members.includes(name) && !why.has(name)) why.set(name, reason); };
  for (const name of add) pick(name, 'asked for');
  let imports;

  for (const file of files ?? []) {
    const own = areas.filter(([, paths]) => paths.some((path) => file.startsWith(path))).map(([area]) => area);
    for (const area of own) touched.add(area);
    if (file.startsWith(SOURCES) && file.endsWith('.cs')) {
      const text = read(file), users = usersOf(file.slice(SOURCES.length), text);
      // What helps other tests may touch them all.
      if (!TEST.test(text) || users.some(([user, other]) => !TEST.test(other) && usersOf(user, other).length)) beyond.push(file);
      for (const { name } of classesIn(text)) pick(name.slice(SPACE.length), 'changed');
      for (const [user] of users) for (const { name } of classes.get(user)) pick(name, `uses ${file.slice(SOURCES.length)}`);
    } else if (!own.length) beyond.push(file);
    if (/^src\/.*\.cs$/.test(file) && [read(file), was(file)].some((text) => /"\/api\//.test(text))) touched.add('answers');
    pick(pagePath(file), 'changed');
    if (file.startsWith(TESTING)) {
      imports ??= [...web(), ...[...pages].map(([name, text]) => [repoPath(name), text])].map(([path, text]) => [path, importsOf(path, text)]);
      const reached = importersOf(file, imports), told = [...pages.keys()].some((name) => reached.has(repoPath(name)));
      for (const name of slow.page) if (!told || reached.has(repoPath(name))) pick(name, `uses ${file.slice(TESTING.length)}`);
    }
    if (file.startsWith('tests/fixtures/')) {
      const fixture = file.slice(file.lastIndexOf('/') + 1);
      for (const [source, text] of sources) if (text.includes(fixture)) for (const { name } of classes.get(source)) pick(name, `names ${fixture}`);
      for (const [name, text] of pages) if (text.includes(fixture)) pick(name, `names ${fixture}`);
    }
  }
  for (const name of members) {
    const area = areasOf(name, list).find((one) => touched.has(one));
    if (area) pick(name, area);
    if (beyond.length) pick(name, 'everything');
  }
  const [chosen, rest] = [true, false].map((is) => (part) => slow[part].filter((name) => why.has(name) === is));
  return {
    unknown, everything: beyond.length > 0, beyond, areas: [...touched].sort(), why,
    cheap: { net: [...new Set(every.filter((c) => c.tests && !members.includes(c.name)).map((c) => c.name))], page: [...pages.keys()].filter((name) => !members.includes(name)) },
    net: chosen('net'), page: chosen('page'), desktop: desktop ? chosen('desktop') : [], needsDesktop: desktop ? [] : chosen('desktop'),
    leftOut: { net: rest('net'), page: rest('page'), desktop: desktop ? rest('desktop') : slow.desktop },
  };
}

/** The words behind the command; null for one that is not known. */
export function wordsOf(argv) {
  const how = { base: 'origin/dev', add: [] }, words = [...argv];
  while (words.length) {
    const word = words.shift();
    if (['--desktop', '--print', '--no-build'].includes(word)) how[word.slice(2)] = true;
    else if (word === '--base' && /^origin\/[\w./-]+$/.test(words[0] ?? '')) how.base = words.shift();
    else if (word === '--add' && /^[^-]/.test(words[0] ?? '')) how.add.push(...words.shift().split(','));
    else return null;
  }
  return how;
}

function say(how, files, commit, choice) {
  const names = (title, list, reason) => (list.length ? [`${title} (${list.length}):`, ...list.map((name) => `  ${name}${reason ? `: ${choice.why.get(name)}` : ''}`)] : []);
  const { net: dearNet, page: dearPage, desktop } = choice.leftOut;
  console.log([`Compared with ${how.base}, at ${commit}: ${files?.length ?? 'unknown'} changed files.`,
    ...names('In no area, so everything runs', choice.beyond), `Areas: ${choice.areas.join(', ') || 'none'}`,
    `Runs: ${choice.cheap.net.length} quick classes and ${choice.cheap.page.length} quick page files, and of the slow ones`,
    ...names('Classes', [...choice.net, ...choice.desktop], true), ...names('Page files', choice.page, true), ...names('Needs a desktop, not run', choice.needsDesktop, true),
    `Left out: ${dearNet.length} classes, ${dearPage.length} page files, ${desktop.length} classes that need a desktop`, ...[dearNet, dearPage, desktop].map((list) => `  ${list.join(', ') || 'none'}`), ''].join('\n'));
}

const REAL = { git: (args) => spawnSync('git', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 28 }), build: () => build(false), echo: (text) => process.stdout.write(text), out: join(ROOT, 'TestResults'), list: DEAR };

export async function main(argv, { git, build: make, dotnet, node, echo, out, list } = REAL) {
  const how = wordsOf(argv), kept = join(out, 'affected.json'), command = ['node tools/tests/affected.mjs', ...argv].join(' ');
  if (!how) { console.error('node tools/tests/affected.mjs [--print] [--add a,b] [--desktop] [--no-build] [--base origin/<branch>]'); return 2; }
  // Compared with itself a branch has changed nothing. Windows finds a branch in any case.
  if (how.base.toLowerCase() === `origin/${git(['rev-parse', '--abbrev-ref', 'HEAD']).stdout.trim()}`.toLowerCase()) { console.error(`${how.base} is this branch itself.`); return 2; }
  const commit = git(['rev-parse', 'HEAD']).stdout.trim(), began = Date.now(), text = (file) => readFileSync(join(ROOT, file), 'utf8');
  const was = (file) => git(['show', `${how.base}:${file}`]).stdout ?? '', read = (file) => (existsSync(join(ROOT, file)) ? text(file) : was(file));
  const web = () => new Map(globSync('src/web/src/**/*.{ts,tsx}', { cwd: ROOT }).map((file) => file.replaceAll('\\', '/')).map((file) => [file, text(file)]));
  const files = changed(how.base, git), pages = new Map([...pageFiles().keys()].map((name) => [name, text(repoPath(name))]));
  const choice = choose(files, { list, sources: sourceFiles(), pages, read, was, web, add: how.add, desktop: how.desktop });
  if (choice.unknown.length) { console.error(`Not known: ${choice.unknown.join(', ')}`); return 2; }
  say(how, files, commit, choice);
  if (how.print) return 0;
  rmSync(kept, { force: true });
  if (!choice.cheap.net.length || !choice.cheap.page.length) { console.error('No quick test is there.'); return 1; }
  if (!how['no-build'] && make() !== 0) return 1;

  const left = Object.values(choice.leftOut).flat(), only = (name) => !left.includes(name), trx = join(out, 'net/net.trx');
  const netCode = net(undefined, dotnet, join(out, 'net'), (name) => only(name.slice(SPACE.length)));
  const result = existsSync(trx) ? readTrx(readFileSync(trx, 'utf8')) : null, names = result?.names ?? [], later = netCode === 0 ? names : [];
  let said = '';
  const pageCode = await page(undefined, node, (more) => { said += more; echo(more); }, only), drawn = readNode(said);
  const runs = {
    net: { code: netCode, passed: (result?.passed ?? 0) + later.length, failed: (result?.failed ?? 0) - later.length, names, passedOnlyOnSecondRun: later },
    page: { code: pageCode, passed: drawn?.passed ?? 0, failed: drawn?.failed ?? 0, names: drawn?.names ?? [] },
  };
  const { why, unknown, cheap, ...more } = choice, seconds = Math.round((Date.now() - began) / 1000);
  mkdirSync(out, { recursive: true });
  writeFileSync(kept, JSON.stringify({ commit, command, files, ...more, runs, seconds }, null, 1));
  console.log(`${commit} | ${command} | passed ${runs.net.passed + runs.page.passed} | failed ${runs.net.failed + runs.page.failed} | left out ${left.length} | ${seconds} s`);
  return netCode || pageCode ? 1 : 0;
}

if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) process.exitCode = await main(process.argv.slice(2));
