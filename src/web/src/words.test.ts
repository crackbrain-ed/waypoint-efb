import assert from 'node:assert/strict';
import { test } from 'node:test';
import { inventory } from '../../../tools/words/inventory.mjs';
import { keptFaults, listed, neverIn, overLimits, sentencesOf } from './testing/banned.ts';
import { saidIn, TECHNICAL_TEXT, type Files } from './testing/copy.ts';
import { file, pageFiles, under } from './testing/wire.ts';
import { kindsOf } from './ui/gallery/kinds.ts';

/** "Can't tell" in every spelling a source may have. What is not known is said so, or its reason and what to do. */
const UNTOLD = /\bcan(?: ?not|\\?['’]t|&apos;t|\\u2019t|\\u0027t) tell\b/i;
/** The lines that say it. A comment is no text, and a line kept by an earlier version is put into the words of today. */
const saysIt = (path: string, source: string) => source.split('\n').filter((line) => UNTOLD.test(/^\s*(\/\/|\/?\*)/.test(line) ? '' : line.replace(/\/\*.*?\*\/|(?<=[\s;,{}])\/\/ .*/g, '').replace("replace(/can't tell/g,", ''))).map((line) => `${path}: ${line.trim()}`);

test("the search finds can't tell in every spelling, and no comment", () => {
  for (const line of ["a = \"Can't tell\";", 'a = "It can’t tell if it runs.";', "a = 'wayPoint can\\'t tell';", '<p>Can&apos;t tell.</p>', '"why": "It can\\u0027t tell."', "a = 'Cannot tell';", "a = 'It can not tell.';"]) assert.equal(saysIt('x.ts', line).length, 1, line);
  for (const line of ["// It can't tell.", " * It can't tell.", "a = 1; // It can't tell.", "a = 'Not known';", "a.replace(/can't tell/g, 'not known')"]) assert.deepEqual(saysIt('x.ts', line), [], line);
});

test("no text of the page, the tablet, the gallery or a scene says can't tell", () => {
  const files = [...pageFiles(''), ...under('src/web/src/testing/', /Views\.ts$/).map((path): [string, string] => [path, file(path)]), ...[...under('tablet/', /\.(js|html)$/).filter((path) => !/\/vendor\//.test(path)),
    ...under('design-system/line/copy/', /\.json$/), ...under('design-system/line/scenes/', /\.json$/), ...under('tests/fixtures/snapshots/', /\.json$/)].map((path): [string, string] => [path, file(path)])];
  for (const folder of ['ui/gallery/', 'src/web/src/testing/', 'tablet/', 'design-system/line/copy/', 'design-system/line/scenes/', 'tests/fixtures/snapshots/']) assert.ok(files.some(([path]) => path.startsWith(folder)), folder);
  assert.deepEqual(files.flatMap(([path, source]) => saysIt(path, source)), []);
});

/** "stage/insights/you.ts" to stage.insights, "tips.ts" to app.tips. */
const partOf = (path: string) => { const at = path.replace(/\.\w+$/, '').split('/'); return at.length > 1 ? `${at[0]}.${at[1]}` : `app.${at[0]}`; };
const hitsIn = (files: Files): [part: string, hit: string][] => files.flatMap(([path, source]) => saidIn(path, source).flatMap(({ text, button }) => [
  ...sentencesOf(text).flatMap((one) => neverIn(one).map((phrase) => `"${phrase}": ${one}`)), ...(TECHNICAL_TEXT.test(text) ? [] : overLimits(text, button && 'button')),
]).map((hit): [string, string] => [partOf(path), `${path}: ${hit}`]));

test('no text has a phrase of "Never" or goes over a limit, but those on the lists, and none stays there once it is mended', () => {
  // What a map of the values and presses says of them is for the builder, and the gallery draws examples.
  const files: Files = [...pageFiles('').filter(([path]) => /\.tsx?$/.test(path) && !/^(wire\/(values|presses)|ui\/gallery)\//.test(path)),
    ...under('tablet/', /\.js$/).filter((path) => !/\/(vendor|source)\//.test(path)).map((path): [string, string] => [path.replace(/js$/, 'ts'), file(path)])];
  assert.ok(files.length > 500);
  assert.deepEqual(keptFaults(hitsIn(files), (part) => !/^(scene|good)\./.test(part)), []);
});

test('the search finds each phrase and each limit, and leaves an honest text', () => {
  const found = (source: string) => hitsIn([['stage/x.ts', source]]).map(([part, hit]) => `${part} ${hit}`);
  assert.deepEqual(found("const a = { countdown: 1, text: \"Your flights can't be read.\", note: 'Not read.', second: `No data for ${b}.` }; // can't be read"),
    ["stage.x stage/x.ts: \"can't be read\": Your flights can't be read.", 'stage.x stage/x.ts: "no data": No data for {}.']);
  for (const text of ["It couldn't be read.", 'It cannot be read.', 'It can not be read.', 'Wind, est. 12 kt', 'Expected: rain', 'Click it.']) assert.equal(found(`const a = { text: ${JSON.stringify(text)} };`).length, 1, text);
  assert.equal(found("const a = { text: 'Press Read again.' };").length, 1);
  for (const text of ['Your flights were read again.', 'Press Start Flight.', 'Flightradar24 API token', 'The departure airport', 'The toolbar', 'Your fastest descent.']) assert.deepEqual(found(`const a = { text: ${JSON.stringify(text)} };`), [], text);
  assert.equal(found('const a = { text: "See https://example.test, or click it." };').length, 1, 'an address hides no phrase');
  const words = (n: number) => Array(n).fill('ab').join(' ');
  assert.equal(found(`const a = { text: 'Now ${words(13)}. ${words(14)}.' };`).length, 0);
  assert.deepEqual(found(`const a = { text: '${words(15)}.' };`), [`stage.x stage/x.ts: over 14 words: ${words(15)}.`]);
  assert.deepEqual(found("const a = { text: 'Reading…' }, b = { text: 'Reading...' };").length, 2);
  // A row has a label too, and it is no button.
  for (const source of ["const a = { press: 'x', label: 'Open it now for me' };", "press('dis.stop', 'Open it now for me');", 'const A = () => <Button press="x">Open it now for me</Button>;'])
    assert.deepEqual(hitsIn([['stage/x.tsx', source]]).map(([, hit]) => hit), ['stage/x.tsx: button over 4 words: Open it now for me'], source);
  assert.deepEqual(hitsIn([['stage/x.ts', "const a = { press: 'x', label: 'Reconfigure notifications.' };"]]).map(([, hit]) => hit.slice(12)), ['button with a full stop: Reconfigure notifications.', 'button over 24 characters: Reconfigure notifications.']);
  assert.deepEqual(overLimits('Sent. Filed. Check again: here.', 'pressed'), ['pressed over 2 sentences: Sent. Filed. Check again: here.']);
  assert.deepEqual(found("const a = { key: 'x', press: 'x', label: 'Open it now for me' };"), []);
});

test('a list is held exactly: a new hit fails, a mended one has to leave, one entry a line', () => {
  const faults = (now: string[], text?: string) => keptFaults(now.map((hit): [string, string] => ['stage.x', hit]), () => true, new Map(text === undefined ? [] : [['stage.x', text]]));
  assert.deepEqual(faults(['a', 'b'], listed(['a', 'b'])), []);
  assert.deepEqual(faults(['a', 'b'], listed(['a'])), ['kept/stage.x.json: new, b']);
  assert.deepEqual(faults(['a']), ['kept/stage.x.json: new, a']);
  assert.deepEqual(faults(['a'], listed(['a', 'b'])), ['kept/stage.x.json: mended, take it out: b']);
  assert.deepEqual(faults(['a', 'b'], '["a", "b"]'), ['kept/stage.x.json: one entry on a line, sorted']);
  assert.deepEqual(faults(['a', 'a'], listed(['a'])), ['kept/stage.x.json: new, a (2)']);
  assert.deepEqual(faults([], '[]'), ['kept/stage.x.json: empty, delete it']);
});

/** The texts the guide calls good, by their kind. */
const goodTexts = (guide: string): [kind: string, text: string][] =>
  kindsOf(guide).flatMap(({ id, good }) => good.map((text, i): [string, string] => [id === 'notification' ? `notification ${i % 2 ? 'body' : 'title'}` : id, text]));
/** What may be filled in: no stop, colon or comma but those inside a figure. */
const HOLE = '(?:[^.,:?]|(?<=\\d)[.,:](?=\\d))+';
/** Those that no source says. A source may have a name or a figure filled in, or say it sentence by sentence; at least a third of the text is its own. */
function unsaid(good: [string, string][], sources: string[]): [part: string, hit: string][] {
  const said = [...new Set(sources.flatMap((text) => [text, ...sentencesOf(text)]))].map((text) => ({ own: text.replace(/\{\w*\}/g, '').length,
    is: new RegExp(`^${text.replace(/\.$/, '').split(/\{\w*\}/).map((part) => part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join(HOLE)}\\.?$`) }));
  const has = (text: string) => said.some(({ own, is }) => own * 3 >= text.length && is.test(text));
  return good.filter(([, text]) => !has(text) && !sentencesOf(text).every(has)).map(([kind, text]) => [`good.${kind.replace(' ', '-')}`, text]);
}

test('a text the guide calls good is one a source says, but those on the lists', () => {
  const good = goodTexts(file('design-system/line/wording.md'));
  assert.ok(new Set(good.map(([kind]) => kind)).size >= 15, `${good.length}`);
  assert.deepEqual(good.flatMap(([kind, text]) => [...neverIn(text), ...overLimits(text, kind)]), []);
  assert.deepEqual(keptFaults(unsaid(good, inventory().map((one: { text: string }) => one.text)), (part) => part.startsWith('good.')), []);
  assert.deepEqual(unsaid([['fault', "vPilot didn't start. Start it yourself."], ['button', 'Open Pegasus']], ["{} didn't start.", 'Start it yourself', 'Open {}', '{}']), []);
  assert.deepEqual(unsaid([['fault', "vPilot didn't start. Start it yourself."]], ["{} didn't start.", '{} it {}', '{}']), [['good.fault', "vPilot didn't start. Start it yourself."]]);
  assert.deepEqual(unsaid([['success', 'Back on VATSIM, plan lost.'], ['success', 'Read 10:00Z.']], ['Back on {network}.', 'Read {}.']), [['good.success', 'Back on VATSIM, plan lost.']]);
});
