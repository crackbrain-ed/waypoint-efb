// The city drawn for an airport (plan 1.0.12, V2): one fixed table, the airfield for everything else, in all four places.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';
import { AIRFIELD, SKYLINES, skylineOf } from './skyline.ts';

/** The ids skylines.js puts on window.wpSkylines, read the way the page loads it. */
function drawn(): string[] {
  const window: { wpSkylines?: string[] } = {};
  const document = { body: null, querySelector: () => null, addEventListener: () => {} };
  runInNewContext(readFileSync(new URL('../../../../../design-system/skylines.js', import.meta.url), 'utf8'), { window, document });
  return window.wpSkylines ?? [];
}

test('every airport of the table draws its city, and every symbol of the table is drawn by skylines.js', () => {
  const ids = drawn();
  assert.ok(ids.includes(AIRFIELD), 'the airfield');
  for (const [code, id] of Object.entries(SKYLINES)) {
    assert.equal(skylineOf(code), id, code);
    assert.ok(ids.includes(id), `${code}: ${id} is drawn`);
    assert.match(code, /^[A-Z]{4}$/, code);
  }
  // The four cities drawn today, each with at least one airport.
  assert.deepEqual([...new Set(Object.values(SKYLINES))].sort(), ['sky-athens', 'sky-cologne', 'sky-frankfurt', 'sky-sofia']);
});

test('risk 1: a code from a plan or typed never builds a name; anything not in the table is the airfield', () => {
  const some = Object.keys(SKYLINES)[0];
  for (const code of [null, undefined, '', 'XEXA', 'XEXB', some.toLowerCase(), ` ${some}`, `${some} `, `${some}"><script>alert(1)</script>`,
    '"><script>alert(1)</script>', 'sky-sofia', '__proto__', 'constructor', 'toString', 'hasOwnProperty', '#sky-sofia']) {
    assert.equal(skylineOf(code), AIRFIELD, String(code));
  }
});
