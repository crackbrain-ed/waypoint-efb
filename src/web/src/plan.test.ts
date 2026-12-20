import assert from 'node:assert/strict';
import { test } from 'node:test';
import { against, countdown, delayText } from './plan.ts';
import { events, labelPlaces, levelAnchors, type LabelMark } from './planProfile.ts';

const at = (time: string) => `2026-01-10T${time}:00Z`;

test('a delay is said in words', () => {
  assert.equal(delayText(at('10:03'), at('10:03')), 'on time');
  assert.equal(delayText(at('10:07'), at('10:03')), '4 min late');
  assert.equal(delayText(at('10:01'), at('10:03')), '2 min early');
  assert.equal(against(at('10:07'), at('10:03')), 'Plan 10:03Z, 4 min late.');
  assert.equal(against(at('10:07'), null), undefined);
  assert.deepEqual(countdown(at('10:03'), at('10:05')), { minutes: -2, text: '2 min late' });
});

test('events ahead shift by the last delay; passed ones say how they went', () => {
  const times = { offBlocks: at('10:00'), takeOff: at('10:10'), topOfClimb: at('10:20'), topOfDescent: at('10:40'), landing: at('10:55'), onBlocks: at('11:00') };
  const none = { off: null, to: null, toc: null, tod: null, ld: null, on: null };
  const before = events(times, none, at('09:50'));
  assert.equal(before.events.off!.words, 'plan');
  const after = events(times, { ...none, off: at('10:04'), to: at('10:16') }, at('10:17'));
  assert.equal(after.next, 'toc');
  assert.equal(after.events.to!.words, '6 min late');
  assert.equal(after.events.toc!.words, 'in 9 min');
  assert.equal(after.events.ld!.words, 'estimate, 6 min late');
  assert.equal(new Date(after.events.on!.at).toISOString().slice(11, 16), '11:06');
});

test('the labels of the two tops turn outward when their points are too close to share the space between', () => {
  assert.deepEqual(levelAnchors(30, 75), { toc: 'start', tod: 'end' });
  assert.deepEqual(levelAnchors(49, 63), { toc: 'end', tod: 'start' });
});

test('an event that was missed is not estimated and is not next', () => {
  const times = { offBlocks: at('10:00'), takeOff: at('10:10'), topOfClimb: at('10:20'), topOfDescent: at('10:40'), landing: at('10:55'), onBlocks: at('11:00') };
  const none = { off: null, to: null, toc: null, tod: null, ld: null, on: null };
  // Cruising with no take-off recorded.
  const live = events(times, { ...none, off: at('10:00') }, at('10:30'), 'cruise');
  assert.deepEqual([live.events.to!.words, live.events.toc!.words, live.next], ['not recorded', 'not recorded', 'tod']);
  // Finished with no landing recorded.
  const done = events(times, { ...none, off: at('10:00'), to: at('10:11'), on: at('11:01') }, at('11:05'), 'onStand');
  assert.deepEqual([done.events.ld!.words, done.events.ld!.missed, done.next], ['not recorded', true, null]);
});

/** The debrief's four marks; the words are the longest each usually gets. */
const marks = (to: number, toc: number, tod: number, ld: number): LabelMark[] => {
  const anchors = levelAnchors(toc, tod);
  return [
    { key: 'to', x: to, anchor: 'end', text: 'Take-off 00:00Z', words: '7 min late' },
    { key: 'toc', x: toc, anchor: anchors.toc, text: 'Top of climb 00:00Z', words: '7 min late' },
    { key: 'tod', x: tod, anchor: anchors.tod, text: 'Top of descent 00:00Z', words: '7 min late' },
    { key: 'ld', x: ld, anchor: 'end', text: 'Landing 00:00Z', words: '7 min late' },
  ];
};

/** The rectangle a label takes, as the placing estimates it. */
const box = (mark: LabelMark, place: { row: number; anchor: string }, width: number) => {
  const w = Math.max(mark.text.length, mark.words.length) * 6.5;
  const at = ((mark.x + (place.anchor === 'end' ? -0.5 : 0.5)) / 100) * width;
  return { row: place.row, from: place.anchor === 'end' ? at - w : at, to: place.anchor === 'end' ? at : at + w };
};

test('the debrief labels of a short flight never touch each other, and no leader crosses one', () => {
  const given = marks(14, 39.04, 59.15, 90.97);
  const places = labelPlaces(given, 470);
  const boxes = given.map((m) => ({ ...box(m, places[m.key]!, 470), key: m.key }));
  for (const a of boxes) {
    assert.ok(a.from >= 0 && a.to <= 470, a.key);
    for (const b of boxes) assert.ok(a === b || a.row !== b.row || a.to < b.from || b.to < a.from, `${a.key} ${b.key}`);
    for (const m of given) {
      if (a.row !== 2 || m.key === a.key || places[m.key]!.row === 2) continue;
      const x = (m.x / 100) * 470;
      assert.ok(x < a.from || x > a.to, `${m.key} leader in ${a.key}`);
    }
  }
  assert.equal(places.tod!.row, 2);
});

test('labels stay on the first row while there is room, and only the top of descent moves', () => {
  const rows = (tod: number, ld: number) => {
    const places = labelPlaces(marks(14, 10, tod, ld).filter((m) => m.key !== 'to'), 470);
    return [places.toc!.row, places.tod!.row, places.ld!.row];
  };
  assert.deepEqual(rows(70, 92), [1, 1, 1]);
  assert.deepEqual(rows(81, 91), [1, 2, 1]);
});
