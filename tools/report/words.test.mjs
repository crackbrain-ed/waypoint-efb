// How the list of words is made, on small invented samples.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { list, literals, words } from './words.mjs';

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

test('a word is letters and apostrophes, lower-case or Capitalised, 2 to 20 long, or a product', () => {
  assert.deepEqual(words(`The plan can't (be) "read": it's a camelCase EGLL B738 https://example.com/path x`), ['The', 'plan', "can't", 'be', 'read', "it's"]);
  assert.deepEqual(words("wayPoint's window, vPilot, MSFS and GSX."), ["wayPoint's", 'window', 'vPilot', 'MSFS', 'and', 'GSX']);
  assert.deepEqual(words(`${'a'.repeat(21)} ${HOLE}s text${HOLE} ok`), ['ok']);
});

test('the list is sorted, holds a word once, and not what was dropped', () => {
  assert.deepEqual(list(['a("The London flight"); b("the Flight, Windows MSFS");'], ['london']), ['MSFS', 'Windows', 'flight', 'the']);
});
