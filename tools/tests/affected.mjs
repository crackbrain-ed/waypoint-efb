// The tests a change needs: every quick one, and of the slow ones on dear.json those in the areas the change touches.
//   node tools/tests/affected.mjs              builds, runs, and says what was left out
//     --base <ref>     compares with that instead of origin/dev
//     --add a,b        classes, page files or areas to run besides
//     --desktop        runs the chosen classes that open a window too
//     --print          only says what would run
//     --no-build       takes the build that is there
//     --again          only what failed in the run before, on the same commit
// Nothing here takes a test out.
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEAR, TEST, areasOf, build, classOf, classesIn, net, page, pageFiles, readNode, readTrx, sourceFiles } from './run.mjs';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
const SOURCES = 'tests/WayPoint.Tests/', SPACE = 'WayPoint.Tests.';
const pagePath = (file) => (file.startsWith('src/web/') ? file.slice('src/web/'.length) : `../../${file}`);
const repoPath = (name) => (name.startsWith('../../') ? name.slice('../../'.length) : `src/web/${name}`);

/** What changed since the branch left its base, committed or not, a renamed file under both names; null when git can't tell. */
export function changed(base, git) {
  const said = [git(['diff', '--name-only', '--no-renames', '-z', '--merge-base', base, '--']), git(['ls-files', '-z', '--others', '--exclude-standard'])];
  return said.some(({ status }) => status !== 0) ? null : [...new Set(said.flatMap(({ stdout }) => stdout.split('\0')).filter(Boolean))];
}

/** The names a test file gives to others, and whether a text uses one. A list that only names it, as text or as typeof, does not. */
const typesOf = (text) => [...text.matchAll(/^(?:[a-z]+ )*(?:class|record|struct|interface|enum) (?:struct |class )?(\w+)/gm)].map((m) => m[1]);
const uses = (text, types) => types.length > 0 && new RegExp(`\\b(${types.join('|')})\\b`).test(text.replace(/"[\w.+]*"|typeof\([\w.]+\)|^using .*|\/\/.*/gm, ''));

/** `sources` and `pages` hold the text of every .NET and page test by its name, `read` gives the text of a changed file. */
export function choose(files, { list, sources, pages, read, add = [], desktop = false }) {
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
    if (/^src\/.*\.cs$/.test(file) && /"\/api\//.test(read(file))) touched.add('answers');
    pick(pagePath(file), 'changed');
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
    if (['--desktop', '--print', '--no-build', '--again'].includes(word)) how[word.slice(2)] = true;
    else if (word === '--base' && /^(?!-)[\w./-]+$/.test(words[0] ?? '')) how.base = words.shift();
    else if (word === '--add' && /^[^-]/.test(words[0] ?? '')) how.add.push(...words.shift().split(','));
    else return null;
  }
  // Beside --again another choice would be passed over.
  return how.again && argv.some((word) => !['--again', '--desktop', '--no-build'].includes(word)) ? null : how;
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

/** The page files that failed; null when one failed in a file that is no test itself. */
function filesIn(text, pages) {
  const found = [...(text.split(/^\S+ failing tests:\r?$/m).slice(1).at(-1) ?? '').matchAll(/^test at (.+?):\d+:\d+\r?$/gm)].map((m) => m[1].replaceAll('\\', '/'));
  return found.length && found.every((file) => pages.includes(file)) ? [...new Set(found)] : null;
}

const REAL = { git: (args) => spawnSync('git', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 28 }), build: () => build(false), echo: (text) => process.stdout.write(text), out: join(ROOT, 'TestResults'), list: DEAR };

export async function main(argv, { git, build: make, dotnet, node, echo, out, list } = REAL) {
  const how = wordsOf(argv), kept = join(out, 'affected.json');
  if (!how) { console.error('node tools/tests/affected.mjs [--base <ref>] [--add a,b] [--desktop] [--print] [--no-build] | --again [--desktop] [--no-build]'); return 2; }
  const commit = git(['rev-parse', 'HEAD']).stdout.trim(), pages = [...pageFiles().keys()], began = Date.now();
  let said;
  if (how.again) {
    said = existsSync(kept) ? JSON.parse(readFileSync(kept, 'utf8')) : {};
    if (!commit || said.commit !== commit) { console.error('There is no result of a run on this commit.'); return 2; }
  } else {
    const read = (file) => (existsSync(join(ROOT, file)) ? readFileSync(join(ROOT, file), 'utf8') : git(['show', `${how.base}:${file}`]).stdout ?? '');
    const files = changed(how.base, git);
    const choice = choose(files, { list, sources: sourceFiles(), pages: new Map(pages.map((name) => [name, read(repoPath(name))])), read, add: how.add, desktop: how.desktop });
    if (choice.unknown.length) { console.error(`Not known: ${choice.unknown.join(', ')}`); return 2; }
    say(how, files, commit, choice);
    if (how.print) return 0;
    rmSync(kept, { force: true });
    if (!choice.cheap.net.length || !choice.cheap.page.length) { console.error('No quick test is there.'); return 1; }
    const { why, unknown, cheap, ...more } = choice;
    said = { commit, command: ['node tools/tests/affected.mjs', ...argv].join(' '), files, ...more, runs: {} };
  }

  // Each part as it ran last; one that failed without saying where runs again as a whole.
  const left = Object.values(said.leftOut).flat();
  const only = (part) => (how.again && said.runs[part].fell ? (name) => said.runs[part].fell.includes(name) : (name) => !left.includes(name));
  const parts = ['net', 'page'].filter((part) => !how.again || said.runs[part]?.code !== 0);
  if (how.again && !how.desktop && parts.includes('net') && said.desktop.some(only('net'))) { console.error('What failed needs a desktop: --again --desktop.'); return 2; }
  if (!how['no-build'] && make() !== 0) return 1;
  const now = {};
  if (parts.includes('net')) {
    const code = net(undefined, dotnet, join(out, 'net'), (name) => only('net')(name.slice(SPACE.length))), trx = join(out, 'net/net.trx');
    const result = existsSync(trx) ? readTrx(readFileSync(trx, 'utf8')) : null, names = result?.names ?? [], later = code === 0 ? names : [];
    const fell = [...new Set(names.map((name) => classOf(name)?.slice(SPACE.length)))], whole = result?.outcome === 'Failed' && !result.broken && !fell.includes(undefined);
    now.net = { code, passed: (result?.passed ?? 0) + later.length, failed: (result?.failed ?? 0) - later.length, names, passedOnlyOnSecondRun: later, fell: whole && fell.length ? fell : null };
  }
  if (parts.includes('page')) {
    let text = '';
    const code = await page(undefined, node, (more) => { text += more; echo(more); }, only('page')), result = readNode(text);
    now.page = { code, passed: result?.passed ?? 0, failed: result?.failed ?? 0, names: result?.names ?? [], fell: filesIn(text, pages) };
  }
  if (how.again) said.again = [...(said.again ?? []), now];
  else said.first = now;
  Object.assign(said.runs, now);
  said.seconds = Math.round((Date.now() - began) / 1000);
  mkdirSync(out, { recursive: true });
  writeFileSync(kept, JSON.stringify(said, null, 1));
  const sum = (what) => Object.values(now).reduce((all, part) => all + part[what], 0);
  console.log(`${commit} | ${['node tools/tests/affected.mjs', ...argv].join(' ')} | passed ${sum('passed')} | failed ${sum('failed')} | left out ${left.length} | ${said.seconds} s`);
  return Object.values(said.runs).some(({ code }) => code !== 0) ? 1 : 0;
}

if (process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url))) process.exitCode = await main(process.argv.slice(2));
