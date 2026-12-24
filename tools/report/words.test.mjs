// How the list of words is made, on small invented samples.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readFileSync } from 'node:fs';
import { FILES, list, literals, parted, sources, words } from './words.mjs';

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
test('the lists in the program are the ones made of its sentences today', () => {
  const kept = (path) => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8').trim().split(/\r?\n/);
  const today = parted(list(sources()));
  for (const part of ['core', 'plugins']) assert.deepEqual(kept(FILES[part]), today[part], 'run node tools/report/words.mjs and read what is new');
});

test('a word that can be a person\'s name is not made to pass, though a sentence has it', () => {
  assert.deepEqual(list(['a("Fear of August, the fear, august");']), ['of', 'the']);
});

test('the names of products go to the plugins, in any case, and no word is lost or in both', () => {
  assert.deepEqual(parted(['GSX', "SimBrief's", 'flight', 'gsx', 'the']), { core: ['flight', 'the'], plugins: ['GSX', "SimBrief's", 'gsx'] });
});
