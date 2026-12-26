// No technical noise (1.0.11, N3): a time stands only where the pilot acts on it. How often wayPoint looks, saves or asks is
// not said, and a wait says what it waits for and who acts next (X30).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { atcBox, openLeg } from './openLeg.ts';
import * as held from './testing/snapshots.ts';

const NUMBER = String.raw`(?:\d+|\$?\{(?:[^{}]|\{[^{}]*\})*\})`;
/** How often, how long until the next look, and a limit in seconds or minutes. An age that counts up in seconds is one too. */
const noise = new RegExp(String.raw`\b(?:every|again in|check in|within|after) ${NUMBER} ?(?:s|secs?|seconds?|min|minutes?)\b`
  + String.raw`|${NUMBER} ?(?:s|seconds?) ago\b|\b(?:once a|every) (?:second|minute)\b`, 'i');
/** Any "in 8 s" and any "Wait 30 s": only the countdowns with a press and the PIN wait have one. */
const countdown = new RegExp(String.raw`\bin ${NUMBER} ?(?:s|secs?|seconds?)\b|\bWait (?:\d|\$\{)`);
/** The pilot's own goals and figures: the time is theirs. And how a program ended, in the gallery: a fact, no limit. */
const kept = ['Top of descent within 2 min of plan', 'Pushback within 45 min of Start', 'Pushback after 40 min', 'It closed after 3 s.', 'ended with an error after 2 s'];
const noisy = (text: string) => noise.test(kept.reduce((t, k) => t.replaceAll(k, ''), text));

test('N3.3: the search finds the noise in every spelling and leaves the times the pilot acts on', () => {
  for (const text of ['VATSIM read 19:40Z, every 15 s', 'wayPoint asks again in 12 s.', 'asks again in ${left} s.', 'asks again in {RetryIn} s.', "didn't see it running within 60 s.",
    'within {Wait(e.Tool).TotalSeconds:0} s.', 'next check in 12 s', 'saved 3 s ago', '${seconds} s ago', 'Read from the sim once a second.', 'looks every 5 minutes', 'MSFS was not ready after 15 minutes.', 'not ready within ${limit} min']) assert.match(text, noise);
  for (const text of ['Connecting vPilot in 8 s', 'Wait 30 s, then try again.', 'It can ask again at 10:04Z.', 'starts in 20 min', 'ATC ahead in 6 min', '40 min ago', 'just now', 'Every flight you flew']) assert.doesNotMatch(text, noise);
  assert.match('Closing your apps in ${c.secondsLeft} s', countdown);
  assert.match('Wait 30 s, then try again.', countdown);
});

test('N3.3: no source beside the pages has such a sentence; the countdowns with a press are named here', () => {
  const files = readdirSync(new URL('./', import.meta.url)).filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts')).map((f) => './' + f);
  assert.ok(files.length > 80);
  const lines = files.flatMap((file) => readFileSync(new URL(file, import.meta.url), 'utf8').split('\n')
    .filter((line) => !/^\s*(\/\/|\/?\*|\{\/\*)/.test(line)).map((line) => ({ file, line: line.trim() })));
  assert.deepEqual(lines.filter((l) => noisy(l.line)), []);
  // Closing the apps, a press in Pegasus, vPilot: each with its Stop, "Keep them open" or "Leave it to me".
  const counts = lines.filter((l) => countdown.test(l.line));
  assert.deepEqual(counts.map((l) => [l.file, /count: ` in \$\{(.*?)\} s`|title: '(.*?)'|`(Wait) /.exec(l.line)?.slice(1).find(Boolean)]), [
    // The PIN wait: the pilot types again after it.
    ['./lockWords.ts', 'Wait'],
    ['./viewModel.ts', 'c.secondsLeft'], ['./viewModel.ts', 'p.secondsLeft'], ['./viewModel.ts', 'secondsLeft'],
  ]);
});

test('N3.1: the ATC list says when VATSIM was read, and not how often', () => {
  const s = held.load('vatsim-cruise');
  s.flight!.network!.readAt = '2026-01-10T19:40:00Z';
  assert.equal(atcBox(s)!.foot, 'VATSIM read 19:40Z');
  // X30: not read, it says that wayPoint goes on.
  Object.assign(s.flight!.network!, { state: 'unknown', why: 'VATSIM has not answered.' });
  assert.equal(atcBox(s)!.foot, 'VATSIM has not answered. Last read 19:40Z. wayPoint keeps trying.');
});

test('N3.1: a paused or silent sim counts no seconds; from a minute on it says how long', () => {
  const s = held.load('cruise');
  s.sim.state = 'paused';
  const at = (seconds: number) => {
    s.now = new Date(Date.parse(s.sim.since) + seconds * 1000).toISOString();
    return openLeg(s, false).values.find((v) => v.key === 'altitude')!.flag;
  };
  assert.deepEqual([at(59), at(60)], ['Stale', 'Stale, 1 min']);
});
