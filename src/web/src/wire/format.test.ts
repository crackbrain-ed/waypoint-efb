// The words of dates and numbers: one file makes them, and those beside it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { under, file, withoutComments } from '../testing/wire.ts';

test('the page turns dates and numbers into words in wire/format.ts and the files beside it only', () => {
  const files = under('src/web/src/', /\.tsx?$/).filter((f) => !/\.test\.|\/testing\//.test(f)).map((f) => [f.slice('src/web/src/'.length), file(f)] as const);
  assert.ok(files.length > 300 && files.some(([path]) => path === 'viewModel.ts'), `${files.length} files`);
  const others = files.filter(([path]) => !/^wire\/(format(\.\w+)?|zone)\.ts$/.test(path));
  const speaks = (text: string) => /\bIntl\.|\.toLocale\w*\(/.test(withoutComments(text));
  assert.deepEqual(others.filter(([, text]) => speaks(text)).map(([path]) => path), []);
  assert.ok(speaks('x.toLocaleString("en")') && speaks('new Intl.DateTimeFormat()'));
});
