import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { inventory } from '../../../tools/words/inventory.mjs';
import { keptFaults, listed, neverIn, overLimits, sentencesOf } from './testing/banned.ts';
import { saidIn, TECHNICAL_TEXT, type Files } from './testing/copy.ts';
import { file, pageFiles, under } from './testing/wire.ts';

/** "Can't tell" alone, or after a colon at the end: what is missing and why is not said. In all three spellings. */
const bare = (text: string) => /^\s*can('|’|&apos;)t (tell|be told)\.?\s*$|: can('|’|&apos;)t tell\.?\s*$/i.test(text);

test('the search finds the words alone, in every spelling, and leaves a sentence that says what and why', () => {
  for (const text of ["Can't tell", 'can’t tell', 'Can&apos;t tell.', "Address: can't tell", "Online at XEXA: can't tell."]) assert.ok(bare(text), text);
  for (const text of ["Can't tell: wayPoint isn't answering.", "Can't tell if vPilot runs", 'Not known']) assert.ok(!bare(text), text);
});

test("no source of the page holds can't tell alone between quotes or tags", () => {
  const files = readdirSync(new URL('./', import.meta.url)).filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts')).map((f) => './' + f);
  assert.ok(files.length > 80);
  const found = files.flatMap((file) => readFileSync(new URL(file, import.meta.url), 'utf8').split('\n')
    .filter((line) => !/^\s*(\/\/|\/?\*)/.test(line))
    // A stored sentence of before 1.0.8 is put in new words there.
    .filter((line) => !line.includes('replaceAll("can\'t tell"'))
    .filter((line) => /(["'`>}]|: )can('|\\'|’|&apos;)t (tell|be told)\.?(["'`<]|\$\{|$)/i.test(line)).map((line) => `${file}: ${line.trim()}`));
  assert.deepEqual(found, []);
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
  for (const text of ["It couldn't be read.", 'It cannot be read.', 'Wind, est. 12 kt', 'Expected: rain', 'Click it.']) assert.equal(found(`const a = { text: ${JSON.stringify(text)} };`).length, 1, text);
  for (const text of ['Press Start Flight.', 'Flightradar24 API token', 'The departure airport', 'The toolbar', 'Your fastest descent.']) assert.deepEqual(found(`const a = { text: ${JSON.stringify(text)} };`), [], text);
  assert.equal(found('const a = { text: "See https://example.test, or click it." };').length, 1, 'an address hides no phrase');
  const words = (n: number) => Array(n).fill('ab').join(' ');
  assert.equal(found(`const a = { text: 'Now ${words(13)}. ${words(14)}.' };`).length, 0);
  assert.deepEqual(found(`const a = { text: '${words(15)}.' };`), [`stage.x stage/x.ts: over 14 words: ${words(15)}.`]);
  assert.deepEqual(found("const a = { text: 'Reading…' }, b = { text: 'Reading...' };").length, 2);
  // A row has a label too, and it is no button.
  for (const source of ["const a = { press: 'x', label: 'Open it now for me' };", "press('dis.stop', 'Open it now for me');", 'const A = () => <Button press="x">Open it now for me</Button>;'])
    assert.deepEqual(hitsIn([['stage/x.tsx', source]]).map(([, hit]) => hit), ['stage/x.tsx: button over 4 words: Open it now for me'], source);
  assert.deepEqual(hitsIn([['stage/x.ts', "const a = { press: 'x', label: 'Reconfigure notifications.' };"]]).map(([, hit]) => hit.slice(12)), ['button with a full stop: Reconfigure notifications.', 'button over 24 characters: Reconfigure notifications.']);
  assert.deepEqual(overLimits('Sent. Filed. Read again: here.', 'pressed'), ['pressed over 2 sentences: Sent. Filed. Read again: here.']);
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
const goodTexts = (guide: string): [kind: string, text: string][] => guide.split('## 3.')[1].split('\n## ')[0].split(/\n(?=- \*\*)/).flatMap((block) => {
  const kind = /^- \*\*[^`]*`(\w+)`/.exec(block)?.[1], good = /- Good:(.*?)(\*\*Not:\*\*|$)/m.exec(block)?.[1] ?? '';
  return kind ? [...good.matchAll(/"([^"]+)"/g)].map((m, i): [string, string] => [kind === 'notification' ? `notification ${i % 2 ? 'body' : 'title'}` : kind, m[1]]) : [];
});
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
