import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const tokens = read('../../../design-system/tokens.css');
const components = read('../../../design-system/components.css');
const round16 = components.slice(components.indexOf('Round 16 · Starting and the pass'));

/** A token's value in ms, following var() one name at a time. */
function ms(name: string): number {
  const match = tokens.match(new RegExp(`${name}:\\s*([^;]+);`));
  assert.ok(match, `${name} is declared`);
  const value = match[1].trim();
  const alias = value.match(/^var\((--[\w-]+)\)$/);
  return alias ? ms(alias[1]) : Number.parseInt(value, 10);
}

const loops = ['--motion-breathe', '--motion-arc-turn', '--motion-shimmer'];
const oneShots = ['--motion-tick-draw', '--motion-line-fill', '--motion-shake', '--motion-print', '--motion-tear', '--motion-flip'];

test('round 16 keyframes exist and every loop is at least 1200 ms', () => {
  for (const name of ['wp-breathe', 'wp-draw', 'wp-fill-x', 'wp-shake', 'wp-print', 'wp-shimmer']) assert.match(round16, new RegExp(`@keyframes ${name}\\b`));
  for (const name of loops) assert.ok(ms(name) >= 1200, `${name} is ${ms(name)} ms`);
});

test('every one-shot motion is 150 to 400 ms', () => {
  for (const name of oneShots) assert.ok(ms(name) >= 150 && ms(name) <= 400, `${name} is ${ms(name)} ms`);
});

test('the reduced block zeroes every round 16 token, for the system setting and the app switch', () => {
  const media = tokens.slice(tokens.indexOf('@media (prefers-reduced-motion: reduce)'));
  const app = tokens.slice(tokens.indexOf(':root[data-motion="reduced"]'));
  for (const name of [...loops, ...oneShots]) {
    for (const block of [media.slice(0, media.indexOf('\n  }\n') + 1), app.slice(0, app.indexOf('\n  }\n') + 1)]) {
      assert.match(block, new RegExp(`${name}: var\\(--p-duration-0\\)`), `${name} is zero when reduced`);
    }
  }
});

test('the ring of the reading sign turns only without less motion, for the system setting and the app switch', () => {
  const rules = [...round16.matchAll(/([^{}]*\.wp-reading__ring[^{}]*)\{([^}]*)\}/g)];
  const turns = rules.filter(([, , body]) => /animation: wp-turn/.test(body));
  assert.equal(turns.length, 1);
  const guard = round16.indexOf('@media (prefers-reduced-motion: no-preference)');
  const reduce = round16.indexOf('@media (prefers-reduced-motion: reduce)');
  assert.ok(turns[0].index > guard && turns[0].index < reduce);
  const still = rules.filter(([, , body]) => /animation: none/.test(body));
  assert.ok(still.some((r) => r.index > reduce && !r[1].includes('&')), 'the system setting');
  assert.ok(still.some((r) => r.index > round16.indexOf(':root[data-motion="reduced"]', reduce) && r[1].includes('& .wp-reading__ring')), 'the app switch');
});

test('V9 risk 2: a digit flips once and only without less motion, for the system setting and the app switch', () => {
  const flight = read('../../../design-system/flight.css').replace(/\/\*[\s\S]*?\*\//g, '');
  const moving = [...flight.matchAll(/([^{}]*\.ol-flip__(?:was|now)[^{}]*)\{([^}]*)\}/g)].filter(([, , body]) => /animation|transition/.test(body));
  assert.equal(moving.length, 2);
  for (const rule of moving) {
    assert.match(rule[1], /:root:not\(\[data-motion="reduced"\]\)/, 'the app switch');
    const before = flight.slice(0, rule.index);
    const block = before.slice(before.lastIndexOf('@media'));
    assert.match(block, /^@media \(prefers-reduced-motion: no-preference\) \{/, 'the system setting');
    assert.ok(block.split('{').length > block.split('}').length, 'inside that block');
    assert.match(rule[2], /var\(--motion-flip\)/);
    assert.doesNotMatch(rule[2], /infinite|alternate/);
  }
  assert.match(flight, /\.ol-flip__was \{ display: none; \}/, 'with less motion the digit before is not there');
  // Short of room the count wraps under its clipped edge from the end: the tag, then the plan's part, never a digit.
  assert.match(flight, /\.ol-count \{[^}]*flex-wrap: wrap/);
  assert.match(flight, /\.ol-flip \{ flex: none;/);
});

test('no round 16 animation runs outside a no-preference guard', () => {
  const guard = round16.indexOf('@media (prefers-reduced-motion: no-preference)');
  assert.ok(guard > 0);
  const before = round16.slice(0, guard).replace(/@keyframes[^\n]*\n/g, '');
  assert.doesNotMatch(before, /animation:\s*wp-/);
  const reduced = round16.slice(round16.indexOf('@media (prefers-reduced-motion: reduce)'));
  assert.match(reduced, /animation: none/);
  assert.match(reduced, /:root\[data-motion="reduced"\]/);
});
