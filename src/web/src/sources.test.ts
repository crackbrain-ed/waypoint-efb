// The design's example data must not reach the program: it lives in the frames and nowhere else.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import { banned } from './testing/banned.ts';

const src = fileURLToPath(new URL('../../', import.meta.url));
const skipped = /(^|[\\/])(node_modules|dist|bin|obj|testing)([\\/]|$)|\.test\.ts$/;

/** The text of a file without what may stand in that file alone. */
function checked(file: string, text: string): string {
  // The list of known apps names the products there are, among them one whose name is also in the design's example.
  // The city table names the airports of the drawn cities: its keys, in that file only.
  return /(^|[\\/])web[\\/]src[\\/]ui[\\/]lib[\\/]skyline\.ts$/.test(file) ? text.replace(/^ {2}[A-Z]{4}: 'sky-[a-z]+',\r?$/gm, '')
    // An aircraft's profile names its types and its maker, and nothing else of the list.
    : /(^|[\\/])WayPoint\.Plugins[\\/]Aircraft[\\/][\w-]+\.json$/.test(file) ? text.replace(/\bA\d{2}[0-9A-Z]\b|\bFenix\b/g, '')
    // The limits of a landing go by the type's code: this one is on the list, and passes in quotes in that file only.
    : /(^|[\\/])WayPoint\.Core[\\/]Insights[\\/]Touchdown\.cs$/.test(file) ? text.replaceAll('"A320"', '')
    : /(^|[\\/])known-apps\.json$/.test(file) ? text.replaceAll('Fenix', '') : text;
}

test('no file of the program holds the example data of the design', () => {
  const files = readdirSync(src, { recursive: true, encoding: 'utf8' })
    .filter((file) => !skipped.test(file) && /\.(cs|tsx?|css|html|json|md|csproj)$/.test(file) && !/package-lock\.json$/.test(file));
  assert.ok(files.length > 40, 'the scan reaches the sources');
  const found = files.flatMap((file) => {
    const text = readFileSync(`${src}/${file}`, 'utf8');
    const match = checked(file, text).match(banned);
    return match ? [`${file}: ${match[0]}`] : [];
  });
  assert.deepEqual(found, []);
});

test('the table of the landing limits may hold the one code it needs, and no other', () => {
  const at = 'WayPoint.Core/Insights/Touchdown.cs';
  assert.equal(checked(at, '["A319", "A320", "A321", "A333"]'), '["A319", , "A321", "A333"]');
  assert.equal(checked(at, 'an A320'), 'an A320');
  assert.equal(checked('WayPoint.Core/Insights/Other.cs', '"A320"'), '"A320"');
});

test('the SimBrief, Any2GSX and VATSIM fixtures are invented', () => {
  // The example flights are fixtures too; the snapshots are not, their numbers trip the list.
  for (const file of readdirSync(new URL('../../../tests/fixtures/', import.meta.url)).filter((f) => /^example-flight.*\.jsonl$/.test(f)))
    assert.equal(readFileSync(new URL(`../../../tests/fixtures/${file}`, import.meta.url), 'utf8').match(banned)?.[0], undefined, file);
  const walk = (at: URL): string[] => readdirSync(at, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? walk(new URL(`${e.name}/`, at)).map((f) => `${e.name}/${f}`) : [e.name]);
  const packages = new URL('../../../tests/fixtures/packages/', import.meta.url);
  const packageFiles = walk(packages);
  assert.ok(packageFiles.length > 3, 'packages');
  for (const file of packageFiles) assert.equal(readFileSync(new URL(file, packages), 'utf8').match(banned)?.[0], undefined, file);
  // The real-world fixtures: invented flights in folders of their own, one more level down.
  for (const folder of ['fr24', 'adsblol']) {
    const files = walk(new URL(`../../../tests/fixtures/${folder}/`, import.meta.url));
    assert.ok(files.length > 3, folder);
    for (const file of files) assert.equal(readFileSync(new URL(`../../../tests/fixtures/${folder}/${file}`, import.meta.url), 'utf8').match(banned)?.[0], undefined, `${folder}/${file}`);
  }
  for (const folder of ['simbrief', 'any2gsx', 'vatsim', 'pegasus', 'closing', 'simbrief-page', 'vamsys-page', 'vatsim-page', 'starting', 'logbook', 'insights', 'insights-pages', 'insights-sets', 'airline']) {
    const at = new URL(`../../../tests/fixtures/${folder}/`, import.meta.url);
    const files = readdirSync(at);
    assert.ok(files.length > 0, folder);
    for (const file of files) assert.equal(readFileSync(new URL(file, at), 'utf8').match(banned)?.[0], undefined, file);
  }
});

test('the page keeps nothing in the browser, but what wire/keep.ts may', () => {
  const here = fileURLToPath(new URL('./', import.meta.url));
  const files = readdirSync(here, { recursive: true, encoding: 'utf8' }).filter((file) => /\.tsx?$/.test(file) && !/(^|[\\/])testing[\\/]|\.test\.ts$/.test(file));
  assert.ok(files.length > 30, 'the scan reaches the page');
  const found = files.filter((file) => /localStorage|sessionStorage|indexedDB|document\.cookie/.test(readFileSync(`${here}/${file}`, 'utf8')));
  // The new pages keep four choices of the window there, through one file that can write no other key (wire/keep.test.ts).
  assert.deepEqual(found.map((f) => f.replaceAll('\\', '/')), ['wire/keep.ts']);
});

test('no tool cache lies in the page\'s source', () => {
  assert.equal(existsSync(new URL('./node_modules', import.meta.url)), false);
});
