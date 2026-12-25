// The new pages name no product: no sentence, comment, id, key, route or file name does. The list of the words is the core's own test's
// (ProductWordTests.cs), read as text, so there is one list. The old files keep what they have until they go, and none gets more.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { file, pageFiles, under, withoutComments } from '../testing/wire.ts';

/** The words out of the core's test. Not found there, this fails: a list of its own would drift from the core's. */
function wordsOf(source: string): RegExp {
  const list = /\bWords = new\(\s*"([^"]+)"/.exec(source)?.[1], invented = /\bInventedNames = "([^"]+)"/.exec(source)?.[1];
  assert.ok(list && invented && list.split('|').length > 15, 'the list of the products\' words is in ProductWordTests.cs');
  return new RegExp(`${list}|${invented}`, 'gi');
}
const source = file('tests/WayPoint.Tests/Plugins/ProductWordTests.cs');
const words = wordsOf(source);
const hits = (text: string) => [...text.matchAll(words)].map((m) => ({ word: m[0], at: m.index }));

const SELECT = 'wire/select.ts', LISTED = 'wire/stateWords.json';
/** The owners of the marks and of the data are named there, each line with its reason. */
const LEGAL = 'pages/settings/legal.ts';
/** How many fields of the typed state still have a product's word in their name. It may only get smaller. */
const LONGEST = 9;

type Files = [path: string, text: string][];
const newFiles = (): Files => ['ui/', 'wire/', 'stage/', 'pages/'].flatMap(pageFiles);
/** The text with what is in quotes and in comments blanked, each sign in its place. */
const bare = (text: string) => text.replace(/'(?:[^'\\\n]|\\.)*'|"(?:[^"\\\n]|\\.)*"|`(?:[^`\\]|\\.)*`|\/\*[\s\S]*?\*\/|\/\/.*/g, (said) => ' '.repeat(said.length));
const nameAt = (text: string, at: number) => {
  const from = at - /\w*$/.exec(text.slice(0, at))![0].length;
  return { from, name: /^\w+/.exec(text.slice(from))?.[0] ?? '' };
};

function wrong(files: Files, types = file('src/web/src/state.ts')): string[] {
  const listed = JSON.parse(files.find(([p]) => p === LISTED)![1]) as string[];
  const select = files.find(([p]) => p === SELECT)![1], code = bare(select);
  const read = (name: string) => new RegExp(`\\.${name}\\b`).test(code);
  return [
    ...files.flatMap(([path, text]) => [
      ...hits(path).map(({ word }) => `${path}: ${word} in the name of the file`),
      ...(path === LEGAL || path === LISTED ? [] : hits(text)).flatMap(({ word, at }) => {
        const line = text.slice(0, at).split('\n').length;
        if (path === SELECT) {
          const { from, name } = nameAt(code, at);
          if (code[from - 1] === '.' && listed.includes(name)) return [];
        }
        return [`${path}:${line}: ${word}`];
      }),
    ]),
    ...listed.filter((name) => !new RegExp(`\\b${name}\\??:`).test(withoutComments(types))).map((name) => `${LISTED}: ${name} is no field of state.ts`),
    ...listed.filter((name) => !read(name)).map((name) => `${LISTED}: nobody reads ${name}`),
    ...(listed.length > LONGEST || new Set(listed).size !== listed.length ? [`${LISTED}: ${listed.length} names, ${LONGEST} is the most`] : []),
  ];
}

test('no file of the new pages has a product\'s word, but for the fields select.ts reads', () => {
  const files = newFiles();
  assert.ok(files.length > 20, `${files.length} files`);
  assert.deepEqual(wrong(files), []);
  assert.equal((JSON.parse(files.find(([p]) => p === LISTED)![1]) as string[]).length, LONGEST, 'one less? Then LONGEST gets smaller too');
});

/** The new files with one changed or added. */
const planted = (path: string, text: string | ((now: string) => string)): Files => {
  const files = newFiles(), now = files.find(([p]) => p === path);
  const made = typeof text === 'string' ? text : text(now![1]);
  assert.notEqual(made, now?.[1]);
  return [...files.filter(([p]) => p !== path), [path, made]];
};
const one = 'vPilot', other = 'SimBrief';

test('risk 10: a product\'s name in a new sentence fails, in each of the four folders', () => {
  for (const folder of ['ui', 'wire', 'stage', 'pages']) {
    assert.deepEqual(wrong(planted(`${folder}/planted.ts`, `export const says = "Open ${other} first";\n`)), [`${folder}/planted.ts:1: ${other}`]);
    assert.deepEqual(wrong(planted(`${folder}/planted.tsx`, `// As ${one} does it.\n`)), [`${folder}/planted.tsx:1: ${one}`]);
  }
  assert.deepEqual(wrong(planted(LEGAL, `export const says = "Not affiliated with ${other}.";\n`)), []);
  assert.equal(wrong(planted('pages/legal.ts', `export const says = "Not affiliated with ${other}.";\n`)).length, 1);
});

test('risk 10: without the core\'s list there is no pass', () => {
  assert.throws(() => wordsOf(source.replace('Words = new(', 'Gone = new(')));
  assert.throws(() => wordsOf(source.replace('InventedNames = "', 'Gone = "')));
  assert.throws(() => wordsOf(''));
});

