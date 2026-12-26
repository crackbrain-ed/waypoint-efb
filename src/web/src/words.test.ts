import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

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
