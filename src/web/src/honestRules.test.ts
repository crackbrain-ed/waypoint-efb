// The rules about cautions, failed states and honest values (design-system/line/honest-rules.json): each is there, and has a test that is
// there and runs. Whoever takes one of these tests away gives the rule another one first.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

type Rule = { id: string; rule: string; by: { file: string; test: string }[] };
const { rules } = JSON.parse(readFileSync(new URL('../../../design-system/line/honest-rules.json', import.meta.url), 'utf8')) as { rules: Rule[] };
const web = new URL('../', import.meta.url);
const source = (file: string) => (existsSync(new URL(file, web)) ? readFileSync(new URL(file, web), 'utf8') : '');
/** The names of the tests of a file that run: one that is skipped or stands in a comment is none. */
const names = (text: string) => [...text.matchAll(/^\s*(?:await )?test\((['"`])((?:\\.|(?!\1).)*)\1(?!, \{[^}]*(?:skip|todo))/gm)].map((m) => m[2].replace(/\\(['"`])/g, '$1'));
const COUNT = 22;

const faults = (list: Rule[], read = source): string[] => [
  ...Array.from({ length: COUNT }, (_, i) => `HV${i + 1}`).filter((id) => list.filter((r) => r.id === id && r.rule).length !== 1).map((id) => `${id} is not there once`),
  ...list.filter((r) => !r.by.length).map((r) => `${r.id} has no test`),
  ...list.flatMap((r) => r.by.filter((b) => !names(read(b.file)).includes(b.test)).map((b) => `${r.id}: ${b.file} has no test "${b.test}"`)),
];

test('risk 1: every rule about cautions, failed states and honest values is there and has its tests', () => {
  assert.deepEqual(faults(rules), []);
});

test('risk 1: a rule that is gone, one without a test, and a test that is gone, renamed or skipped are found', () => {
  const [first, ...others] = rules, { file, test: name } = first.by[0];
  assert.deepEqual(faults(others), ['HV1 is not there once']);
  assert.deepEqual(faults([{ ...first, by: [] }, ...others]), ['HV1 has no test']);
  const quoted = [`'${name}'`, `"${name}"`].find((q) => source(file).includes(`test(${q}`))!;
  const planted = (now: string) => faults([first], (f) => (f === file ? source(f).replace(`test(${quoted}`, () => now) : source(f))).filter((f) => f.startsWith('HV1:'));
  assert.deepEqual(planted(`test(${quoted}`), []);
  for (const now of [`test('another name'`, `test.skip(${quoted}`, `// test(${quoted}`, `test(${quoted}, { skip: true }`]) assert.equal(planted(now).length, 1, now);
  assert.ok(faults([{ ...first, by: [{ file: 'src/gone.test.ts', test: name }] }, ...others])[0].includes('src/gone.test.ts'));
});
