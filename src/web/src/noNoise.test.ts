// No technical noise (1.0.11, N3): a time stands only where the pilot acts on it. How often wayPoint looks, saves or asks is
// not said, and a wait says what it waits for and who acts next (X30).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { atcBox, openLeg } from './openLeg.ts';
import { runSays } from './startRun.ts';
import type { Snapshot } from './state.ts';
import { close, document, render } from './testing/dom.ts';
import * as held from './testing/snapshots.ts';

after(close);

const NUMBER = String.raw`(?:\d+|\$?\{(?:[^{}]|\{[^{}]*\})*\})`;
/** How often, how long until the next look, and a limit in seconds or minutes. An age that counts up in seconds is one too. */
const noise = new RegExp(String.raw`\b(?:every|again in|check in|within|after) ${NUMBER} ?(?:s|secs?|seconds?|min|minutes?)\b`
  + String.raw`|${NUMBER} ?(?:s|seconds?) ago\b|\b(?:once a|every) (?:second|minute)\b`, 'i');
/** Any "in 8 s" and any "Wait 30 s": only the countdowns with a press and the PIN wait have one. */
const countdown = new RegExp(String.raw`\bin ${NUMBER} ?(?:s|secs?|seconds?)\b|\bWait (?:\d|\$\{)`);
/** The pilot's own goals and figures: the time is theirs. And how a program ended, in the gallery: a fact, no limit. */
const kept = ['Top of descent within 2 min of plan', 'Pushback within 45 min of Start', 'Pushback after 40 min', 'It closed after 3 s.', 'ended with an error after 2 s'];
const noisy = (text: string) => noise.test(kept.reduce((t, k) => t.replaceAll(k, ''), text));

const all = [...held.names, ...held.startNames, ...held.planNames, ...held.vatsimNames, ...held.vamsysNames, ...held.closingNames, ...held.pegasusNames, ...held.startingNames, ...held.appNames, ...held.twinNames];

function words(root: Element): string[] {
  const out: string[] = [];
  for (const e of [root, ...root.querySelectorAll('*')]) {
    if (e.matches('style, script')) continue;
    out.push(...['title', 'aria-label'].flatMap((name) => e.getAttribute(name) ?? []));
    if (/^(P|LI|DD|TD|SPAN|H\d|BUTTON|DIV)$/.test(e.tagName) && e.childElementCount < 4) out.push(e.textContent!);
  }
  return out;
}

const connect = (line: string): Snapshot => {
  const s = held.load('vatsim-connect');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'connect')!, { state: 'current', said: true, line });
  return s;
};

test('N3.3: the search finds the noise in every spelling and leaves the times the pilot acts on', () => {
  for (const text of ['VATSIM read 19:40Z, every 15 s', 'wayPoint asks again in 12 s.', 'asks again in ${left} s.', 'asks again in {RetryIn} s.', "didn't see it running within 60 s.",
    'within {Wait(e.Tool).TotalSeconds:0} s.', 'next check in 12 s', 'saved 3 s ago', '${seconds} s ago', 'Read from the sim once a second.', 'looks every 5 minutes', 'MSFS was not ready after 15 minutes.', 'not ready within ${limit} min']) assert.match(text, noise);
  for (const text of ['Connecting vPilot in 8 s', 'Wait 30 s, then try again.', 'It can ask again at 10:04Z.', 'starts in 20 min', 'ATC ahead in 6 min', '40 min ago', 'just now', 'Every flight you flew']) assert.doesNotMatch(text, noise);
  assert.match('Closing your apps in ${c.secondsLeft} s', countdown);
  assert.match('Wait 30 s, then try again.', countdown);
});

test('N3.3: no page says how often wayPoint looks, saves or asks', () => {
  for (const name of all) {
    const page = render(held.load(name));
    assert.deepEqual(words(document.body).filter(noisy), [], name);
    page.unmount();
  }
});

