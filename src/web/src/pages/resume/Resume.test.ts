// The page of an interrupted flight: what it knows, its two answers, and the question that goes with each.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, clipboard, close, document } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';
import { interruptedOf } from '../../stage/interrupted.ts';
import type { Snapshot, ValueReason } from '../../state.ts';

after(close);
const press = async (id: string) => { act(() => [...document.querySelectorAll<HTMLElement>(`[data-press="${id}"]`)].at(-1)!.click()); await tick(); };
const words = () => document.querySelector('.wl-sentence__words')!.textContent!;
const now = { lost: false };

test('what is known: when, why, the last values as old ones, and the line where it was', () => {
  const d = interruptedOf(load('interrupted-sim-closed'), now)!;
  assert.deepEqual([d.sentence.tone, d.sentence.text], ['turn', 'This flight was interrupted at 10:24Z.']);
  assert.equal(d.sentence.second, 'MSFS stopped. wayPoint saved the flight up to that moment. Resume waits for the sim and the aircraft.');
  assert.deepEqual(d.values.map((v) => [v.wire, v.figure, v.state]), [['int.level', 'FL250', 'stale'], ['int.heading', '090°', 'stale'], ['int.speed', '420', 'stale']]);
  assert.equal(d.values[0].under!.text, 'at S35°00.0′ W023°08.2′');
  assert.deepEqual([d.picture.model.aircraft.placed, d.picture.model.aircraft.dim, d.picture.model.nodes.every((n) => n.state === 'done')], [false, true, true]);
  assert.deepEqual(d.list.rows.map((r) => [r.label, r.text]).slice(0, 2), [['Recorded', 'Off blocks 10:03Z to 10:24Z'], ['Phases', 'Prepare to Cruise']]);
  assert.ok(d.list.rows.some((r) => r.text === 'The sim keeps no flight in progress'));
});

test('nothing seen before leaves no value and no guess, and End says what it drops', () => {
  const s = load('interrupted-restart');
  s.flight!.interruption!.lastSeen = null;
  const d = interruptedOf(s, now)!;
  assert.deepEqual([d.values, d.position], [[], null]);
  assert.ok(d.end.limits.some((l) => /is dropped\./.test(l.text)));
  assert.equal(interruptedOf(load('vatsim-cruise'), now), null);
});

test('risk 3: Resume sends the question that is shown, and nothing is sent without a press', async () => {
  const s = load('interrupted-sim-closed'), { sent, end } = await openLine(s);
  assert.deepEqual(sent, []);
  await press('int.resume');
  assert.equal(sent.length, 1);
  assert.match(sent[0].url, new RegExp(`/api/flights/${s.flight!.id}/`));
  assert.deepEqual((sent[0].body as { question?: unknown }).question ?? sent[0].body, s.flight!.interruption);
  end();
});

test('risk 3: a question that has changed is refused by the core, and that is said beside the new one', async () => {
  const s = load('interrupted-sim-closed'), { page, sent, end } = await openLine(s);
  await press('int.resume');
  const next = structuredClone(s) as Snapshot;
  next.flight!.interruption!.at = '2026-01-10T10:30:00Z';
  page.update(next);
  await tick();
  await sent[0].answer({ error: { code: 'changed', message: 'This has changed. Look again.' } }, 409);
  assert.match(words(), /This has changed\. Look again\./);
  await press('int.resume');
  assert.equal(JSON.stringify(sent[1].body).includes('10:30:00Z'), true, 'the next answer has the new question');
  end();
});

