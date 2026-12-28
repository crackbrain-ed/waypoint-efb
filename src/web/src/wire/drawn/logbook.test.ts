import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Scene } from '../../testing/coverage.ts';
import { close } from '../../testing/dom.ts';
import { firstWrong, part } from '../../testing/drawnPart.ts';

after(close);
await part('logbook', ['logbook', 'logbook.home', 'logbook.you', 'logbook.flight', 'logbook.set', 'logbook.go', 'logbook.fault']);

test('risk 3: two things as large as each other, and a score that stands first, are told', () => {
  const planted = (inside: string): Scene => ({ name: 'sample', place: 'pc', markup: `<div role="tabpanel"><h2 class="wl-page-insights__answer">8 landings</h2>${inside}</div>` });
  assert.deepEqual(firstWrong(planted('<b class="wl-value__figure">3</b>')), []);
  assert.deepEqual(firstWrong(planted('<h2 class="wl-page-insights-you__top">40 flights</h2>')), ['sample: as large as each other: 40 flights | 8 landings']);
  assert.match(firstWrong(planted('<b class="wl-lead-value__figure">Score 88</b>')).join(), /a score stands first/);
});
