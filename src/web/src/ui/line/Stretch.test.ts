import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Stretch = await part('line/Stretch');
const words = { x: 10, y: 20, text: 'turbulence', anchor: 'middle' };

test('a warning is a wave with its word; time offline is only the word beside its look', () => {
  const warning = draw(h('svg', null, h(Stretch, { kind: 'turbulence', path: 'M0 0L1 1', words })));
  assert.equal(warning.find('g').getAttribute('data-kind'), 'turbulence');
  assert.equal(warning.find('text').textContent, 'turbulence');
  assert.ok(warning.find('path'));
  assert.equal(draw(h('svg', null, h(Stretch, { kind: 'offline', words: { ...words, text: 'offline' } }))).place.querySelector('path'), null);
});

test('risk 7: the looks of the line differ in width or dash and not only in colour, and a gap is wide enough to be seen', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/line.css', import.meta.url), 'utf8');
  const look = (name: string) => { const rule = new RegExp(`\\.wl-line__path--${name} \\{([^}]*)\\}`).exec(css)![1]; return { width: /stroke-width: ([^;]+)/.exec(rule)?.[1] ?? 'usual', dash: /stroke-dasharray: ([^;]+)/.exec(rule)?.[1] ?? 'none' }; };
  const [flown, away, ahead, none, unknown, left] = ['flown', 'away', 'ahead', 'none', 'unknown', 'left'].map(look);
  // What stays of the plan is no branch, flown or ahead.
  assert.equal(new Set([flown, ahead, none, left].map((l) => `${l.width} ${l.dash}`)).size, 4);
  // These two share a look with another and are told by their words, which Line.test.ts holds.
  assert.deepEqual(away, flown);
  assert.deepEqual(unknown, none);
  const tokens = readFileSync(new URL('../../../../../design-system/line/tokens.css', import.meta.url), 'utf8'), stroke = parseFloat(/--wl-size-stroke:\s*([\d.]+)px/.exec(tokens)![1]);
  // The dots have round ends: each reaches half its width into the gap.
  for (const { dash } of [none, unknown]) { const [dot, gap] = dash.split(' ').map(Number); assert.ok(gap - stroke >= 2 * (dot + stroke), dash); }
});
