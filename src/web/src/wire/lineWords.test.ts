// The words of the new pages: every text of stage/ and pages/ keeps the rules of design-system/line/wording.md and stands in the
// copy inventory (design-system/line/copy), what a stage draws stands there too, a sentence with a name in it reads as today under the
// shipped catalogue, and what can't be read has its short sign and never a figure.
import assert from 'node:assert/strict';
import { readdirSync, writeFileSync } from 'node:fs';
import { test } from 'node:test';
import { warningSay } from '../brief.ts';
import { UNTIL_TOLD } from '../oldNames.ts';
import { netWords } from '../stage/net.ts';
import { stageModel, type StageModel } from '../stage/model.ts';
import type { Page } from '../stage/values.ts';
import type { Snapshot, Value } from '../state.ts';
import { UNTOLD, wordFaults } from '../testing/banned.ts';
import { appCopies, bare, besidePages, componentWords, copyFrom, inventory, jobIn, newSources, saidBy, saidIn, stages, wrongWords, type Copy, type Files } from '../testing/copy.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { awayOthers, awayViews } from '../testing/awayViews.ts';
import { answers, file, pageFiles } from '../testing/wire.ts';
import { learn } from '../tools.ts';
import { live } from './select.ts';
import { activities } from './activities.ts';
import { calledFor, say } from './names.ts';
import type { ValueRow } from './rows.ts';
import { valueRow, values, type ValueId } from './values/index.ts';

const guide = file('design-system/line/wording.md');

// The sentences of the sources beside the pages (src/brief.ts) are listed by a run, and the difference is read:
//   UPDATE_COPY=1 node --test src/wire/lineWords.test.ts
if (process.env.UPDATE_COPY) for (const [name, list] of appCopies(besidePages(), inventory())) writeFileSync(new URL(`../../../../design-system/line/copy/app/${name}.json`, import.meta.url), `[\n${list.map((e) => `  ${JSON.stringify(e)}`).join(',\n')}\n]\n`);

test('the new pages keep the rules, and their sentences are those of the copy inventory', () => {
  const sources = newSources();
  assert.ok(sources.length > 9, `${sources.length} files`);
  assert.ok(sources.filter(([path]) => !path.endsWith('.css')).flatMap(([path, text]) => saidIn(path, text)).length > 40);
  assert.deepEqual(wrongWords(sources, inventory()), []);
});

interface Source { in: string; at: string; value: string; says: string[] }
const OF_INSIGHTS = /^(stage\/(insights\/|logbook\.ts|history\.ts)|app\/insights)/, SOURCES = 'tests/fixtures/pin/insights-sentences.json';
// A new sentence is listed by a run without its value, and the test fails until one is named:
//   UPDATE_SOURCES=1 node --test src/wire/lineWords.test.ts
if (process.env.UPDATE_SOURCES) {
  const was = JSON.parse(file(SOURCES)) as Source[];
  const now = newSources().filter(([path]) => OF_INSIGHTS.test(path)).flatMap(([path, text]) => saidBy(path, text).flatMap(({ at, says }): Source[] => {
    const own = was.filter((l) => l.in === path && l.at === at).map((l) => ({ ...l, says: l.says.filter((x) => says.includes(x)) })), more = says.filter((x) => !own.some((l) => l.says.includes(x)));
    return [...own.filter((l) => l.says.length), ...(more.length ? [{ in: path, at, value: '', says: more }] : [])];
  }));
  writeFileSync(new URL(`../../../../${SOURCES}`, import.meta.url), `[\n${now.map((l) => `  ${JSON.stringify(l)}`).join(',\n')}\n]\n`);
}
const kept = JSON.parse(file(SOURCES)) as Source[], rows: Record<string, ValueRow> = values;
/** What is wrong between the sentences of the insights and the list of the values they come from. */
function sourceFaults(files: Files, list: Source[]): string[] {
  const said = files.filter(([path]) => OF_INSIGHTS.test(path)).flatMap(([path, text]) => saidBy(path, text).flatMap(({ at, says }) => says.map((s) => `${path} ${at}: ${s}`)));
  const listed = list.flatMap((l) => l.says.map((s) => `${l.in} ${l.at}: ${s}`)), has = new Set(listed), now = new Set(said);
  return [
    ...said.filter((s) => !has.has(s)).map((s) => `no value: ${s}`), ...listed.filter((s) => !now.has(s)).map((s) => `not said any more: ${s}`),
    ...list.filter((l) => { const row = rows[l.value]; return !row || !(row.reads.length || row.page) || (l.in.startsWith('stage/') && !row.shape.includes(l.in)); }).map((l) => `${l.in} ${l.at}: ${l.value} doesn't come through it`),
  ];
}

test('risk 2: every sentence of the insights has a value it comes from', () => {
  const files = newSources();
  assert.ok(kept.flatMap((l) => l.says).length > 1500);
  assert.deepEqual(sourceFaults(files, kept), [], 'run UPDATE_SOURCES=1 node --test src/wire/lineWords.test.ts, then name the value of each new sentence in the list');
  const more = (path: string, code: string): Files => files.map(([p, text]) => [p, p === path ? text + code : text]), you = 'stage/insights/you.ts';
  assert.deepEqual(sourceFaults(more(you, "\nexport const planted = 'You are softer than most pilots.';"), kept), [`no value: ${you} planted: You are softer than most pilots.`]);
  assert.deepEqual(sourceFaults(files.map(([p, text]) => [p, p === you ? text.replace("const LOGBOOK = 'Hours", "const LOGBOOK = 'Nobody knows. Hours") : text]), kept).length, 2);
  assert.deepEqual(sourceFaults(files, kept.map((l, i) => (i ? l : { ...l, value: 'log.rows' }))).length, 1);
});