test('N3.3: no source of the page has such a sentence; the countdowns with a press are named here', () => {
  const files = ['./', './components/'].flatMap((folder) => readdirSync(new URL(folder, import.meta.url))
    .filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts')).map((f) => folder + f));
  const lines = files.flatMap((file) => readFileSync(new URL(file, import.meta.url), 'utf8').split('\n')
    .filter((line) => !/^\s*(\/\/|\/?\*|\{\/\*)/.test(line)).map((line) => ({ file, line: line.trim() })));
  assert.deepEqual(lines.filter((l) => noisy(l.line)), []);
  // Closing the apps, a press in Pegasus, vPilot: each with its Stop, "Keep them open" or "Leave it to me".
  // Settings shows Windows' notification of it as a sample.
  const counts = lines.filter((l) => countdown.test(l.line));
  assert.deepEqual(counts.map((l) => [l.file, /count: ` in \$\{(.*?)\} s`|title: '(.*?)'|`(Wait) /.exec(l.line)?.slice(1).find(Boolean)]), [
    ['./viewModel.ts', 'c.secondsLeft'], ['./viewModel.ts', 'p.secondsLeft'], ['./viewModel.ts', 'secondsLeft'],
    // The PIN wait: the pilot types again after it.
    ['./components/LockScreen.tsx', 'Wait'],
    ['./components/NotificationsCard.tsx', 'Connecting vPilot in 10 s'],
  ]);
});

test('N3.2, N3.3: the frames say it as the page does', () => {
  const root = new URL('../../../design-system/', import.meta.url);
  const files = ['gallery.html', ...readdirSync(new URL('screens/', root)).filter((f) => f.endsWith('.html')).map((f) => `screens/${f}`)];
  assert.ok(files.includes('screens/17-flight.html'));
  for (const file of files) {
    const host = document.createElement('div');
    host.innerHTML = readFileSync(new URL(file, root), 'utf8');
    // The caption over a frame is a note to the builder, not the page.
    for (const label of host.querySelectorAll('.frame__label')) label.remove();
    assert.deepEqual(words(host).filter(noisy), [], file);
  }
});

test('N3.1: the ATC list says when VATSIM was read, and not how often', () => {
  const s = held.load('vatsim-cruise');
  s.flight!.network!.readAt = '2026-01-10T19:40:00Z';
  assert.equal(atcBox(s)!.foot, 'VATSIM read 19:40Z');
  // X30: not read, it says that wayPoint goes on.
  Object.assign(s.flight!.network!, { state: 'unknown', why: 'VATSIM has not answered.' });
  assert.equal(atcBox(s)!.foot, 'VATSIM has not answered. Last read 19:40Z. wayPoint keeps trying.');
});

test("N3.1, X30: a callsign in use and a sim that isn't ready: the page shows the core's line, with who acts next", () => {
  for (const line of ['wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.', 'wayPoint keeps looking. Nothing to press.', "vPilot says the sim isn't ready yet. wayPoint keeps asking. Nothing to press."]) {
    const page = render(connect(line));
    assert.ok(page.text(':is(.ol-ask__line, .ol-step__now)').includes(line));
    page.unmount();
  }
});

test('N3.1, X30: after a crash the dialog says what was saved, and the presses are there', () => {
  const page = render(held.load('interrupted-restart'));
  const dialog = page.find('.wp-dialog');
  assert.equal(dialog.querySelector('.wp-dialog__body > p')!.textContent, 'wayPoint saved the flight up to that moment. Here is what it knows.');
  assert.ok([...dialog.querySelectorAll('button')].some((b) => /Resume/.test(b.textContent!)));
  page.unmount();
});

test('N3.4, X30: MSFS that was not ready names what waits, without the limit', () => {
  const s = held.load('starting-sim-not-ready');
  assert.match(runSays(s.flight!.starting!, s.flight!.start?.scenario)!.line, /^MSFS was not ready in time\. .+ has not started\.$/);
  const page = render(s);
  assert.match(page.text(), /Still to start: REX Atmos Core and BeyondATC\. MSFS was not ready in time\./);
  assert.ok(page.button('Start the rest'));
  page.unmount();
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
