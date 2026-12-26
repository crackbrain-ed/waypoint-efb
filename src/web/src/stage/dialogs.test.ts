// The model of "More" and of its two dialogs, and the lines that name a product: with the shipped catalogue they read as on the page of today.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { PluginCatalogue } from '../state.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { learn } from '../tools.ts';
import { answers } from '../testing/wire.ts';
import type { Snapshot } from '../state.ts';
import { countdownOf, endingOf, moreOf, questionOf } from './dialogs.ts';

learn(wholeCatalogue());
after(() => learn(wholeCatalogue()));
const end = (s = load('vatsim-cruise')) => questionOf(s, { kind: 'end', flight: s.flight!.id }).limits.at(-1)!.text;
const named = () => [end()];

test('risk 3: with the shipped catalogue the line reads as before, letter for letter', () => {
  assert.equal(end(), 'MSFS, vPilot and Pegasus. wayPoint presses nothing there: disconnect and end the flight there yourself.');
});

test('risk 3: no catalogue, an empty one, and one without a plugin leave plain words, never a gap', () => {
  const empty = { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } } as unknown as PluginCatalogue;
  for (const catalogue of [null, empty]) {
    learn(catalogue);
    for (const line of named()) assert.doesNotMatch(line, /undefined|null|[{}]|vPilot|Pegasus|VATSIM|SimBrief|vAMSYS|  /, line);
  }
  const whole = wholeCatalogue(), id = whole.page!.about.find((a) => a.role === 'tracker')!.id;
  learn({ plugins: whole.plugins.filter((p) => p.id !== id), page: { ...whole.page!, about: whole.page!.about.filter((a) => a.id !== id) } });
  assert.match(end(), /^MSFS, vPilot and (?!Pegasus)\S+/);
  learn(wholeCatalogue());
});

test('one way out of a flight at a time, and none once it is over', () => {
  let cancels = 0, ends = 0;
  for (const [name, body] of answers().live) {
    const s = body as Snapshot, way = endingOf(s);
    if (way?.kind === 'cancel') { cancels++; assert.equal(s.flight!.canCancel, true, name); }
    if (way?.kind === 'end') { ends++; assert.ok(s.flight!.status === 'open' && !s.flight!.canCancel, name); }
    if (!way && s.flight) assert.notEqual(s.flight.status, 'open', name);
    // It reads every answer of the core, and nothing in it is a word of the program.
    assert.doesNotMatch(JSON.stringify(moreOf(s, false)), /undefined|NaN|Invalid/, name);
  }
  assert.ok(cancels > 3 && ends > 3);
  assert.equal(moreOf(load('vatsim-cruise'), true).ending, null, 'not while the core is lost');
});

test('a closed ask says whether it was done or skipped, and when', () => {
  const s = load('vatsim-cruise'), [first, second, third] = s.flight!.asks!;
  Object.assign(first, { state: 'skipped', closedAt: '2026-01-10T10:01:00Z' });
  Object.assign(second, { state: 'done', closedAt: '2026-01-10T10:02:00Z' });
  Object.assign(third, { state: 'seen', closedAt: '2026-01-10T10:03:00Z' });
  assert.deepEqual(moreOf(s, false).asks!.rows.slice(0, 3).map((r) => r.text), ['Skipped 10:01Z', 'Done 10:02Z', 'Seen by wayPoint 10:03Z']);
});

test('the countdown names its press and what it is sent with', () => {
  const s = load('closing-countdown'), count = countdownOf(s, false)!;
  assert.equal(count.press, 'close.keep');
  assert.equal(typeof (count.args as { round: number }).round, 'number');
  assert.equal(countdownOf(load('vatsim-cruise'), false), null);
});
