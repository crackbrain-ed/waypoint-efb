// The words of a read: their sentences are in one file.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { readingWords } from './reading.ts';

/** The first sentence of a read in code; not a component, a call or a property by that name. */
const sentence = (code: string) => code.match(/(?<![<.\w])(Reading|Checking|Looking)\b(?!\()[^\n]{0,40}/)?.[0];

test('every sentence of a read stands in reading.ts', () => {
  for (const words of ["'Reading your flights'", '<p>wayPoint pressed Submit. Reading where you are</p>', '<p>Now Reading your flights</p>', "'Still Checking'"]) assert.ok(sentence(words), words);
  for (const code of ['<Reading id="plan" />', 'const x = Reading(props)', 'words.Reading']) assert.equal(sentence(code), undefined, code);
  // The programs on this PC, not a read: the row of Dispatch's start order (dispatchRun.test.ts).
  const others = ["'Checking what is running'"];
  const files = readdirSync(new URL('./', import.meta.url)).filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts')).filter((f) => f !== 'reading.ts');
  assert.ok(files.length > 80);
  for (const file of files) {
    let code = readFileSync(new URL(`./${file}`, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\/|(^|\s)\/\/.*$/gm, '').replace(/^import .*$/gm, '');
    for (const words of others) code = code.replaceAll(words, '');
    assert.equal(sentence(code), undefined, file);
  }
  for (const id of ['flights', 'events', 'history', 'plan'] as const) assert.match(readingWords(id), /^[^.]*…$/);
});
