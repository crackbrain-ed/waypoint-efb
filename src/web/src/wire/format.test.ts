// The words of dates and numbers: one file makes them, and those beside it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { under, file, withoutComments } from '../testing/wire.ts';
import { formatNumber, weightText } from './format.ts';

test('the page turns dates and numbers into words in wire/format.ts and the files beside it only', () => {
  const files = under('src/web/src/', /\.tsx?$/).filter((f) => !/\.test\.|\/testing\//.test(f)).map((f) => [f.slice('src/web/src/'.length), file(f)] as const);
  assert.ok(files.length > 300 && files.some(([path]) => path === 'viewModel.ts'), `${files.length} files`);
  const others = files.filter(([path]) => !/^wire\/(format(\.\w+)?|zone)\.ts$/.test(path));
  const speaks = (text: string) => /\bIntl\.|\.toLocale\w*\(/.test(withoutComments(text));
  assert.deepEqual(others.filter(([, text]) => speaks(text)).map(([path]) => path), []);
  assert.ok(speaks('x.toLocaleString("en")') && speaks('new Intl.DateTimeFormat()'));
});

test('a weight of a plan made in pounds comes back as the plan had it, and one in kilograms is not touched', () => {
  assert.deepEqual([weightText(5597.3298458, true), weightText(5597.3298458, false), weightText(453.59237, true), weightText(1000, undefined)], ['12,340 lb', '5,597 kg', '1,000 lb', '1,000 kg']);
  for (let n = 0; n <= 1_500_000; n += n < 30_000 ? 1 : 997) {
    assert.equal(weightText(n * 0.45359237, true), `${formatNumber(n)} lb`);
    assert.equal(weightText(n, false), `${formatNumber(n)} kg`);
  }
});

test('one place of the page turns a weight into words', () => {
  const speaks = /0\.4535|2\.2046|\} (kg|lb)\b|'(kg|lb)'/, files = under('src/web/src/', /\.tsx?$/).filter((f) => !/\.test\.|\/testing\/|\/gallery\//.test(f));
  // The insights add up many flights, so they stay in kilograms.
  assert.deepEqual(files.filter((f) => speaks.test(withoutComments(file(f)))).map((f) => f.slice('src/web/src/'.length)).sort(), ['stage/insights/aircraft.ts', 'stage/insights/answers/fuel.ts', 'wire/format.ts']);
});