test('risk 12: a planted id, key, route or file name with a product\'s word fails', () => {
  const row = (text: (now: string) => string) => wrong(planted('wire/presses/flight.ts', text));
  assert.equal(row((now) => now.replace("'dis.stop':", `'dis.${one.toLowerCase()}.stop':`)).length, 1);
  assert.equal(row((now) => now.replace('postStopClient(flight, round)', `post(\`/api/flights/\${flight}/${one.toLowerCase()}/stop\`, { round })`)).length, 1);
  assert.equal(row((now) => now.replace('interface Round', `interface ${one}Round`)).length, 1);
  assert.deepEqual(wrong(planted(`wire/presses/${other.toLowerCase()}.ts`, 'export {};\n')), [`wire/presses/${other.toLowerCase()}.ts: ${other.toLowerCase()} in the name of the file`]);
});

test('risk 12: the way for the fields of the state is no wider than that', () => {
  const inSelect = (more: string) => wrong(planted(SELECT, (now) => `${now}\n${more}\n`)).length;
  const listed = JSON.parse(file(`src/web/src/${LISTED}`)) as string[], field = listed[0];
  assert.equal(inSelect(`const planted = '${one}';`), 1, 'a word in quotes');
  assert.equal(inSelect(`const planted = '.${field}';`), 1, 'a listed name in quotes');
  assert.equal(inSelect(`// s.${field}`), 1, 'in a comment');
  assert.equal(inSelect(`export const ${field} = 1;`), 1, 'the name of a reader');
  assert.equal(inSelect(`const planted = { ${field}: 1 };`), 1, 'a key');
  assert.equal(inSelect(`const planted = (s: never) => s.${one}Else;`), 1, 'a field that is not listed');
  assert.equal(inSelect(`const planted = (s: never) => s.${field};`), 0);
  assert.equal(wrong(planted('wire/second.ts', `export const planted = (s: never) => s.${field};\n`)).length, 1, 'a second file');
  const list = (change: (now: string[]) => string[]) => wrong(planted(LISTED, JSON.stringify(change(listed))));
  assert.ok(list((l) => [...l.slice(1), `${one}Nowhere`]).some((w) => w.endsWith('is no field of state.ts')));
  assert.ok(list((l) => [...l.slice(1), 'keptFlights']).some((w) => w.endsWith('nobody reads keptFlights')), 'a field that nobody here reads');
  assert.ok(list((l) => [...l, 'now']).some((w) => w.endsWith(`${LONGEST} is the most`)));
});

/** The old files, and how often each has a product's word outside its comments. One that is not here has none. */
const old: Record<string, number> = {
  'App.tsx': 4, 'answer.ts': 21, 'asks.ts': 1, 'away.ts': 21, 'components/AboutCard.tsx': 10, 'components/AirlinePicker.tsx': 1,
  'components/AppControls.tsx': 16, 'components/BoardingPass.tsx': 2, 'components/CancelDialog.tsx': 2, 'components/DebriefScreen.tsx': 8,
  'components/EventsPanel.tsx': 13, 'components/FirstRun.tsx': 64, 'components/FlightScreen.tsx': 1, 'components/FlowsPage.tsx': 9,
  'components/HeaderMenus.tsx': 1, 'components/HistoryPanel.tsx': 20, 'components/HistoryQuestion.tsx': 2,
  'components/InsightsAirports.tsx': 1, 'components/InsightsYou.tsx': 6, 'components/NotificationsCard.tsx': 3,
  'components/ProfileChart.tsx': 1, 'components/ResetCard.tsx': 4, 'components/StartScreen.tsx': 87, 'components/StartingRun.tsx': 2,
  'components/SwitchRow.tsx': 2, 'components/WallpaperCard.tsx': 2, 'dispatchRun.ts': 3, 'events.ts': 18, 'flyModel.ts': 16, 'insights.ts': 1,
  'jumpseat.ts': 29, 'oldNames.ts': 25, 'onThePc.ts': 1, 'openLeg.ts': 5, 'planScreen.ts': 7, 'pluginNotes.ts': 13, 'reading.ts': 10,
  'setup.ts': 12, 'startFields.ts': 1, 'state.ts': 31, 'ticket.ts': 11, 'tips.ts': 13, 'twin.ts': 8, 'useFly.ts': 33, 'useLiveState.ts': 4,
  'usePlanAsk.ts': 18, 'vatsimId.ts': 3, 'viewModel.ts': 18,
};
const counted = (text: string) => hits(withoutComments(text)).length;
const risen = (files: Files) => files.map(([path, text]) => ({ path, now: counted(text), was: old[path] ?? 0 })).filter(({ now, was }) => now > was)
  .map(({ path, now, was }) => `${path}: ${now}, it had ${was}`);
const oldFiles = (): Files => under('src/web/src/', /\.tsx?$/).map((f) => f.slice('src/web/src/'.length)).filter((f) => !/^(ui|wire|stage|pages|testing)\/|\.test\.ts$/.test(f))
  .map((f) => [f, file(`src/web/src/${f}`)]);

test('no old file gets more of them', () => {
  const files = oldFiles();
  assert.ok(files.length > 80);
  assert.deepEqual(risen(files), []);
  assert.deepEqual(risen([['tips.ts', `${file('src/web/src/tips.ts')}\nexport const more = '${one}';\n`]]).length, 1);
  assert.deepEqual(risen([['newOne.ts', `export const more = '${one}';\n`]]).length, 1);
});
