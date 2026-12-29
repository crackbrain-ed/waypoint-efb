import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { NEVER } from './testing/banned.ts';
import { saidIn, type Files } from './testing/copy.ts';
import { pageFiles } from './testing/wire.ts';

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

/** What still has such a phrase, by its file. The list may only get shorter: one that is mended is taken out. */
const KEPT = [
  'stage/asks.ts: Stop the countdown', 'stage/flows.ts: Each after a countdown you can stop', 'stage/history.ts: Unclear is not matched', 'stage/setNotify.ts: Countdown starting', 'stage/step.ts: Stop the countdown', 'tips.ts: Countdown starting',
];
const neverIn = (files: Files): string[] => files.flatMap(([path, source]) => saidIn(path, source).flatMap(({ text }) => text.split(/(?<=[.:])\s/)).filter((one) => NEVER.some((x) => x.test(one))).map((one) => `${path}: ${one.replace(/\.$/, '')}`));

test('no page says a phrase that another one stands for, but those on the list, and none stays on it once it is mended', () => {
  // What a map of the values and presses says of them is for the builder, and the gallery draws examples.
  const files = pageFiles('').filter(([path]) => /\.tsx?$/.test(path) && !/^(wire\/(values|presses)|ui\/gallery)\//.test(path));
  assert.ok(files.length > 500);
  assert.deepEqual(neverIn(files).sort(), KEPT);
  const planted = "const a = { countdown: 1, text: \"Your flights can't be read.\", note: 'Not read.', second: `No data for ${b}.` }; // can't be read";
  assert.deepEqual(neverIn([['stage/x.ts', planted]]), ["stage/x.ts: Your flights can't be read", 'stage/x.ts: No data for {}']);
});
