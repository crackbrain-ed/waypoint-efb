// How the list of words is made, on small invented samples.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readFileSync } from 'node:fs';
import { list, literals, sources, words } from './words.mjs';

const HOLE = '\uFFFC';

test('the literals of a source are found, and nothing of its comments and characters', () => {
  assert.deepEqual(literals(`
    // "not this"
    /* "nor this" */ var quote = '"'; var back = '\\''; var slash = '\\\\';
    log("The plan can't be read.");
    var path = @"C:\\Example ""quoted"" name";
    var line = "a \\"quoted\\" word\\nand \\u0041nother";
  `), ["The plan can't be read.", 'C:\\Example "quoted" name', 'a "quoted" word and Another']);
});

test('a value in a sentence is a hole, and the literals inside it count too', () => {
  assert.deepEqual(literals('log($"Reading {Name(x, new { a = 1 })} failed: {(ok ? "done" : $"not {why}")}s {{here}}");'),
    ['done', `not ${HOLE}`, `Reading ${HOLE} failed: ${HOLE}s {here}`]);
  assert.deepEqual(literals('a($@"one {two:HH:mm}"); b(@$"three"); c("after");'), [`one ${HOLE}`, 'three', 'after']);
});

test('raw literals hold scripts: they are passed over, whatever quotes they hold', () => {
  assert.deepEqual(literals('var js = """ function () { return "London"; } """; var more = $$"""{ "{{x("inside")}}" }"""; a("after");'), ['inside', 'after']);
});

test('a word is letters and apostrophes, lower-case or Capitalised, 2 to 20 long, or a product, or "a"', () => {
  assert.deepEqual(words(`The plan can't (be) "read": it's a camelCase EGLL B738 https://example.com/path x`), ['The', 'plan', "can't", 'be', 'read', "it's", 'a']);
  assert.deepEqual(words("wayPoint's window, vPilot, MSFS and GSX."), ["wayPoint's", 'window', 'vPilot', 'MSFS', 'and', 'GSX']);
  assert.deepEqual(words(`${'a'.repeat(21)} ${HOLE}s text${HOLE} ok x B`), ['ok']);
});

test('the list is sorted, holds a word once, and not what was dropped', () => {
  assert.deepEqual(list(['a("The London flight"); b("the Flight, Windows MSFS");'], ['london']), ['MSFS', 'Windows', 'flight', 'the']);
  assert.deepEqual(list(['a("A line"); b("not a line");']), ['a', 'line', 'not']);
});

/** A word that is missing only becomes "…", so this asks for the script and a reading of what is new. */
test('the list in the program is the one made of its sentences today', () => {
  const kept = readFileSync(new URL('../../src/WayPoint.Core/Report/report-words.txt', import.meta.url), 'utf8').trim().split(/\r?\n/);
  assert.deepEqual(kept, list(sources()), 'run node tools/report/words.mjs and read what is new');
});