/** Any word of pilots but the pilot's own, or of being better than somebody. */
const PILOTS = /\bpilots\b|\b(most|other|average|typical|any|every) pilot\b|\b(better|worse) than (?!good:)|\bthan (most|others|anyone|everyone|(the )?average|the rest of)\b|\b(above|below|over|under) the average\b|\bcrowd\b|\bcommunity\b(?! folder)|\bnobody\b.*\bthan\b|\bpercentile\b|\b(top|best) \d+ ?%/i;
const PROMISE = /never compared with (other pilots|the airline's points or with other pilots)/i;
const ofPilots = (files: Files) => files.flatMap(([path, text]) => saidIn(path, text).filter((s) => PILOTS.test(s.text.replace(PROMISE, ''))).map((s) => `${path}: ${s.text}`));

test('risk 3: no sentence of the pages compares the pilot with other pilots', () => {
  const files = newSources();
  assert.equal(files.flatMap(([path, text]) => saidIn(path, text)).filter((s) => PROMISE.test(s.text)).length, 2);
  assert.deepEqual(ofPilots(files), []);
  const planted = ['You are softer than most pilots.', 'Other pilots land harder.', 'The average pilot needs longer.', 'Better than last year.', 'Steadier than others.', 'Softer than 8 in 10 of the crowd.', 'Above the average.', 'Most of the community lands firmer.', 'Nobody lands softer than you.'];
  assert.equal(ofPilots([['stage/insights/planted.ts', `export const a = ${JSON.stringify(planted)};`]]).length, planted.length);
});

/** A place among others, a run that is over, and what is made to be passed on. */
const COMPARED = /\bother pilots?\b|\bstreaks?\b|\bbroken?\b|\bshar(e|ed|ing)\b|\brank(ed|ing)?\b/i, NEVER = 'Never compared with other pilots';
const comparing = (files: Files) => files.flatMap(([path, text]) => saidIn(path, text).filter((s) => COMPARED.test(s.text.replace(NEVER, ''))).map((s) => `${path}: ${s.text}`));

test('risk 3: no sentence of the insights speaks of other pilots, of a broken run or of sharing', () => {
  const book = newSources().filter(([path]) => /^(stage\/(insights\/|logbook\.ts|history\.ts)|pages\/logbook\/|app\/insights)/.test(path));
  assert.ok(book.length > 80, `${book.length} files`);
  assert.ok(book.some(([path, text]) => saidIn(path, text).some((s) => s.text.includes(NEVER))));
  assert.deepEqual(comparing(book), []);
  assert.equal(comparing([['stage/insights/planted.ts', "export const a = 'Better than most other pilots.', b = 'You broke your run of 8.', c = 'Share this flight.';"]]).length, 3);
});

test('a component has no words of its own, and the scenes of the gallery stay outside', () => {
  const files = pageFiles('ui/');
  assert.ok(files.some(([path]) => /^ui\/base\//.test(path)) && files.some(([path]) => path.startsWith('ui/gallery/')));
  assert.deepEqual(componentWords(files), []);
  const planted = "export const A = () => <button aria-label=\"close\">Step away</button>;";
  assert.equal(componentWords([['ui/base/Planted.tsx', planted]]).length, 2);
  assert.deepEqual(componentWords([['ui/gallery/scenes/Planted.tsx', planted]]), []);
});

test('the steps of the actions keep the rules too', () => {
  for (const row of Object.values(activities)) for (const { name } of row.steps) assert.deepEqual(wordFaults(name), [], name);
});

// ---- The names

const entries = () => inventory().flatMap((c) => c.entries);

test('risk 13: every sentence with a name in it reads as today under the shipped catalogue', () => {
  learn(wholeCatalogue());
  const named = entries().filter((e) => jobIn(e.says));
  assert.ok(named.length >= 3);
  // What is filled in beside the name stands in both.
  for (const e of named) assert.equal(bare(say(e.says)), bare(e.reads!));
  // Held here as well, so that a changed inventory alone can't change them.
  assert.deepEqual(Object.values(netWords).filter(jobIn).map((s) => [s, say(s)]), [['{network}?', 'VATSIM?'], ['On {network}', 'On VATSIM'], ['{network} lost', 'VATSIM lost']]);
});

test('the jobs of the shipped catalogue have the names of today', () => {
  learn(wholeCatalogue());
  assert.deepEqual({ airline: calledFor('airline'), planner: calledFor('planner'), network: calledFor('network'), client: calledFor('client') }, UNTIL_TOLD);
});

/** Every text of the maps that has a place for a name. */
const open = (value: unknown): string[] => (typeof value === 'string' ? (/\{\w+\}/.test(value) ? [value] : [])
  : value && typeof value === 'object' ? Object.values(value).flatMap(open) : []);

test('every sentence of the maps with a name in it is in the inventory', () => {
  const said = [...new Set([...open(values), ...open(netWords)])];
  assert.ok(said.length > 0);
  assert.deepEqual(said.filter((s) => !entries().some((e) => e.says === s)), []);
});

// ---- What is drawn

const here: Page = { lost: false }, gone: Page = { lost: true };
type Built = Extract<StageModel, { built: true }>;
/** A step of Dispatch goes over any stage: its words are in a file of their own. What the core says itself, as the line of an ask or of the brief, is no text of the pages. */
const coreSays = (s: Snapshot): string => JSON.stringify([(s.flight?.brief?.lines ?? []).map((l) => `${l.before ?? ''}${l.strong ?? ''}${l.text}`), s.flight?.asks, s.flight?.planRead, s.flight?.filing, s.pegasus, live.trackerIdle(s)]).toLowerCase();
const ofCore = (text: string, s: Snapshot, listed: (one: string) => boolean) => text.split(/(?<=\.) /).every((one) => listed(one) || coreSays(s).includes(JSON.stringify(one.replace(/\.$/, '')).slice(1, -1).toLowerCase()));
/** Every word of a drawing, those too that come from a file of today. A figure without a word is none. */
const drawn = (m: Built): string[] => [
  m.sentence?.text, m.sentence?.second, ...(m.step ? [...m.step.steps.filter((x) => !x.app).map((x) => x.name), ...m.step.ways.map((w) => w.label), ...m.step.copies.map((c) => c.name),
    ...(m.step.questions ?? []).flatMap((q) => [q.sentence.text, q.sentence.second, q.sentence.tag, q.filled?.label, q.quiet?.label, ...q.ways.map((w) => w.label), ...q.copies.map((c) => c.name)])] : []), m.sentence?.tag, m.net.text,
  m.atc?.value.sign, /^.*, next$|(?<=, ).*$/.exec(m.atc?.next?.text ?? '')?.[0], m.clear?.label, ...m.ways.menu.flatMap((w) => [w.text, w.opens]), ...m.ways.outs.map((w) => w.text),
  ...m.values.flatMap((v) => [v.label, v.unit, v.sign, v.tag?.text, v.under?.text, /\p{Ll}{3}/u.test(v.figure ?? '') ? v.figure : null]),
  ...[m.buttons.filled, m.buttons.quiet, m.buttons.link].map((b) => b?.label),
  ...m.line.nodes.flatMap((n) => [n.label, n.note]), ...m.line.stretches.map((s) => s.label), ...m.line.marks.map((k) => k.label),
  ...(m.activity?.steps.map((s) => s.name) ?? []),
].filter((t): t is string => /\p{L}/u.test(t ?? ''));

/** An entry as a pattern: what is filled in may be anything that is there. */
const patterns = new Map<string, RegExp>();
const pattern = (says: string): RegExp => {
  const said = say(says), kept = patterns.get(said) ?? new RegExp(`^${said.split(/\{\w*\}/).map((part) => part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('.+?')}$`);
  patterns.set(said, kept);
  return kept;
};
const unlisted = (m: Built, copies: Copy[], s?: Snapshot): string[] => {
  const there = copies.filter((c) => c.folder === 'stage' && (c.name === m.stage || c.name === 'shared' || ['dispatch', 'stepNote', 'away', 'starting'].includes(c.name))).flatMap((c) => c.entries.flatMap((e) => [e.says, ...e.says.split(/(?<=\.) /).filter((one) => !one.includes('{'))].map(pattern)));
  // The last line of a stop is the name of the program.
  const names = Object.values(UNTIL_TOLD) as string[], listed = (text: string) => there.some((p) => p.test(text));
  return drawn(m).filter((text) => !names.includes(text) && !listed(text) && !(s && ofCore(text, s, listed)));
};

const builtAnswers = (): [string, Snapshot][] => answers().live.map(([name, s]): [string, Snapshot] => [name, s as Snapshot]).filter(([, s]) => stageModel(s, here).built);
const set = (s: Snapshot, name: string, change: Partial<Value>) => Object.assign((s.values as unknown as Record<string, Value>)[name], change);

test('what a stage draws is in its own file of the inventory or in the shared one, also what a file of today says', () => {
  learn(wholeCatalogue());
  const changes: ((s: Snapshot) => void)[] = [
    () => {}, (s) => { s.flight!.place = null; }, (s) => { s.flight!.altimeter = undefined; }, (s) => { s.flight!.network = null; }, (s) => set(s, 'groundSpeed', { state: 'stale' }),
    (s) => { if (s.flight!.place && 'todNm' in s.flight!.place) Object.assign(s.flight!.place, { todNm: null, todMinutes: null, todAbout: null, toGoNm: 60 }); },
    (s) => { if (s.flight!.warning) s.flight!.warning.kind = 'storms'; }, (s) => { if (s.flight!.warning) s.flight!.warning.fromNm = -4; },
  ];
  const all = inventory();
  let seen = 0;
  for (const [name, answer] of builtAnswers()) for (const change of changes) for (const page of [here, gone]) {
    const s = structuredClone(answer);
    change(s);
    const m = stageModel(s, page);
    if (!m.built) continue;
    seen++;
    assert.deepEqual(unlisted(m, all, s), [], name);
  }
  for (const [name, view] of Object.entries({ ...awayViews, ...awayOthers })) {
    // What the core says itself is no text of the pages.
    const m = stageModel(view()[0], here) as Built, core = JSON.stringify([view()[0].flight!.away, view()[0].flight!.atc, view()[0].flight!.messages]);
    assert.deepEqual(unlisted(m, all, view()[0]).filter((text) => !core.includes(JSON.stringify(text).slice(1, -1))), [], name);
  }
  assert.ok(seen >= 40, `${seen}`);

  const m = stageModel(load('vatsim-cruise'), here) as Built, stand = stageModel(load('plan-loading'), here) as Built;
  assert.deepEqual(unlisted(m, all.map((c) => ({ ...c, entries: c.entries.filter((e) => e.says !== 'turbulence') }))), ['turbulence'], 'one that is missing is found');
  assert.ok(unlisted(stand, all.map((c) => (c.name === 'prepare' ? { ...c, name: 'climb' } : c))).length > 5, "another stage's file does not count");
});

test('the warning ahead says what the inventory has, and nothing of that is left over', () => {
  const said = (['turbulence', 'storms'] as const).flatMap((kind) => [null, 'XAAAC'].flatMap((near) => [-4, 40].flatMap((fromNm) =>
    [null, 420].map((gs) => warningSay({ kind, near, fromNm, toNm: 90, text: '' }, gs)))));
  const listed = inventory().find((c) => c.folder === 'stage' && c.name === 'shared')!.entries.filter((e) => e.from === 'brief.ts' && e.says.endsWith('.'));
  // The narrower entries first: "near {place}." would take a sentence with minutes too.
  const byLength = listed.map((e) => e.says).sort((a, b) => b.length - a.length), used = new Set(said.map((text) => byLength.find((says) => pattern(says).test(text)) ?? `? ${text}`));
  assert.deepEqual([...used].sort(), [...byLength].sort());
});

// ---- Risk 1: what can't be read

/** The row of the guide's table for a value, its short sign alone. */
const signOf = (what: string): string => {
  const then = guide.split('\n').find((l) => l.startsWith(`| ${what} |`))?.split(' | ')[1];
  const sign = /^"([^"]+)"/.exec(then ?? '')?.[1];
  assert.ok(sign, `the guide has a sign for: ${what}`);
  return sign!;
};
/** The five that keep a sign, with their rows of the map. `sign`: as the map has it, with the label where that stands before it. */
const signed: { what: string; rows: ValueId[]; sign: string; drawnBy?: (m: Built) => { shown: string; figure: string | null } }[] = [
  { what: 'Fuel', rows: ['air.fuel'], sign: 'Fuel, no reading', drawnBy: (m) => { const v = m.values.find((x) => x.wire === 'air.fuel'); return { shown: v?.sign ?? '', figure: v?.figure ?? null }; } },
  { what: 'Altimeter setting, also one that does not follow the aircraft', rows: ['air.alt', 'txo.alt'], sign: 'not read', drawnBy: (m) => { const v = m.values.find((x) => x.wire === 'txo.alt'); return { shown: v ? v.sign ?? '' : m.values.find((x) => x.wire === 'air.level')?.tag?.text ?? '', figure: v?.figure ?? null }; } },
  { what: 'ATC that is not read', rows: ['atc.here', 'atc.row'], sign: 'No connection to {network}', drawnBy: (m) => ({ shown: m.atc?.value.sign ?? '', figure: m.atc?.value.figure ?? null }) },
  { what: 'Network state', rows: ['head.net'], sign: '{network}?', drawnBy: (m) => ({ shown: m.net.text, figure: null }) },
  { what: 'Squawk, while it is checked', rows: ['away.squawk'], sign: 'Squawk: ask ATC', drawnBy: (m) => { const v = m.values.find((x) => x.wire === 'away.squawk'); return { shown: v?.sign ? `${v.label}: ${v.sign}` : '', figure: v?.figure ?? null }; } },
];
/** What is wrong with what stands there while the value can't be read. */
const signFault = (sign: string, { shown, figure }: { shown: string; figure: string | null }): string | null =>
  figure !== null ? `a figure: ${figure}` : /\d/.test(shown) ? `a number: ${shown}` : shown !== say(sign) ? `not its sign: ${shown}` : null;

test('risk 1: the guide, the map and the short signs are one', () => {
  for (const { what, rows, sign } of signed) {
    assert.ok(sign.endsWith(signOf(what)), what);
    for (const row of rows) assert.deepEqual(valueRow(row).missing, { sign }, row);
  }
});

test('risk 1: a sample that shows a figure, a claim or can\'t tell for an unread value fails, and the sign passes', () => {
  learn(wholeCatalogue());
  const samples: Record<string, string[]> = {
    Fuel: ['0 kg', '5,400', 'about 5,400 kg', ''], 'Altimeter setting, also one that does not follow the aircraft': ['STD', 'QNH 1013', '1013 hPa', ''], 'ATC that is not read': ['126.700', 'No ATC', 'XEXA_CTR', ''],
    'Network state': ['On VATSIM', 'Offline', 'Not online yet', ''], 'Squawk, while it is checked': ['7000', 'Squawk 2000', '0000', ''],
  };
  for (const { what } of signed) {
    const sign = signOf(what);
    assert.equal(signFault(sign, { shown: say(sign), figure: null }), null, what);
    for (const shown of [...samples[what], "can't tell"]) assert.ok(signFault(sign, { shown, figure: null }), `${what}: ${shown}`);
    assert.ok(signFault(sign, { shown: say(sign), figure: '5,400' }), what);
  }
});

test('risk 1: fuel, altimeter, ATC and network of a stage: unread they have their sign and no figure, read they don\'t', () => {
  learn(wholeCatalogue());
  // A figure is left in what the core marks unread: it must not come through.
  const unread: Record<string, ((s: Snapshot) => void)[]> = {
    Fuel: [(s) => { s.flight!.place = null; }, (s) => { s.flight!.place = { cantTell: 'The plan has no route to place the aircraft on.' }; },
      (s) => { if (s.flight!.place) Object.assign(s.flight!.place, { planFuelHereKg: null }); set(s, 'fuel', { state: 'unavailable', value: 77777 }); }],
    'Altimeter setting, also one that does not follow the aircraft': [(s) => { s.flight!.altimeter = undefined; }, (s) => { s.sim.state = 'paused'; }],
    'ATC that is not read': [(s) => { s.flight!.network = null; }, (s) => { if (s.flight!.network) s.flight!.network.state = 'unknown'; }],
    'Network state': [(s) => { s.flight!.network = null; }, (s) => { if (s.flight!.network) s.flight!.network.state = 'unknown'; }],
    'Squawk, while it is checked': [(s) => { s.flight!.away!.squawk = null; }],
  };
  let seen = 0;
  for (const { what, drawnBy } of signed) if (drawnBy) for (const [name, answer] of [...builtAnswers(), ['back from a time away', awayViews.back()[0]] as [string, Snapshot]]) {
    const before = drawnBy(stageModel(answer, here) as Built);
    // One that this flight does not have: the fuel of a free flight, the network of an offline one. That the client connects is told by the client.
    if (before.shown === '' && before.figure === null || before.shown === 'Offline' || before.shown === netWords.connecting) continue;
    // During a time away the core's step says whether the pilot is connected.
    if (what === 'Network state' && answer.flight!.away) continue;
    // The core itself says that it does not know this one: the sign is right.
    const { altimeter, atc, network } = answer.flight!, unknown = { 'Altimeter setting, also one that does not follow the aircraft': !altimeter, 'ATC that is not read': network?.state === 'unknown' || atc?.spans[0]?.kind === 'unknown', 'Network state': network?.state === 'unknown' }[what];
    if (unknown && signFault(signOf(what), before) === null) continue;
    assert.ok(signFault(signOf(what), before), `${name}: ${what} is read there`);
    for (const change of unread[what]) {
      const s = structuredClone(answer);
      change(s);
      const m = stageModel(s, here);
      assert.ok(m.built, name);
      assert.equal(signFault(signOf(what), drawnBy(m as Built)), null, `${name}: ${what}`);
      assert.doesNotMatch(JSON.stringify(m), /77,?777/);
      seen++;
    }
  }
  assert.ok(seen >= 12, `${seen}`);
});

test('risk 1: the squawk is on samples only until a stage draws it', () => {
  // The task that draws one takes `until` from its row. Then its `drawnBy` belongs above, with the ways it can't be read.
  for (const { what, rows, drawnBy } of signed) if (!drawnBy) for (const row of rows) assert.ok(valueRow(row).until, `${what}: ${row} is drawn now, so it is tried against the stage too`);
});

// ---- Risk 2: too loose, too strict

const one = (path: string, text: string, copies: Copy[] = [], old?: (path: string) => string) => wrongWords([[path, text]] as Files, copies, old);
const listing = (path: string, ...list: unknown[]) => copyFrom(path, JSON.stringify(list));

test('risk 2: the words that fail, and those that pass', () => {
  const fails: [fault: string, ...texts: string[]][] = [
    ['capitals as style', 'YOUR TURN', 'Fuel LOW', 'STD NOW', 'Open the APP'], ['a capital inside a sentence', 'Step Away', 'Open The Plan', 'Press the Big Button', 'Press Step Away', 'Flight Details', 'Top of Climb', 'File the Plan'],
    ['an emoji', 'Landed 🛬', 'First score of 90 ★', 'Ready ✨', 'Saved ✓'], ['an exclamation mark', 'Landed!'], ['a long dash', 'Fuel – plan', 'Fuel — plan', 'QNH −3'],
    ['filler', 'Welcome to wayPoint', 'Hello Captain', 'Hi Captain, ready?', 'Ready to fly?', 'Ready to take off?', 'Failed.', 'A great circle and a great day.', 'Enjoy the flight.', 'A great landing.', 'Please wait.', 'Processing', 'Processing your request', 'Something went wrong.',
      'Loading…', 'Error', 'Successfully booked.', "Let's go", 'We make the plan.', "Here's the flight.", 'Easily book a flight.'],
    ["can't tell", "Can't tell", "Can't tell if the app runs", "Can't tell: the app is closed.", "can't tell.", "Fuel: can't tell", 'Can’t tell', "{}: can't tell", 'Cannot tell', "Fuel can't tell", "Fuel, can't tell", "Fuel · can't tell", "{network} can't tell"], [UNTOLD, 'The last landing that can be told', 'At 500 ft on all {} that can be told.', 'A chart starts with two flights whose block time can be told.', "Fuel: can't be told.", "The top of climb can't be told.", 'What was met can’t be told: {}', 'Rough air cannot be told', 'Its end could not be told.', 'None of its values can be told.', 'Too few of your last landings can be told.', '{} in your logbook have no block time that can be told.'], ['a sign written as code', "Can&apos;t see ATC"], ["the drawing's example data", 'Turbulence near NISVA'],
  ];
  for (const [fault, ...texts] of fails) for (const text of texts) assert.ok(wordFaults(text).includes(fault), `${fault}: ${text}`);
  const pass = ['Not told apart', 'The last landing wayPoint knows enough about', 'Rough air told once, came without being told.', "wayPoint isn't answering.", 'Sim not connected.', 'No connection to {network}', 'QNH {}', 'plan {} here', 'M .74', 'Level FL250', 'Went well.', 'To try.', 'Soft', 'Good', 'Hi {name}, where do you want to go today?',
    // Names and short forms that the page of today and the drawing have.
    'Add it in Settings, Plugins.', 'Change it in Accounts.', 'Behind the page, in Look', 'Turn on Show tips.', 'Dark or Light', 'Back to Sign in', 'After Step away', 'Swap From and To', 'Most weeks two flights, mostly on Fridays.',
    'Flown in November', '10 Jan', 'Late flaps, until 1 Feb', 'From Dispatch to off blocks', 'You press Start, Complete and Submit yourself.', 'Choose Retry.', 'XEXA Tower', '{} Ground', '{} Nothing is kept until you bring it in.',
    'Example Air has a notice.', 'Any phone on your Wi-Fi', 'Open on GitHub', 'UNICOM 122.800', 'TAF and SIGMET', 'ETA 10:39', 'OK', 'SID and STAR', 'XX-AAA', 'XXAAA', 'Turbulence near XAAAC', 'XA101', 'MSFS 2024 closed.', 'A SELCAL from {}',
    'XEXA_TWR', '{}_APP 119.100', 'Paste them into Details.', 'The plan failed.', '© OpenStreetMap', 'Great circle 104 NM', 'Ready to push back.', "wayPoint doesn't know the top of climb.",
    'Hi, where do you want to go today?', 'No ATC online', 'Landing in {} min. Your turn: Tick the box.', 'Squawk: ask ATC', 'XEXA to XEXB', 'Discuss the status', 'Radar · Charts', 'Not known if the app runs', 'Loading fuel', 'Turn it on in Settings.', 'File Plan pressed', 'Greater than plan'];
  for (const text of pass) assert.deepEqual(wordFaults(text), [], text);
});

test('risk 2: a text is found wherever it is written', () => {
  const found = (text: string, path = 'pages/Planted.tsx') => saidIn(path, text).map((s) => s.text);
  const cases: [source: string, ...said: string[]][] = [
    ["export const a = 'Step away';", 'Step away'], ['export const a = "Fuel";', 'Fuel'], ['export const a = (n: number) => `Landing in ${n} min`;', 'Landing in {} min'], ["export const a = (n: number) => 'Landing in ' + n + ' min';", 'Landing in {} min'],
    ["export const a = (x: boolean) => ({ label: x ? 'here' : 'there' });", 'here', 'there'], ["export const a = { unit: 'kt' };", 'kt'], ["export const a = { x: { deep: ['Not online yet'] } };", 'Not online yet'],
    ['export const A = () => <p>Your turn</p>;', 'Your turn'], ['export const A = () => <p>now</p>;', 'now'], ["export const A = ({ n }: P) => <p className=\"wl-a wl-b\">Landing in {n} min<b>about</b></p>;", 'Landing in {} min', 'about'],
    ["export const A = () => <button aria-label=\"close\" title={'open'}>{'Step away'}</button>;", 'close', 'open', 'Step away'], ["export const A = ({ on }: P) => <p>{on ? 'on' : 'off'}</p>;", 'on', 'off'],
    ['export const A = () => <p>\n  Tick the box\n  on the page.\n</p>;', 'Tick the box on the page.'], ["export const a = b('Open the plan');", 'Open the plan'], ["export const a = 'Fuel' as const;", 'Fuel'], ["export const a = { x: 'Fuel' } satisfies T;", 'Fuel'],
    ["export const a = '🛬';", '🛬'], ["export const A = () => <Row status=\"great\" />;", 'great'], ["export const a = () => { return 'great'; };", 'great'], ["export enum A { x = 'Not known', y = 'great' }", 'Not known', 'great'],
    ["export const a = { name: 'Open the form' };", 'Open the form'], ["export const a = (x = 'Not known') => x;", 'Not known'], ["export default 'Not known';", 'Not known'], ["export const a = { sign: b ?? 'no reading' };", 'no reading'],
  ];
  for (const [source, ...said] of cases) assert.deepEqual(found(source).sort(), said.sort(), source);
  assert.deepEqual(found('{ "a": ["Not known"], "b": "id-of-it" }', 'pages/planted.json'), ['Not known']);
  assert.throws(() => found('export const = ;'), 'a source that can\'t be read is no pass');
});

test('risk 2: an id, a class, a type, an import and what is compared are no sentence', () => {
  for (const source of [
    "import { a } from '../Some Folder/A.ts';", "export type A = 'Step away' | 'Fuel';", "export const a = (x: string) => x === 'Enter';", "export const a = (x: string) => ['Enter', ' '].includes(x) || x.startsWith('FL');",
    "export const f = (x: string) => { switch (x) { case 'Enter': return 1; } };", "export const a = { wire: 'air.togo', state: 'aheadUnknown', icon: 'off-blocks' };", "export const a = 'wl-row wl-row--wide';", 'export const a = (x: string) => `wl-row ${x} wl-a`;',
    'export const A = () => <svg viewBox="0 0 24 24" className="wl-icon"><path d="M0 0L5 5 Z" /></svg>;', "// Step away\nexport const a = 1;", "export const a = o['Some key'];",
  ]) assert.deepEqual(saidIn('pages/Planted.tsx', source), [], source);
});

test('risk 2: a sentence outside the inventory fails, and so does an entry nobody says', () => {
  const says = "export const a = 'Step away';";
  assert.deepEqual(one('stage/cruise.ts', says, [listing('stage/cruise.json', 'Step away')]), []);
  assert.deepEqual(one('stage/cruise.ts', says, [listing('stage/shared.json', 'Step away')]), []);
  assert.deepEqual(one('stage/cruise.ts', says), ['stage/cruise.ts:1: not in the copy inventory: "Step away"']);
  assert.equal(one('stage/cruise.ts', says, [listing('stage/climb.json', 'Step away')]).length, 1, "another stage's file");
  assert.deepEqual(one('stage/buttons.ts', says, [listing('stage/climb.json', 'Step away')]), [], 'a part all stages use');
  assert.deepEqual(one('pages/flows/Row.tsx', says, [listing('pages/flows.json', 'Step away')]), []);
  assert.deepEqual(one('pages/Flows.tsx', says, [listing('pages/flows.json', 'Step away')]), []);
  assert.ok(one('pages/Flows.tsx', says, [listing('stage/cruise.json', 'Step away')]).length >= 1, 'a file of the stages');
  assert.deepEqual(one('stage/cruise.ts', says, [listing('stage/cruise.json', 'Step away', 'Keep flying')]), ['copy/stage/cruise.json: nobody says it any more: "Keep flying"']);
  assert.deepEqual(one('stage/cruise.ts', says, [listing('stage/cruise.json', 'Step away', 'Step away')]), ['copy/stage/cruise.json: twice: "Step away"']);
  assert.ok(one('stage/cruise.ts', says, [listing('stage/cruise.json', 'Step away'), listing('stage/cruize.json')]).includes('copy/stage/cruize.json: there is no such stage'));
  assert.throws(() => copyFrom('design-system/line/copy/cruise.json', '[]'));

  // What is filled in goes by its place, a job by its name.
  const filled = 'export const a = (n: number) => `Landing in ${n} min`;';
  assert.deepEqual(one('stage/cruise.ts', filled, [listing('stage/cruise.json', 'Landing in {minutes} min')]), []);
  const job = "export const a = 'Signed out of {airline}.';";
  assert.deepEqual(one('stage/cruise.ts', job, [listing('stage/cruise.json', { says: 'Signed out of {airline}.', reads: 'Signed out of Example Air.' })]), []);
  assert.ok(one('stage/cruise.ts', job, [listing('stage/cruise.json', { says: 'Signed out of {airline}.' })]).some((w) => w.includes('"reads" stands with a job')));
  assert.ok(one('stage/cruise.ts', job, [listing('stage/cruise.json', 'Signed out of {site}.')]).length >= 2);
  assert.ok(one('stage/cruise.ts', 'export const a = (n: number) => `${n}`;', [listing('stage/cruise.json', '{anything}')]).some((w) => w.includes('no word of its own')), 'an entry that would fit everything');

  // A sentence of a file of today: its words are still there.
  const old = (path: string) => { assert.equal(path, 'brief.ts'); return "// ahead\nexport const a = 'Storms near';"; };
  assert.deepEqual(one('stage/cruise.ts', '', [listing('stage/cruise.json', { says: 'Storms near {place}.', from: 'brief.ts' })], old), []);
  assert.equal(one('stage/cruise.ts', '', [listing('stage/cruise.json', { says: 'Storms ahead.', from: 'brief.ts' })], old).length, 1);
  for (const from of ['stage/buttons.ts', 'pages/Flows.tsx', 'ui/Button.tsx']) assert.equal(one('stage/cruise.ts', '', [listing('stage/cruise.json', { says: 'Step away', from })], old).length, 1, from);

  // A sentence of the maps, whole: the real name of a step and a real short sign.
  const maps = (says: string, from: string) => one('stage/cruise.ts', '', [listing('stage/cruise.json', { says, from })]);
  assert.deepEqual([...maps('Read the plan', 'wire/activities.ts'), ...maps('Squawk: ask ATC', 'wire/values/atc.ts'), ...maps('not read', 'wire/values/flying.ts')], []);
  assert.deepEqual(maps('Read a plan', 'wire/activities.ts'), ['copy/stage/cruise.json: wire/activities.ts doesn\'t say it any more: "Read a plan"']);

  // A name one sentence needs is told beside it, in its own file, and counts for that one alone.
  const named = "export const a = 'Look at the Big Map';", other = "export const b = 'Close the Big Map';";
  assert.equal(one('pages/Flows.tsx', named, [listing('pages/flows.json', 'Look at the Big Map')]).length, 2);
  assert.deepEqual(one('pages/Flows.tsx', named, [listing('pages/flows.json', { says: 'Look at the Big Map', names: ['Big Map'] })]), []);
  assert.equal(one('pages/Flows.tsx', named + other, [listing('pages/flows.json', { says: 'Look at the Big Map', names: ['Big Map'] }, 'Close the Big Map')]).length, 2);
  for (const name of ['the', 'Small Map', 'Look at the Big Map']) assert.ok(one('pages/Flows.tsx', named, [listing('pages/flows.json', { says: 'Look at the Big Map', names: ['Big Map', name] })]).some((w) => w.includes('is no name')), name);
});

test('a sentence of a source beside the pages is held both ways too, in the file of that source alone', () => {
  const says = "export const a = (place: string) => `Storms near ${place}.`;", listed = listing('app/brief.json', 'Storms near {place}.');
  assert.deepEqual(one('app/brief.ts', says, [listed]), []);
  assert.deepEqual(one('app/brief.ts', says), ['app/brief.ts:1: not in the copy inventory: "Storms near {}."']);
  assert.ok(one('app/brief.ts', says, [listing('app/report.json', 'Storms near {place}.')]).some((w) => w.includes('not in the copy inventory')), "another source's file");
  assert.ok(one('app/brief.ts', says, [listing('stage/shared.json', 'Storms near {place}.')]).some((w) => w.includes('not in the copy inventory')), 'a file of the stages');
  assert.deepEqual(one('app/brief.ts', says, [listing('app/brief.json', 'Storms near {place}.', 'Storms ahead.')]), ['copy/app/brief.json: nobody says it any more: "Storms ahead."']);
  assert.ok(one('app/brief.ts', "export const a = 'Storms ahead!';", [listing('app/brief.json', 'Storms ahead!')]).length === 2, 'the words are looked at');
  // The real ones: one sentence taken out of the inventory, and one put in that nobody says.
  const real = besidePages(), all = inventory().filter((c) => c.folder === 'app'), brief = all.find((c) => c.name === 'brief')!;
  assert.ok(real.length > 40 && all.length > 30);
  assert.deepEqual(wrongWords(real, all), []);
  assert.equal(wrongWords(real, all.map((c) => (c === brief ? { ...c, entries: c.entries.slice(1) } : c))).length, 1);
  assert.equal(wrongWords(real, all.map((c) => (c === brief ? { ...c, entries: [...c.entries, { says: 'Keep flying' }] } : c))).length, 1);
  assert.deepEqual(appCopies([['app/brief.ts', says]], [listing('app/brief.json', 'Storms near {point}.', 'Storms ahead.')]).get('brief'), ['Storms near {point}.'], 'a run keeps the names that were given');
});

test('risk 2: a fault in a source, a style or the inventory is found with its place', () => {
  const planted = one('pages/Flows.tsx', "export const A = () => <p>\n  <b>Welcome aboard!</b></p>;", [listing('pages/flows.json', 'Welcome aboard!')]);
  assert.deepEqual(planted.filter((w) => w.startsWith('pages/')), ['pages/Flows.tsx:2: an exclamation mark: "Welcome aboard!"', 'pages/Flows.tsx:2: filler: "Welcome aboard!"']);
  assert.equal(planted.filter((w) => w.startsWith('copy/')).length, 2);
  for (const css of ['.wl-a { text-transform: uppercase; }', '.wl-a { font-variant: small-caps; }', '.wl-a::after { content: "Your turn"; }']) assert.equal(one('pages/flows.css', css).length, 1, css);
  assert.deepEqual(one('pages/flows.css', '.wl-a::after { content: ""; color: var(--wl-ink); }'), []);
  assert.equal(one('pages/Flows.tsx', "export const A = () => <i style={{ textTransform: 'uppercase' }} />;").length, 1);
});

test('every stage has a name for its file', () => {
  for (const name of ['cruise', 'climb', 'onStand', 'resume', 'unknown']) assert.ok(stages().includes(name), name);
  assert.ok(inventory().some((c) => c.folder === 'stage' && c.name === 'shared'));
});

test('a part of a page or a stage has a copy file of its own: logbook.you.json is of the logbook', () => {
  const source: Files = [['pages/logbook/You.tsx', 'export const A = () => <p>Your own range</p>;']];
  const faults = (at: string) => wrongWords(source, [{ folder: 'pages', name: at, entries: [{ says: 'Your own range' }] } as Copy]);
  assert.deepEqual(faults('logbook.you'), []);
  assert.deepEqual(faults('logbook'), []);
  assert.ok(faults('settings.you').some((f) => f.includes('not in the copy inventory')));
  assert.ok(faults('settings.you').some((f) => f.includes('there is no such page')));
});

test('the sentences each part names read as today under the shipped catalogue', async () => {
  learn(wholeCatalogue());
  const folder = new URL('../testing/named/', import.meta.url), files = readdirSync(folder);
  assert.ok(files.length > 0);
  for (const name of files) {
    const { copy, today } = (await import(new URL(name, folder).href) as { default: { copy: string; today: string[] } }).default;
    const says = inventory().find((c) => `${c.folder}/${c.name}` === copy)!.entries.filter((e) => jobIn(e.says)).map((e) => say(e.says));
    assert.ok(today.length > 0, name);
    for (const sentence of today) assert.ok(says.includes(sentence), `${name}: ${sentence}`);
  }
});

// How often wayPoint looks, saves or asks is its own business (1.0.11, N3.3): a time stands only where the pilot acts on it.
const NUMBER = String.raw`(?:\d+|\{\w*\})`;
const noise = new RegExp(String.raw`\b(?:every|again in|check in|within|after) ${NUMBER} ?(?:s|secs?|seconds?|min|minutes?)\b|${NUMBER} ?(?:s|seconds?) ago\b|\b(?:once a|every) (?:second|minute)\b`, 'i');
/** The pilot's own goals and their figures. */
const OWN_TIME = ['Top of descent within 2 min of plan', 'Off blocks within 45 min of Dispatch', 'Within 2 min of the plan on {within} of {count} flights, {late}.', 'Air time within 5 min of the plan on {within} of {count} flights{withType}.'];

test('R5: no sentence of the pages says how often wayPoint looks, saves or asks', () => {
  for (const text of ['{network} read {time}, every 15 s', 'wayPoint asks again in {left} s.', 'next check in 12 s', 'saved 3 s ago', '{} s ago', 'Read from the sim once a second.', 'looks every 5 minutes', 'not ready within {limit} min']) assert.match(text, noise);
  for (const text of ['Connecting {client} in {} s', 'Wait {} s, then try again.', 'starts in {} min', '40 min ago', 'just now', 'Every flight you flew, and what they show over time.']) assert.doesNotMatch(text, noise);
  const all = inventory().flatMap((c) => c.entries.flatMap((e) => [e.says, e.reads ?? ''].map((text) => `${c.folder}/${c.name}: ${text}`)));
  assert.ok(all.length > 1000, `${all.length} sentences`);
  assert.deepEqual(all.filter((text) => noise.test(text) && !OWN_TIME.some((own) => text.endsWith(own))), []);
});

// One thing has one name, the one of flying: these are the words that went for it. Real pushback, by the handling program, is no movement of the pilot's evening and has none here.
const RETIRED = /\b(touchdown rate|flight time|(on|from) the nose|from behind|that matters?|sky hidden|swinging|changing directions|along the runway|against the runway|across the runway|at the gate|left the blocks|to pushback|at pushback|before pushback|press of start|pressing start|plan('s)? route|last (point|fix) passed|above the field|tidy arrival|climb and descent|(your|last \d+) filings?|no filing, so|zulu)\b|^((at|on) the stand$|the height (that|of)|burn$)|\b(storm|towering) cloud\b|^call on\b|\b(flight|arrival) brief\b/i, SMALL = /(^|[\d}] )nm\b/;

/** The name of the stops at both ends of the line. In a sentence it stays "on stand". */
const STOP = 'stage/shared: At the gate';
/** Beside the height above the sea of a flight near its field. */
const BESIDE = 'stage/insights.minutes: above sea level, {} ft above the field';

test('T1: a word of flying that was replaced does not come back', () => {
  for (const text of ['Touchdown rate', '12 kt on the nose', 'No clouds that matter', 'Dispatch to pushback', 'when your filing is on {network}', "on the plan's route", '{} Zulu', 'Burn', 'storm cloud', 'Flight brief']) assert.match(text, RETIRED, text);
  for (const [text, wrong] of [['{distance} nm', true], ['nm', true], ['{distance} NM', false], ['104 NM to go', false]] as const) assert.equal(SMALL.test(text), wrong, text);
  for (const text of ['Landing rate', 'headwind {} kt', 'to the stand', 'On stand', 'Skip filing', 'wayPoint is filing your plan', 'Fuel burn against the plan', 'height above the touchdown point', 'at the gates']) assert.doesNotMatch(text, RETIRED, text);
  const all = inventory().flatMap((c) => c.entries.map((e) => `${c.folder}/${c.name}: ${e.says}`)).filter((text) => text !== STOP && text !== BESIDE && [RETIRED, SMALL].some((old) => old.test(text.slice(text.indexOf(': ') + 2))));
  assert.deepEqual(all, []);
});
