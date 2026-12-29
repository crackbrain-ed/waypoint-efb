import assert from 'node:assert/strict';
import { test } from 'node:test';
import { firstFlight, MISSING_WORDS, noteText, ordinal, PART_NAMES, REASON_WORDS, scorePanel, touchdownSay, verdicts } from './score.ts';
import type { Debrief, Note, Part, Score } from './state.ts';
import { loadDebrief } from './testing/snapshots.ts';

const scored = () => loadDebrief('scored');
const why = (d: Debrief, score: Score, id: string) => scorePanel(d, score).parts.find((p) => p.name === PART_NAMES[id as Part['id']])!.why;

const note = (topic: Note['topic'], values: Note['values'] = {}, history: Note['history'] = null, count: number | null = null, ofLast: number | null = null): Note =>
  ({ kind: topic === 'slowEarlier' || topic === 'descentLate' ? 'try' : 'good', topic, values, history, count, ofLast });

const NOTES: Note[] = [
  note('goAround', { goArounds: 1, stable1000: 1 }), note('goAround', { goArounds: 2, stable1000: 1 }), note('goAround', { goArounds: 1, stable1000: 0 }),
  note('stableBoth'), note('stableBoth', {}, 'streak', 5), note('stableBoth', {}, 'allRecent', 10),
  note('inBand', { rate: 150 }), note('inBand', { rate: 150 }, 'streak', 5), note('inBand', { rate: 150 }, 'allRecent', 10),
  note('slowEarlier', { steady500: 1 }, 'firstFlight'), note('slowEarlier', { steady500: 0 }, 'tonightOnly'),
  note('slowEarlier', { steady500: 1 }, 'lastFive', 4, 5), note('slowEarlier', { steady500: 1 }), note('descentLate', { minutes: 3 }),
];