test('End asks first: what is kept is said, Keep the flight sends nothing, and a refusal stands in the dialog', async () => {
  const s = load('interrupted-sim-closed'), { sent, end } = await openLine(s);
  await press('int.ask');
  assert.match(document.querySelector('.wl-dialog')!.textContent!, /End this flight as incomplete\?.*You can't resume it afterwards\..*Kept:.*up to Cruise\.Not there: a landing/s);
  await press('int.keep');
  assert.deepEqual([sent, document.querySelector('.wl-dialog')], [[], null]);
  await press('int.ask');
  await press('int.end');
  assert.equal(sent.length, 1);
  await sent[0].answer({ error: { code: 'changed', message: 'This has changed. Look again.' } }, 409);
  assert.match(document.querySelector('.wl-dialog')!.textContent!, /This has changed\. Look again\./);
  end();
});

test('what is not there names the debrief and the score, and a landing only where there was none', () => {
  const s = load('interrupted-sim-closed'), gone = () => interruptedOf(s, now)!.end.limits.find((l) => l.head === 'Not there:')!.text;
  assert.equal(gone(), 'a landing, the rest of the flight, and so no score.');
  s.flight!.interruption!.landedAt = '2026-01-10T10:20:00Z';
  assert.equal(gone(), 'the rest of the flight, and so no score.');
});

test('the list has how long and how far it had flown, its track and the autopilot, or why that is not known', () => {
  const rows = (s: Snapshot) => interruptedOf(s, now)!.values[0].more.rows.filter((r) => r.wire !== 'int.board').map((r) => [r.label, r.text]);
  const flown = [['In the air', '16 min'], ['Flown', '92 NM'], ['Track, true', '090°']];
  assert.deepEqual(rows(load('interrupted-sim-closed')), [...flown, ['Autopilot, not known', "MSFS isn't running."]]);
  assert.deepEqual(rows(load('interrupted-restart')).at(-1), ['Autopilot', 'On, read 10:26Z']);
  // Each reason the core can give has its words; a new one does not compile without them.
  const why: Record<ValueReason, string> = { simOff: "MSFS isn't running.", notReported: "This aircraft doesn't report its autopilot.", noNames: "This aircraft doesn't report its autopilot.", notDriven: 'Not seen on yet in this flight.' };
  for (const [reason, says] of Object.entries(why)) {
    const told = load('interrupted-restart');
    Object.assign(told.values.autopilot, { value: null, state: 'unavailable', reason });
    assert.deepEqual(rows(told).at(-1), ['Autopilot, not known', says], reason);
  }
  const s = load('interrupted-sim-closed');
  s.flight!.figures.takeOffAt = null;
  assert.deepEqual(rows(s), [], 'on the ground there is none of it');
});

test('in a critical phase nothing is asked, the flight can be ended, and when it is asked at the latest is said', async () => {
  const s = load('interrupted-restart');
  s.flight!.interruption!.heldUntil = '2026-01-10T10:46:00Z';
  const { page, end } = await openLine(s), press = () => [...document.querySelectorAll('[data-press^="int."]')].map((e) => e.getAttribute('data-press'));
  assert.match(words(), /^This flight was interrupted at .* It asks what to do after the critical phase, by 10:46Z at the latest\.$/);
  assert.deepEqual(press(), ['int.ask']);
  const over = structuredClone(s) as Snapshot;
  delete over.flight!.interruption!.heldUntil;
  page.update(over);
  await tick();
  assert.deepEqual(press(), ['int.resume', 'int.ask']);
  end();
});

test('while the sim is off the waiting page says to start it, and that wayPoint will see the aircraft', () => {
  const s = load('resume-waiting'), second = () => interruptedOf(s, now)!.sentence.second;
  assert.equal(second(), 'Start MSFS, then use the World Map. wayPoint will see it. The time from 10:24Z stays marked as not recorded.');
  s.tools = [{ ...s.tools![0], id: 'msfs2024', state: 'running' }];
  assert.match(second()!, /^Waiting for MSFS to connect\. Then use the World Map\. wayPoint will see it\. /);
  s.sim.state = 'running';
  assert.equal(second(), 'Use the World Map in MSFS. wayPoint will see it. The time from 10:24Z stays marked as not recorded.');
});

test('while Resume waits the next step leads: load the aircraft, with the position to copy', async () => {
  const { sent, end } = await openLine(load('resume-waiting'));
  assert.match(words(), /^Load your aircraft at the last position\./);
  assert.equal(document.querySelector('[data-press="int.resume"]'), null);
  await press('int.copy');
  assert.equal(clipboard.text, 'S35°00.0′ W023°08.2′');
  assert.deepEqual(sent, []);
  end();
});

test('an aircraft elsewhere: where it is, how far the flight is, and a press that waits for it', async () => {
  const s = load('interrupted-sim-closed'), i = s.flight!.interruption!;
  Object.assign(i, { elsewhere: { airport: 'XEXA', nm: 300, seenInAir: true }, resumeWaits: true });
  s.sim.state = 'running';
  const { sent, end } = await openLine(s);
  assert.match(words(), /^Your aircraft is at XEXA\.\s*This flight was last seen in the air, 300 NM from there\. Resume waits for your aircraft\./);
  assert.equal([...document.querySelectorAll('[data-press="int.resume"]')].at(-1)!.textContent, "I'll load it there");
  await press('int.resume');
  assert.equal(sent.length, 1);
  end();
  i.resumeWaiting = true;
  assert.match(interruptedOf(s, now)!.sentence.second!, /^Your aircraft is at XEXA\. Use the World Map in MSFS\./);
  i.elsewhere!.airport = null;
  assert.match(interruptedOf(s, now)!.sentence.second!, /^Your aircraft is 300 NM from the last position\./);
});

test('a lost core: it is said, and neither answer can be given', async () => {
  const { page, end } = await openLine(load('interrupted-sim-closed'));
  page.update(load('interrupted-sim-closed'), true);
  await tick();
  assert.match(words(), /^wayPoint isn't answering\./);
  assert.ok([...document.querySelectorAll<HTMLButtonElement>('[data-press="int.resume"], [data-press="int.ask"]')].every((b) => b.disabled));
  end();
});