test('a scored flight shows parts, the number in whole points and what it is from', () => {
  const d = scored();
  const landing = scorePanel(d, d.landing!);
  assert.equal(landing.sub, 'The parts first, then the number. The softest landing is not the best one.');
  assert.equal(landing.number, String(d.landing!.number));
  assert.equal(landing.of, 'of 100');
  assert.equal(landing.from, 'from 3 of 5 parts');
  assert.deepEqual(landing.parts.map((p) => p.points), ['18', '25', '15', null, null]);
  assert.equal(landing.parts[0].fill, 50);
  assert.equal(why(d, d.landing!, 'stable'), 'Stable at 500 ft. At 1,000 ft the speed was still coming back.');
  assert.deepEqual(landing.parts.map((p) => p.name).slice(0, 3), ['Stable at 1,000 ft and 500 ft', 'Touchdown', 'Pitch and bank']);
  assert.equal(why(d, d.landing!, 'touchdown'), '1.21 G, good. Up to 1.5 G gets full marks, soft and good alike.');
  assert.equal(why(d, d.landing!, 'attitude'), '3.2° nose up, 1.1° of bank: all inside the limits.');
  assert.match(landing.measure.method, /The part Touchdown goes by the G: full marks up to 1\.5 G, soft and good alike, then evenly down to none at the type's limit\./);
  assert.match(landing.measure.method, /without a G reading is judged by its landing rate .* the score of an older one can have changed once\./);
  assert.match(landing.measure.method, /G no longer counts in Pitch and bank, which are half of that part each\./);
  assert.equal(why(d, d.landing!, 'aiming'), 'Not counted for flights before 1.0.16.');
  assert.deepEqual(landing.cond, [{ icon: 'wind', text: 'Wind 250° 10 kt at touchdown' }]);

  const flight = scorePanel(d, d.flight!);
  assert.equal(flight.sub, 'Scored on its own. The landing is not counted again here.');
  assert.equal(why(d, d.flight!, 'plan'), 'Levels as planned. Top of climb as planned, top of descent as planned, counted from take-off.');
  assert.equal(why(d, d.flight!, 'airTime'), '35 min, as planned, with 8 kt more tailwind than the plan.');
  assert.equal(why(d, d.flight!, 'fuel'), "wayPoint can't read fuel yet.");
  assert.deepEqual(flight.cond, [{ icon: 'wind', text: 'Tailwind 23 kt, plan 15 kt' }]);
  assert.equal(flight.measure.method.startsWith('Method: draft 3.'), true);
  assert.doesNotMatch(flight.measure.method, /Touchdown/);
  assert.match(landing.measure.method, /not widened, because wayPoint doesn't know the gusts/);
  assert.equal(landing.measure.footer, "Never compared with the airline's points or with other pilots.");
});

test('parts only and nothing measurable say so', () => {
  const d = loadDebrief('first');
  const landing = scorePanel(d, d.landing!);
  assert.equal(landing.sub, 'The parts that were measured.');
  assert.equal(landing.number, 'No total yet');
  assert.equal(landing.of, null);
  assert.equal(landing.from, 'A score starts with your fourth flight on a type. This is your first on the XTWN.');
  d.type = { name: null, number: 2 };
  assert.match(scorePanel(d, d.landing!).from, /This is your second on this type\.$/);
  const flight = scorePanel(d, d.flight!);
  assert.equal(flight.number, 'No score');
  assert.equal(flight.from, 'None of the 4 parts could be measured.');
  assert.equal(flight.quiet, true);
});

test('values outside a limit are named with it, and what is missing after the rest', () => {
  const d = scored();
  d.metrics['landing.pitch'].value = -1;
  d.metrics['landing.bank'].value = -6.2;
  assert.equal(why(d, d.landing!, 'attitude'), '1.0° nose down, under the 0° mark. 6.2° of bank, over the 5° mark.');
  d.metrics['landing.pitch'].value = 4.5;
  d.metrics['landing.bank'].value = 0.8;
  assert.equal(why(d, d.landing!, 'attitude'), '4.5° nose up, 0.8° of bank: all inside the limits.');
  d.landing!.parts[0].missing = ['flaps', 'path'];
  assert.match(why(d, d.landing!, 'stable'), /coming back\. wayPoint doesn't know the flaps or the path\.$/);
});

test('the touchdown part names the G with its word and the limit, and the rate alone without a G', () => {
  const d = scored();
  const landed = d.figures.touchdown!, part = d.landing!.parts.find((p) => p.id === 'touchdown')!;
  // A part that lost a little is never shown as a full one, nor one that kept a little as none.
  assert.deepEqual([25, 24.96, 24.8, 0.04, 0].map((points) => { part.points = points; return scorePanel(d, d.landing!).parts.find((p) => p.name === PART_NAMES.touchdown)!.points; }), ['25', '24.9', '24.8', '0.1', '0']);
  part.points = 20;
  Object.assign(landed, { g: 1.62, word: 'firm' });
  assert.equal(why(d, d.landing!, 'touchdown'),
    '1.62 G, firm. Up to 1.5 G gets full marks, from 1.75 G there are none, a general limit: wayPoint has no figure for this type.');
  Object.assign(landed, { g: 2.3, word: 'hard', limit: { ...landed.limit!, g: 2.2, general: false } });
  assert.equal(why(d, d.landing!, 'touchdown'), '2.30 G, hard. Up to 1.5 G gets full marks, from 2.2 G there are none.');
  Object.assign(landed, { g: null, word: null, limit: null });
  part.missing = ['g'];
  assert.equal(why(d, d.landing!, 'touchdown'), "150 ft/min. Anywhere from 100 to 300 ft/min gets full marks. wayPoint doesn't know the G.");
  Object.assign(part, { points: null, reason: 'touchdownUnseen', missing: [] });
  assert.equal(why(d, d.landing!, 'touchdown'), "wayPoint didn't see the touchdown.");
});

test('the two parts for the place say about where it is only about, and their limits are the core\'s', () => {
  const d = scored(), told = (key: string, value: number) => { d.metrics[key] = { value, unit: 'ft', confidence: 'computed', reason: null }; };
  for (const id of ['aiming', 'centreline']) Object.assign(d.landing!.parts.find((p) => p.id === id)!, { points: 10, reason: null });
  told('landing.point', 1400); told('landing.centreline', -20); told('landing.exact', 0);
  assert.equal(why(d, d.landing!, 'aiming'), 'About 1,400 ft past the threshold. From 1,000 to 2,000 ft gets full marks, with 150 ft of room because the place is worked out.');
  assert.equal(why(d, d.landing!, 'centreline'), 'About 20 ft left of the centreline. Up to 15 ft gets full marks, with 15 ft of room because the place is worked out.');
  told('landing.point', -200); told('landing.centreline', 0);
  assert.match(why(d, d.landing!, 'aiming'), /^About 200 ft before the threshold\./);
  assert.match(why(d, d.landing!, 'centreline'), /^About on the centreline\./);
  told('landing.exact', 1); told('landing.centreline', 40);
  assert.equal(why(d, d.landing!, 'aiming'), '200 ft before the threshold. From 1,000 to 2,000 ft gets full marks.');
  assert.equal(why(d, d.landing!, 'centreline'), '40 ft right of the centreline. Up to 15 ft gets full marks.');
  d.limits!.place.aimingFullFrom = 900;
  const { method } = scorePanel(d, d.landing!).measure;
  assert.match(method, /from 900 to 2,000 ft past the threshold, then evenly down to none at 500 and 3,500 ft\. The centreline gets full marks up to 15 ft off it, then evenly down to none at 60 ft\./);
  assert.match(method, /150 ft of room past the threshold and 15 ft beside the centreline\. Both count only for flights from 1\.0\.16 on\./);
});

test('a gate that fails on something else names it, speed first', () => {
  const d = scored();
  const failing = (...ids: string[]) => {
    for (const check of d.gates[0].checks) check.ok = !ids.includes(check.id);
    return why(d, d.landing!, 'stable');
  };
  d.metrics['gate1000.sink'].value = 1200;
  assert.match(failing('sink'), /At 1,000 ft the sink rate was 1,200 ft\/min\.$/);
  assert.match(failing('sinkSteady'), /the sink rate was still changing\.$/);
  assert.match(failing('flaps'), /the flaps or gear were not set yet\.$/);
  assert.match(failing('path'), /the glide path was off\.$/);
  assert.match(failing('path', 'speed'), /the speed was still coming back\.$/);
  d.metrics['gate1000.localiser'].value = 0.8;
  assert.match(failing('path'), /At 1,000 ft the localiser was off\.$/);
  d.metrics['gate1000.glideSlope'].value = -0.8;
  assert.match(failing('path'), /the glide path and localiser were off\.$/);
  d.metrics['gate1000.speedChange'].value = 0;
  assert.match(failing('speed'), /the speed was not steady\.$/);
});

test('on time says that the go-around is not in it', () => {
  const d = scored();
  const onTime = d.flight!.parts.find((p) => p.id === 'onTime')!;
  Object.assign(onTime, { points: 15, reason: null, missing: [] });
  d.metrics['flight.offBlocksLate'] = { ...d.metrics['flight.airTime'], value: 0 };
  d.metrics['flight.onBlocksLate'] = { ...d.metrics['flight.airTime'], value: 3 };
  assert.equal(why(d, d.flight!, 'onTime'), 'Off blocks on time, on blocks 3 min late.');
  d.metrics['flight.goAroundTime'].value = 12;
  assert.equal(why(d, d.flight!, 'onTime'), "Off blocks on time, on blocks 3 min late. The go-around's 12 min are not counted.");
  d.metrics['flight.onBlocksLate'].value = null;
  onTime.missing = ['onBlocks'];
  assert.equal(why(d, d.flight!, 'onTime'), "Off blocks on time. wayPoint doesn't know the time on blocks.");
});

test('a short window says what was short, and nothing measured promises no number', () => {
  assert.equal(REASON_WORDS.windowShort, 'Too little time between this height and 100 ft.');
  const d = loadDebrief('first');
  assert.equal(scorePanel(d, d.flight!).sub, 'Scored on its own. The landing is not counted again here.');
  d.landing!.state = 'none';
  assert.equal(scorePanel(d, d.landing!).sub, '');
});

test('flew the plan, air time and go-arounds', () => {
  const d = scored();
  d.metrics['flight.topOfClimb'].value = d.metrics['flight.topOfClimbPlan'].value! - 1.2;
  d.metrics['flight.topOfDescent'].value = d.metrics['flight.topOfDescentPlan'].value! + 1.5;
  d.metrics['flight.level'].value = 27000;
  assert.equal(why(d, d.flight!, 'plan'),
    'FL270, planned FL250. Top of climb 1 min quicker, top of descent 1 min later, counted from take-off.');
  d.flight!.parts[0].missing = ['levels'];
  d.metrics['flight.level'].value = null;
  assert.equal(why(d, d.flight!, 'plan'),
    "Top of climb 1 min quicker, top of descent 1 min later, counted from take-off. wayPoint doesn't know the levels.");

  d.metrics['flight.airTime'].value = 129;
  d.metrics['flight.airTimePlan'].value = 129;
  d.metrics['flight.tailwind'].value = -30;
  d.metrics['flight.tailwindPlan'].value = -26;
  assert.equal(why(d, d.flight!, 'airTime'), '2 h 09 min, as planned, with 4 kt more headwind than the plan.');
  assert.deepEqual(scorePanel(d, d.flight!).cond, [{ icon: 'wind', text: 'Headwind 30 kt, plan 26 kt' }]);
  d.metrics['flight.goAroundTime'].value = 12;
  d.metrics['approach.goArounds'].value = 1;
  assert.match(why(d, d.flight!, 'airTime'), /The go-around's 12 min are not counted\.$/);
  const landing = scorePanel(d, d.landing!);
  assert.equal(landing.sub, 'Only the final approach is scored. A go-around never lowers a score.');
  assert.deepEqual(landing.cond.at(-1), { icon: 'refresh', text: '1 go-around, not scored' });
});

test('the verdicts say what was looked at, and why where they can\'t', () => {
  const d = scored();
  const [high, low] = verdicts(d);
  assert.deepEqual([high.heading, high.stable, low.heading, low.stable], ['1,000 ft: not yet stable', false, '500 ft: stable', true]);
  assert.deepEqual(high.rows.map((r) => [r.name, r.off]), [['Speed', true], ['Sink rate', false], ['Configuration', false], ['Path', false]]);
  assert.equal(high.rows[0].text, '150 kt, still slowing: down 9 kt');
  assert.equal(low.rows[0].text, '136 kt, steady within 0 kt');
  assert.equal(low.rows[1].text, '742 ft/min, steady');
  assert.equal(low.rows[2].text, 'Flaps set, gear down');
  assert.equal(low.rows[3].text, 'On the glide path');

  for (const gate of d.gates) {
    gate.stable = null;
    gate.reason = 'gap';
    gate.checks = gate.checks.map((c) => ({ ...c, ok: null, reason: c.id === 'path' ? 'noGlideSlope' : 'gap' }));
  }
  const [unknown] = verdicts(d);
  assert.equal(unknown.heading, "1,000 ft: not judged");
  assert.equal(unknown.rows[0].text, "Can't tell: the recording has a gap");
  assert.equal(unknown.rows[3].text, "Against the path: can't tell. No glide path signal was received.");
});

test('the path row says above or below the glide path', () => {
  const d = scored();
  d.gates[0].checks.find((c) => c.id === 'path')!.ok = false;
  d.metrics['gate1000.glideSlope'].value = 0.8;
  assert.equal(verdicts(d)[0].rows[3].text, 'Below the glide path');
  d.metrics['gate1000.glideSlope'].value = -0.8;
  d.metrics['gate1000.localiser'].value = 0.9;
  assert.equal(verdicts(d)[0].rows[3].text, 'Above the glide path, off the localiser');
});

test('every note reads as the plan words it', () => {
  assert.deepEqual(NOTES.map((n) => [noteText(n).line, noteText(n).history].filter(Boolean).join(' | ')), [
    'A go-around is a good decision, not a failure. The second approach was stable at 1,000 ft.',
    'A go-around is a good decision, not a failure. The last approach was stable at 1,000 ft.',
    'A go-around is a good decision, not a failure.',
    'Stable at both gates.',
    'Stable at both gates again. Five in a row now.',
    'Stable at both gates again. Ten in a row now.',
    'A tidy landing at 150 ft/min, inside the healthy band.',
    'A tidy landing at 150 ft/min, inside the healthy band. | That is 5 landings in a row inside your healthy band.',
    'A tidy landing at 150 ft/min, inside the healthy band. | Your last 10 landings were all inside your healthy band.',
    "Tonight's approach was fast until 500 ft. Next time, try slowing a little earlier, before the glide path. | From tonight's approach alone: there is no history to compare with yet.",
    "Tonight's approach was still slowing at 500 ft. Next time, try slowing a little earlier, before the glide path. | From tonight's approach alone.",
    "Tonight's approach was fast until 500 ft. Next time, try slowing a little earlier, before the glide path. | You were stable by 1,000 ft on 4 of your last 5 approaches.",
    "Tonight's approach was fast until 500 ft. Next time, try slowing a little earlier, before the glide path.",
    'Top of descent came 3 min later than the plan. Next time, try starting down at the planned point.',
  ]);
  assert.deepEqual([noteText(NOTES[0]).kicker, noteText(NOTES[0]).icon, noteText(NOTES.at(-1)!).kicker, noteText(NOTES.at(-1)!).icon],
    ['Went well', 'star', 'One thing to try', 'target']);
});

test('the touchdown line', () => {
  const d = scored();
  const say = (rate: number | null) => {
    d.figures.touchdown!.rateFpm = rate;
    d.metrics['landing.rate'].value = rate;
    const line = touchdownSay(d);
    return line && `${line.strong}${line.rest}`;
  };
  assert.equal(say(150), 'Inside the healthy band, 100 to 300 ft/min. Anywhere in the band is fine; softer is not better.');
  for (const word of ['firm', 'hard'] as const) {
    d.figures.touchdown!.word = word;
    assert.equal(say(150), 'Inside the healthy band, 100 to 300 ft/min.');
  }
  assert.equal(say(420), 'Above the healthy band of 100 to 300 ft/min.');
  assert.equal(say(60), 'Softer than the healthy band of 100 to 300 ft/min. Softer is not better.');
  assert.equal(say(null), null);
  // The figure stays where the landing can't be judged; no verdict stands under it.
  for (const reason of ['simRate', 'gap', 'slew'] as const) {
    d.figures.touchdown!.rateFpm = 150;
    Object.assign(d.metrics['landing.rate'], { value: null, reason });
    assert.equal(touchdownSay(d), null);
  }
});

test('the first flight\'s milestones are only those proven', () => {
  const d = loadDebrief('first');
  const bare = firstFlight(d)!;
  assert.equal(bare.sub, 'Your own history starts here.');
  assert.deepEqual(bare.lines.map((l) => l.name), ['First flight in your logbook', 'First flight on the XTWN', 'Trends after 5 flights']);
  d.first = { landedAt: 'XEXB', registration: null, connected: true };
  d.plan = { ...scored().plan!, callsign: 'XMP123' };
  const full = firstFlight(d)!;
  assert.equal(full.sub, 'Tonight is compared with the plan. Your own history starts here.');
  assert.deepEqual(full.lines.map((l) => [l.name, l.when]), [
    ['First flight in your logbook', 'Tonight, 44 min block'],
    ['First landing at XEXB', '10:44Z'],
    ['First flight on the XTWN', 'Tonight'],
    ['First flight on VATSIM with wayPoint', 'As XMP123'],
    ['Trends after 5 flights', 'Your notes then compare with your own flights'],
  ]);
  assert.equal(firstFlight(scored()), null);
});

test('every reason, part and missing thing has words, and none scolds', () => {
  const d = scored();
  const words = [
    ...Object.values(REASON_WORDS), ...Object.values(PART_NAMES), ...Object.values(MISSING_WORDS),
    ...NOTES.flatMap((n) => [noteText(n).line, noteText(n).history ?? '']),
    ...[d, loadDebrief('first'), loadDebrief('example'), loadDebrief('cant-tell')].flatMap((x) =>
      [x.landing!, x.flight!].flatMap((s) => {
        const p = scorePanel(x, s);
        return [p.sub, p.number, p.from, p.measure.method, ...p.cond.map((c) => c.text), ...p.parts.flatMap((part) => [part.name, part.why])];
      }).concat(verdicts(x).flatMap((v) => [v.heading, ...v.rows.map((r) => r.text)]))),
  ];
  for (const line of words) {
    assert.equal(typeof line, 'string');
    assert.doesNotMatch(line.replace('not a failure', ''), /\b(bad|poor|fail(ed|ure)?|butter|hard|unstable|airline)\b|!|undefined|null|NaN/i, line);
  }
  assert.deepEqual([1, 2, 3, 4, 11, 21].map(ordinal), ['first', 'second', 'third', '4th', '11th', '21st']);
});
