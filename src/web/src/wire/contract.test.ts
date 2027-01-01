// The maps and the core. Part 1: every source has a value in a pinned answer, or is said to come. Part 2: every state the page goes by is
// one of the core's, and the other way round. Part 3: every press goes to a route the core maps, with the core's own mark for the PC.
// Then the pinned answers themselves: nothing in them that a phone may not see.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { WINDOW_ROUTES, opensWindow } from '../onThePc.ts';
import { banned } from '../testing/banned.ts';
import {
  answers, constants, declares, enumOf, fieldsOf, file, holds, matches, misfits, parts, recordOf, routeFiles, routesOf, sending, sentByAll, under, unionOf, type Answer, type Route, type Sent,
} from '../testing/wire.ts';
import { activities, pilotsAsks, states, type ActivityRow } from './activities.ts';
import { presses } from './presses/index.ts';
import type { Coming, PressRow, ValueRow } from './rows.ts';
import { readers, type ReaderId } from './select.ts';
import { unpinned } from '../testing/unpinned.ts';
import { values } from './values/index.ts';

const rows: [string, ValueRow][] = Object.entries(values);
const acts: [string, ActivityRow][] = Object.entries(activities);
const pressRows = Object.entries(presses) as unknown as [string, PressRow<unknown>][];

const pageTypes = file('src/web/src/state.ts');
const core = (path: string) => file(`src/WayPoint.Core/${path}`);
const sorted = (list: string[]) => [...list].sort();

// ---- Part 1

const everyReader = Object.entries(readers).flatMap(([a, group]) =>
  Object.entries(group).map(([name, read]) => [`${a}.${name}` as ReaderId, a as Answer, read as (answer: unknown) => unknown] as const));
/** What is wrong with the sources: no value in an answer and not on the list, or on the list and there. */
const sourcesWrong = (given: ReturnType<typeof answers>): string[] => everyReader.flatMap(([id, answer, read]) => {
  const there = given[answer].some(([, body]) => holds(read(body)));
  return there && unpinned[id] ? [`${id} is pinned now: take it off the list`] : !there && !unpinned[id] ? [`${id} has no value in any pinned answer`] : [];
});

test('part 1: every source has a value in a pinned answer, or is on the list with the C# member that sends it', () => {
  assert.ok(answers().live.length > 100 && answers().debrief.length > 3 && answers().setup.length > 0, 'the pinned answers are found');
  assert.deepEqual(sourcesWrong(answers()), []);
  assert.deepEqual(Object.values(unpinned).filter(([path, member]) => !declares(file(`src/${path}`), member)), []);
  const snapshot = core('Session/Snapshot.cs');
  assert.equal(declares(snapshot, 'Snapshot.Gone'), false);
  assert.equal(declares(snapshot, 'WallpaperView.PlainInFlight'), false, 'a member of another record does not count');
});

test('risk 4: a member that is gone from its record is found, whatever else still has its name', () => {
  const airport = file('src/WayPoint.App/AirportView.cs');
  assert.ok(airport.includes('double? Lat,') && declares(airport, 'AirportView.Lat') && declares(airport, 'AirportView.Lon'));
  const without = airport.replace('double? Lat,', '');
  assert.match(without, /\bLat\b/, 'a remark still names it');
  assert.equal(declares(without, 'AirportView.Lat'), false);
  assert.equal(declares(without, 'AirportView.Lon'), true);

  const planted = `
    /// <summary>Gone</summary>
    public sealed record Example(string? First, IReadOnlyList<(int Gone, string At)>? Pairs = null, [property: JsonIgnore] int Last = 3)
    {
        public required string Held { get; init; }
        public string Made => Gone();
        public string Method(string Gone) { var Gone = "Gone {"; return Gone; }
        private int Hidden { get; set; }
        public sealed record Nested { }
        public static int Fixed => 3;
        public static int Kept { get; } = 3;
        public sealed record Inner(int Gone) { public int Deep { get; init; } }
    }
    public sealed class Other { public int Gone { get; init; } }`;
  const names = ['First', 'Pairs', 'Last', 'Held', 'Made', 'Gone', 'Method', 'Hidden', 'Nested', 'Fixed', 'Kept', 'Deep', 'At', 'Inner'];
  assert.deepEqual(names.filter((n) => declares(planted, `Example.${n}`)), ['First', 'Pairs', 'Last', 'Held', 'Made']);
  assert.equal(declares(planted, 'Inner.Deep'), true);
  assert.equal(declares('// pinSet = 1', { text: 'pinSet = 1' }), false, 'a comment writes nothing');
});

test('risk 4: a field that is gone from the pinned answers fails part 1', () => {
  const given = answers();
  for (const [, body] of given.live) delete ((body as { flight?: { plan?: Record<string, unknown> } }).flight?.plan ?? {}).destinationRunway;
  assert.deepEqual(sourcesWrong(given), ['live.planRunwayTo has no value in any pinned answer']);
});

test('every reader is in a row of the maps, or tells a press how it stands', () => {
  const used = new Set<ReaderId>([...rows.flatMap(([, r]) => r.reads), ...acts.flatMap(([, r]) => [...r.reads, ...r.steps.flatMap((s) => s.by ?? [])])]);
  const forPresses: ReaderId[] = ['live.closingRound', 'live.trackerRound', 'live.askCountdownRound', 'live.firstAppNotice', 'live.flightId', 'live.mayStepAway', 'live.mayCancel', 'live.figuresBrief', 'lock.here', 'live.simHasFlight', 'live.closed'];
  assert.deepEqual(everyReader.map(([id]) => id).filter((id) => !used.has(id) && !forPresses.includes(id)), []);
});

/** What the page types today where a source is still to come. A new field there is looked at by hand: is it the awaited one? */
const known: Record<string, string> = {
  Snapshot: 'now unsentReport unsentReportFlight unsentReportTracker unsentReportElsewhere unsentReportCount unsentReportAt stillConnected parkedDisconnect update appUpdates backup crashedLastTime hand source sim stage flight values recorder recent setup tools wallpaper look offer lists airlineAirport jumpseat closing pegasus sessions appNotices plugins needs steps found',
  'Snapshot.flight': 'id status startedAt endedAt stages interruption figures profile active canCancel planGone atGate quiet afterRejected emergency afterEmergency staysOpen endQuestion startedAgainAt endOpen alerts messages atc canStepAway away aways offSince start closed disconnectsOnNext report staticId values plan planRead place asks pegasusNotStarted checks loading flow starting network weather sector brief warning simBriefProfile twin altimeter ground rejected rejections goArounds airportPlace keptPlaces notHeadingThere goingAsk hungAsk trackerGone goingTo',
  AwayView: 'step since offline callsign type here online observer squawk mine theirs line button fileByHand notSaved byHand unasked quiet noPlugin why sinceUnknown seenFiled ifGone filed attached backBy',
  AtcAhead: 'state why hereKnown here next nearUnplaced spans',
  Debrief: 'end real id aircraft source startedAt endedAt ended start figures topOfClimbAt topOfDescentAt profile plan flownLevelFt aways method metrics landing flight gates notes words summary band limits type first approach rejected goArounds emergencies keptPlaces goingTo',
  Touchdown: 'at rateFpm pitchDeg bankDeg fuelKg windFromDeg windSpeedKt peakG g word gReason limit',
  SetupView: 'stored scenarios featured featuredAt simbrief vatsim airline tools makePlan simBriefInBrowser bookForMe fileForMe connectForMe handlePegasus startTools closeAdministrators chartsButton briefFigures realWorld flows suggestedOrder wallpaper notifications version toolsChosen detected finishedLater identifier vatsimId vPilot airlineSite proof proofProblem closing starting pegasus window appVersions apps callMe',
  Plan: 'requestId madeAt pickedAt from to originPlaced alternate callsign aircraftIcao registration initialAltitudeFt blockFuelKg takeoffFuelKg landingFuelKg tripFuelKg paxCount converted times fixes originRunway destinationRunway charts ofp',
  AirportWeather: 'icao source letter was at readAt report old text why differs acrossKt acrossGustKt acrossSide zone atLanding',
  Piece: 'kind from to step',
  LogRow: 'id date from to toReason landedAt ended plannedTo atStand aircraft registration callsign blockMinutes rate landing flight stable1000 stable500 g word gReason stoodOut measures runwayToCome runway across windLeft windAhead side exact',
  TrendPoint: 'id date rate inBand median latest best g word',
  TypeCard: 'key name flights firstFlown lastFlown blockMinutes rate stable fuelReason rates airframes trend g landings limit sets',
  Plugin: 'id name group icon tint benefit version programVersion state reason ticked yours whenOff isOff use settings',
  PluginCatalogue: 'plugins page',
  PlanAsk: 'id state kind title line raisedAt closedAt fact canDone countdown anyway said amber window differs until stalled offers open mayBeBooked openPress reads mayBeFiled canRetry inRest activity',
  'Insights.home': 'week scores form latest run scoresMixed',
};
const knownValues = 'aircraft altitude autopilot enginesRunning flapName flapPositions flaps fuel groundSpeed heading heightAboveGround indicatedSpeed mach '
  + 'pitchDeg pressureAltitude simTime temperature verticalSpeed windFrom windSpeed';

const comings: [string, Coming][] = [...rows, ...acts].flatMap(([id, r]) => (r.newInCore ?? []).map((c): [string, Coming] => [id, c]));
const liveValues = () => new Set(answers().live.flatMap(([, s]) => Object.keys((s as { values: object }).values)));
/** Whether a source has come. "flight.x" is a field of the snapshot's flight, "catalogue.x" one of a plugin that is not the pilot's own. */
function come(source: string, types: string, live: Set<string>): boolean {
  const [on, ...path] = source.split('.');
  if (on === 'values') return live.has(path[0]);
  if (on === 'catalogue') return answers().plugins.some(([, c]) => (c as { plugins: Record<string, unknown>[] }).plugins.some((p) => p[path[0]] !== undefined && !p.yours));
  const fields = fieldsOf(types, [on === 'flight' ? 'Snapshot.flight' : on, ...path.slice(0, -1)].join('.'));
  assert.ok(fields, `${source}: the page has its type`);
  return fields.has(path.at(-1)!);
}
const arrived = (types = pageTypes, live = liveValues(), marks = comings) =>
  [...new Set(marks.filter(([, c]) => come(c.source, types, live)).map(([id, c]) => `${id}: ${c.source} (${c.task}) is there: take the mark off and name the reader`))];

test('a source marked as still to come is not there yet', () => {
  assert.deepEqual(arrived(), []);
});

const planted = (text: string, at: RegExp, more: string) => {
  const copy = text.replace(at, (head) => head + more);
  assert.notEqual(copy, text, String(at));
  return copy;
};

test('a source that has come turns its mark red: a live value, a field of a list, and one inside another', () => {
  const told = (source: string, ...given: Parameters<typeof arrived>) => assert.ok(arrived(...given).some((w) => w.includes(source)), source);
  const mark: [string, Coming][] = [['example', { source: 'Plugin.planted', task: 'Z1' }]];
  assert.deepEqual(arrived(pageTypes, liveValues(), mark), []);
  told('Plugin.planted', planted(pageTypes, /interface Plugin \{/, ' planted: string;'), liveValues(), mark);
  // These have come: the look-up finds them, and found nothing before.
  for (const [source, line, without] of [['values.pitchDeg', '', []], ['flight.altimeter', 'altimeter?: AltimeterSetting;', liveValues()], ['AirportWeather.zone', 'zone?: number;', liveValues()],
    ['Plugin.version', 'version?: string; programVersion?: string;', liveValues()], ['AirportWeather.atLanding', 'atLanding?: LandingForecast;', liveValues()], ['Insights.home.run', ' run: { now: number; longest: number } | null', liveValues()],
    ['Piece.step', "; step: 'book' | 'plan' | 'file' | null", liveValues()]] as const) {
    assert.ok(pageTypes.includes(line), line);
    assert.equal(come(source, pageTypes, liveValues()), true, source);
    assert.equal(come(source, pageTypes.replace(line, ''), new Set(without)), false, source);
  }
});

/** Where a field has come, or gone, under any name: the names of the marks are the plan's words, not the core's. */
const changed = (types = pageTypes, live = liveValues()) => [
  ...Object.entries(known).flatMap(([type, names]) => {
    const now = [...fieldsOf(types, type)?.keys() ?? []], held = names.split(' ');
    return [...now.filter((n) => !held.includes(n)).map((n) => `${type}.${n} is new`), ...held.filter((n) => !now.includes(n)).map((n) => `${type}.${n} is gone`)];
  }),
  ...[...live].filter((n) => !knownValues.split(' ').includes(n)).map((n) => `values.${n} is new`),
];

test('a new field where one is awaited is looked at, also under another name than the maps expect', () => {
  assert.deepEqual(changed(), [], 'is it a source of the maps (newInCore)? Then correct the row. Then add the field to `known`.');
  for (const [, { source }] of comings) {
    const type = source.split('.').slice(0, -1).join('.');
    if (type !== 'values' && type !== 'catalogue') assert.ok(known[type === 'flight' ? 'Snapshot.flight' : type], `${source}: its type is watched`);
  }
  assert.deepEqual(changed(planted(pageTypes, /interface AwayView \{/, '\n  returnBy: string | null;')), ['AwayView.returnBy is new']);
  assert.deepEqual(changed(pageTypes, new Set([...liveValues(), 'pitch'])), ['values.pitch is new']);
});

// ---- The pages of the Insights that are asked for one by one

/** The core's answers to the four routes, from its example logbook, beside the type the page gives each. */
const pageAnswers = under('tests/fixtures/insights-pages/', /\.json$/).map((path): [string, string, unknown] => {
  const name = /([^/]+)\.json$/.exec(path)![1], id = /^answer-(\w+)/.exec(name)?.[1];
  const body = JSON.parse(file(path)) as { page?: unknown; asked?: unknown };
  return [name, id ? fieldsOf(pageTypes, 'AnswerPages')!.get(id)! : name.startsWith('flight-') ? 'FlightPage' : name.startsWith('moments-') ? 'FlightMoments' : name.startsWith('set-') ? 'FlightSetView' : name.startsWith('split-') ? 'Asked' : name === 'seen' ? 'Seen' : 'ApproachesView', id ? body.page : name.startsWith('split-') ? body.asked : body];
});
/** The core's record of each of their types, and its file. `Seen.id` is a question and `kind` is an enum: the answers hold these. */
const pageRecords: Record<string, [record: string, file: string]> = {
  ...Object.fromEntries(['PageFlight', 'TouchdownOn', 'PlaceOn', 'GatesOn', 'DescentOn', 'NightOn', 'PlanOn', 'WeatherSides', 'ToldOn', 'RouteOn', 'EveningOn', 'AtcStretch', 'AtcOn', 'PositionOn',
    'LandingPage', 'RunwayPage', 'StablePage', 'DescentPage', 'WindPage', 'NightPage', 'PlanPage', 'ToldPage', 'RoutePage', 'EveningPage', 'AtcPage'].map((n) => [n, [n, 'Insights/AnswerPages.cs']])),
  Seen: ['SeenView', 'Insights/AnswerPages.cs'], AnswerPageOf: ['AnswerPageView', 'Insights/AnswerPages.cs'], StepMiddle: ['StepMiddle', 'Insights/Answers.cs'],
  FlightPage: ['FlightPageView', 'Insights/FlightPage.cs'], PlaceView: ['PlaceView', 'Insights/FlightPage.cs'], WayWind: ['WayWind', 'Insights/FlightPage.cs'], GapsView: ['GapsView', 'Insights/FlightPage.cs'],
  InsideParts: ['InsideView', 'Insights/InsideParts.cs'], TaxiInside: ['TaxiInside', 'Insights/InsideParts.cs'], BesideFlights: ['BesideView', 'Insights/Beside.cs'],
  ...Object.fromEntries(['BesideFlight', 'HeightPoint', 'HeightLine'].map((n) => [n, [n, 'Insights/Beside.cs']])),
  Gap: ['Gap', 'Insights/Gaps.cs'], ToldSide: ['ToldSide', 'Insights/ToldAndMet.cs'], WindPoint: ['WindPoint', 'Insights/ToldAndMet.cs'],
  RealTable: ['RealTableView', 'Session/RealViews.cs'], ComparedValues: ['ComparedValues', 'RealWorld/RealComparison.cs'],
  Asked: ['AskedView', 'Insights/Split.cs'], Split: ['SplitView', 'Insights/Split.cs'], SplitGroup: ['SplitGroup', 'Insights/Split.cs'], AnswersView: ['AnswersView', 'Insights/Answers.cs'],
  FlightSetView: ['FlightSetView', 'Insights/FlightSet.cs'], SetSide: ['SetSide', 'Insights/FlightSet.cs'], AnswerFigure: ['AnswerFigure', 'Insights/Answers.cs'],
  FlightMoments: ['MomentsView', 'Insights/FlightMoments.cs'], ...Object.fromEntries(['Moment', 'MomentPhase', 'AtcMoment', 'MomentMarks', 'TouchdownWind', 'MinuteSpan', 'RoughMet', 'RoughMoments'].map((n) => [n, [n, 'Insights/FlightMoments.cs']])),
  ApproachesView: ['ApproachesView', 'Insights/InsightsView.cs'], FlownApproach: ['FlownApproach', 'Insights/InsightsView.cs'],
  ...Object.fromEntries(['BandOfApproaches', 'BandLane', 'BandPoint'].map((n) => [n, [n, 'Insights/ApproachBand.cs']])),
};
const answersWrong = (types = pageTypes) => pageAnswers.flatMap(([name, type, body]) =>
  (type === 'never' ? (body === null ? [] : ['a page']) : misfits(types, type, body)).filter((w) => !['ApproachesView.unread is not sent', 'FlightPage.flight.ended is not sent'].includes(w) && !(name === 'approaches' && w === 'ApproachesView.band is not sent') && !/^FlightMoments\.rows\[\d+\]\.name is not sent$/.test(w)).map((w) => `${name}: ${w}`));
const recordsWrong = (types = pageTypes) => Object.entries(pageRecords).flatMap(([type, [name, path]]) => {
  const page = [...fieldsOf(types, type) ?? []].map(([k, t]) => `${k}${parts(t, '|').includes('null') ? '?' : ''}`), sent = [...recordOf(core(path), name) ?? []].map(([k, none]) => `${k}${none ? '?' : ''}`);
  return [...sent.filter((k) => !page.includes(k)).map((k) => `${type}.${k} is the core's`), ...page.filter((k) => !sent.includes(k)).map((k) => `${type}.${k} is the page's`)];
});

test('the pages of an answer and of a flight are typed as the core sends them, with null just where it can be null', () => {
  assert.ok(pageAnswers.length === 24 && pageAnswers.every(([, type, body]) => type === 'never' || holds(body)), 'each question has its page in an answer, but fuel');
  assert.deepEqual(answersWrong(), []);
  assert.deepEqual(recordsWrong(), []);
  // A field too many, one too few and a null that is not typed are found.
  const less = pageTypes.replace(' beyondOf: number;', ''), never = pageTypes.replace('interface StepMiddle { id: string; middle: number | null;', 'interface StepMiddle { id: string; middle: number;');
  assert.deepEqual([answersWrong(less), recordsWrong(less)], [['runway: RunwayPage.beyondOf is not typed'].map((w) => `answer-${w}`), ["RunwayPage.beyondOf is the core's"]]);
  assert.deepEqual(recordsWrong(never), ["StepMiddle.middle? is the core's", "StepMiddle.middle is the page's"]);
  assert.ok(answersWrong(planted(pageTypes, /interface GapsView \{/, ' planted: string;')).includes('flight-first: FlightPage.gaps.planted is not sent'));
});

test('the ranges and the splits a page can ask for are the ones the core has', () => {
  const split = core('Insights/Split.cs'), lasts = /SetLasts = \[Last, (\d+)\]/.exec(core('Insights/InsightsRules.cs'))![1], last = /int Last = (\d+)/.exec(core('Insights/InsightsRules.cs'))![1];
  const parted = split.slice(split.indexOf(' Parted ='), split.indexOf(';', split.indexOf(' Parted =')));
  const names: Record<string, string> = { Airport: /Airport = "(\w+)"/.exec(split)![1], Airframe: /Airframe = "(\w+)"/.exec(split)![1] };
  assert.deepEqual(unionOf(pageTypes, 'SplitBy'), [...parted.matchAll(/\((?:"(\w+)"|(\w+)), /g)].map(([, key, name]) => key ?? names[name]));
  assert.deepEqual(unionOf(pageTypes, 'AnswerRange'), [last, lasts, 'all']);
});

test('the counts with a way to their flights have the names the core gives them', () => {
  const typed = [...pageTypes.matchAll(/\bSets<('[^>]*)>/g)].flatMap(([, names]) => parts(names, '|').map((n) => n.slice(1, -1)));
  const given = under('src/WayPoint.Core/Insights/', /\.cs$/).flatMap((path) => [...file(path).matchAll(/\("([\w.]+)", (?:ways\.)?(?:To|to|Group|Met|Way|way\w*)\b/g)].map(([, name]) => name));
  assert.deepEqual(sorted([...new Set(typed)]), sorted([...new Set(given)]));
});

test('a function that shapes a value is where the map says', () => {
  const files = under('src/web/src/', /\.tsx?$/).filter((f) => !/\.test\.|\/(testing|wire)\//.test(f));
  const missing = rows.flatMap(([id, r]) => r.shape.filter((s) => s !== 'text' && !s.includes('/')).flatMap((s) => {
    const [module, name] = s.split('.');
    const at = files.find((f) => new RegExp(`/${module}\\.tsx?$`).test(f));
    return at && new RegExp(`\\b${name}\\b`).test(file(at)) ? [] : [`${id}: ${s}`];
  }));
  assert.deepEqual(missing, []);
});

// ---- Part 2

const oldNames = constants(core('OldNames.cs'));
/** What a view's own remark lists: "State: waiting, starting or left." */
function toldOf(source: string, record: string): string[] {
  const remark = new RegExp(`((?:///[^\\n]*\\n)+)(?:\\[[^\\n]*\\n)*public sealed record ${record}\\b`).exec(source)?.[1] ?? '';
  const said = /<param name="State">([\s\S]*?)<\/param>/.exec(remark)?.[1] ?? '';
  return said.replace(/\n\/\/\//g, '').replace(/\.\s*$/, '').split(/,\s*|\s+or\s+/).map((w) => w.trim()).filter(Boolean);
}
const coreStates = (id: keyof typeof states, source = file(`src/${states[id].file}`)): string[] => {
  const at = states[id];
  return 'name' in at ? enumOf(source, at.name, oldNames) ?? [] : 'told' in at ? toldOf(source, at.told)
    : [...source.slice(source.indexOf(at.written)).split('\n')[0].matchAll(/"(\w+)"/g)].map((m) => m[1]);
};
const cells = (r: ActivityRow) => [...r.steps.flatMap((s) => s.at), ...r.done, ...r.yours, ...r.failed, ...r.stopped, ...r.aside ?? []];
/** Each state of the core stands in one place of its action, and the action names no other. */
function statesWrong(id: keyof typeof states, now: string[]): string[] {
  const own = acts.filter(([, r]) => r.state === id);
  const sets = own.some(([, r]) => r.shares) ? [{ name: own.map(([n]) => n).join(' and '), at: own.flatMap(([, r]) => cells(r)) }] : own.map(([name, r]) => ({ name, at: cells(r) }));
  return sets.flatMap(({ name, at }) => [
    ...now.filter((s) => !at.includes(s)).map((s) => `${name}: ${s} of the core has no place`),
    ...at.filter((s) => !now.includes(s)).map((s) => `${name}: ${s} is no state of the core`),
    ...at.filter((s, i) => at.indexOf(s) !== i).map((s) => `${name}: ${s} has two places`),
  ]);
}

test('part 2: every state of an action stands in one place, and is the core\'s', () => {
  for (const id of Object.keys(states) as (keyof typeof states)[]) {
    assert.ok(coreStates(id).length > 2, `${id}: the states are found in ${states[id].file}`);
    assert.ok(acts.some(([, r]) => r.state === id), id);
    assert.deepEqual(statesWrong(id, coreStates(id)), []);
  }
});

const texts = (type: string | undefined) => [...(type ?? '').matchAll(/'([^']+)'/g)].map((m) => m[1]);
const pageUnion = (name: string) => unionOf(pageTypes, name) ?? [];
/** The page's own types, beside the C# enum each goes by. */
const typed: [name: string, page: string[], file: string][] = [
  ['FlightStage', pageUnion('StageId'), 'Stages/FlightStage.cs'],
  ['AskId', pageUnion('AskId'), 'Plans/PlanFlow.cs'],
  ['AppVerdict', texts(fieldsOf(pageTypes, 'AppRow')?.get('verdict')), 'Apps/AppUpdates.cs'],
  ['SimState', texts(fieldsOf(pageTypes, 'Snapshot.sim')?.get('state')), 'Session/Snapshot.cs'],
  ['ValueState', texts(fieldsOf(pageTypes, 'Value')?.get('state')), 'Session/Snapshot.cs'],
  ['AwayStep', texts(fieldsOf(pageTypes, 'AwayView')?.get('step')), 'NetworkClient/AwayRule.cs'],
  ['AwayPress', texts(/type: 'away'; press: ([^}]*)\}/.exec(file('src/web/src/answer.ts'))?.[1]), 'Session/FlightSession.Away.cs'],
  ['JumpseatAt', pageUnion('JumpseatAt'), 'Booking/JumpseatSteps.cs'],
  ['ListsAt', pageUnion('ListsAt'), 'Booking/AirlineLists.cs'],
  ['AirlineSwitchAt', pageUnion('AirlineSwitchAt'), 'Booking/AirlineIdentity.cs'],
  ['NotifyWhere', pageUnion('NotifyWhere'), 'Notifications/Places.cs'],
  ['SimPlace', texts(/interface NotifySim \{ state: ([^;}]*);/.exec(file('src/web/src/answer.ts'))?.[1]), 'Notifications/Places.cs'],
  ['MomentName', texts(fieldsOf(pageTypes, 'Moment')?.get('name')), 'Insights/FlightMoments.cs'],
  ['SessionState', pageUnion('SessionState'), 'Pages/SessionState.cs'],
  ...['StepId', 'StepAt', 'StepOn', 'StepWhy', 'StepOut'].map((name): [string, string[], string] => [name, pageUnion(name), 'Session/StepState.cs']),
  ...['FoundCase', 'FoundPress', 'FoundPlace', 'FoundPlaceAt'].map((name): [string, string[], string] => [name, pageUnion(name), 'Session/Found.cs']),
];

test('part 2: the states the page types are the core\'s, none more and none less', () => {
  for (const [name, page, path] of typed) assert.deepEqual(sorted(page), sorted(enumOf(core(path), name, oldNames) ?? []), name);
});

test('risk 4: a state added to a copy of the C# text fails part 2', () => {
  for (const id of ['booking', 'jumpseat', 'making', 'filing', 'away'] as const) {
    const { file: path, name } = states[id];
    const copy = planted(file(`src/${path}`), new RegExp(`enum ${name}\\b[^{]*\\{`), '\n    /// <summary>New, and told in words, with commas.</summary>\n    Planted,');
    assert.ok(statesWrong(id, coreStates(id, copy)).every((w) => w.endsWith('planted of the core has no place')));
    assert.equal(statesWrong(id, coreStates(id, copy)).length, 1);
  }
  for (const [name, page, path] of typed) {
    const copy = planted(core(path), new RegExp(`enum ${name}\\b[^{]*\\{`), ' Planted,');
    assert.deepEqual(enumOf(copy, name, oldNames)!.filter((s) => !page.includes(s)), ['planted'], name);
  }
});

test('the asks wayPoint works on, and the pilot\'s own, are all the asks there are', () => {
  assert.deepEqual(sorted([...acts.flatMap(([, r]) => r.asks ?? []), ...pilotsAsks]), sorted(enumOf(core('Plans/PlanFlow.cs'), 'AskId', oldNames)!));
});

// ---- Part 3

const all = await sentByAll();
const mapped = (files = routeFiles()): Route[] => files.flatMap(([path, text]) => routesOf(text, path));
/** The route an address goes to: of two that fit, the one with fewer open places, as the core takes it. */
const routeOf = (s: Sent, routes: Route[]) =>
  routes.filter((r) => r.method === s.method && matches(r.path, s.url)).sort((a, b) => a.path.split('{').length - b.path.split('{').length)[0];
/** What is wrong between the presses and the routes. */
const routesWrong = (routes: Route[]): string[] => [...new Set(all.flatMap((s) => {
  const row = presses[s.id] as unknown as PressRow<unknown>;
  const route = routeOf(s, routes);
  if (!route) return [`${s.id}: no route ${s.method} ${s.url}`];
  return row.who === 'pc' && !route.pcOnly && !row.pageOnly ? [`${s.id}: for the PC only, and the core takes ${route.path} from a device`]
    : row.who === 'all' && route.pcOnly ? [`${s.id}: for a device too, and the core refuses ${route.path} there`]
      : row.pageOnly && route.pcOnly ? [`${s.id}: the core keeps ${route.path} to the PC by itself`] : [];
}))];

test('part 3: every press sends something, to a route the core maps, with the same mark for the PC', (t) => {
  t.diagnostic(`route files: ${routeFiles().map(([f]) => f).join(', ')}`);
  assert.deepEqual(sending.filter((id) => !all.some((s) => s.id === id)), [], 'each sends');
  assert.deepEqual(routesWrong(mapped()), []);
});

test('risk 14: the scan reads every file that holds a route, and the routes are those that are pinned', () => {
  const read = routeFiles().filter(([path, text]) => routesOf(text, path).length > 0).map(([path]) => path);
  for (const path of ['WebServer', 'LockRoutes', 'PhoneRoutes', 'BackupRoutes', 'ReportRoutes', 'PluginRoutes', 'OpenRoutes', 'TabletRoutes', 'HistoryService'])
    assert.ok(read.includes(`src/WayPoint.App/${path}.cs`), path);
  // The core's own test holds this list to the running program (PluginSettingsHostTests).
  const pinned = sorted((JSON.parse(file('tests/fixtures/pin/routes.json')) as string[]).filter((r) => /^(GET|POST) /.test(r)).map((r) => r.replace(' (also while locked)', '')));
  const found = (files = routeFiles()) => sorted([...new Set(mapped(files).map((r) => `${r.method} ${r.path}${r.pcOnly ? ' (this PC only)' : ''}`))]);
  assert.deepEqual(found(), pinned);
  // One route is declared twice: by its plugin, and for every tracker.
  for (const path of read.filter((p) => !p.endsWith('SessionWorker.Tracker.cs'))) assert.notDeepEqual(found(routeFiles().filter(([p]) => p !== path)), pinned, `without ${path} the scan is short`);
});

test('risk 4 and 14: a route renamed in a copy, and a mark for the PC that is lost, fail part 3', () => {
  const copy = (path: string, from: string, to: string) => mapped(routeFiles().map(([f, text]): [string, string] => {
    if (!f.endsWith(path)) return [f, text];
    assert.ok(text.includes(from), from);
    return [f, text.replace(from, to)];
  }));
  assert.deepEqual(routesWrong(copy('HistoryService.cs', '"/api/history/bring-in"', '"/api/history/bring"')), ['hist.bring: no route POST /api/history/bring-in']);
  assert.deepEqual(routesWrong(copy('BackupRoutes.cs', 'WebServer.PcOnlyRoute(app.MapPost("/api/backup/use"', 'app.MapPost("/api/backup/use"')),
    ['set.backup.use: for the PC only, and the core takes /api/backup/use from a device']);
});

test('every route that changes something has a press, or a reason why the page has none', () => {
  const without: Record<string, string> = {
    '/api/flights/{id}/booking/without': 'the page does not draw a booking that is gone or another one yet',
    '/api/flights/{id}/booking/again': 'as above: Book again',
    '/api/flights/{id}/booking/fly': 'as above: Fly this booking',
    '/api/pc/open': 'the links of the maps go there from the tablet (actions.ts)',
    '/api/page/fault': 'a part of the page that can\'t be drawn tells it by itself; there is nothing to press',
    '/api/flights/{id}/starting/retry': 'the page starts all that is missing; there is no press for one app',
  };
  const routes = mapped(), used = new Set(all.map((s) => routeOf(s, routes)?.path));
  assert.deepEqual(sorted(routes.filter((r) => r.method === 'POST' && !used.has(r.path)).map((r) => r.path)), sorted(Object.keys(without)));
});

/** The marks of the maps beside the routes that open a window. */
const windowsWrong = (opens = opensWindow) => pressRows.flatMap(([id, r]) => {
  if (r.leads) return r.opens === 'yes' ? [] : [`${id}: a link of the tablet opens on the PC`];
  const sent = all.filter((s) => s.id === id).map((s) => opens(s.url, s.body));
  const by = sent.length > 0 && sent.every(Boolean) ? 'yes' : sent.some(Boolean) ? 'may' : undefined;
  return by === r.opens ? [] : [`${id}: ${r.opens ?? 'no'} in the map, ${by ?? 'no'} by the routes`];
});

test('risk 11: a press is marked as one that opens a window exactly where its route is on the list of onThePc.ts', () => {
  assert.deepEqual(windowsWrong(), []);
  // Each route of the list has its press. The first is the tablet's own, for the links.
  // Not drawn yet: the two presses at a booking that is gone or another one.
  const undrawn = ['/api/flights/{id}/booking/again', '/api/flights/{id}/booking/fly'];
  for (const route of WINDOW_ROUTES.slice(1).filter((w) => !undrawn.includes(w))) assert.ok(all.some((s) => matches(route, s.url)), route);
  // Both ways: a mark whose route is not on the list, and a route on the list without a mark.
  assert.deepEqual(windowsWrong((url, body) => url !== '/api/backup/folder' && opensWindow(url, body)), ['set.backup.folder: yes in the map, no by the routes']);
  assert.deepEqual(windowsWrong((url, body) => url === '/api/backup/again' || opensWindow(url, body)), ['set.backup.again: no in the map, yes by the routes']);
});

// ---- The pinned answers

/** Pinned files that no page is answered with: they hold where programs lie on a PC, all of it invented. Only that is let through in them. */
const ofThePc = /^tests\/fixtures\/(pin\/(detector|flight-\w+|handled-\w+)|report\/links)\.json$/;
/** `key` is also what a notice, an airport or a setting of a plugin goes by. These are all of them: a new one is looked at by hand and
 * written here. What stands beside it says nothing. The code of an invented airport or aircraft is no secret either. */
const settingKeys = new Set(['key', 'id', 'site', 'signIn', 'bookForMe', 'tracker', 'identity', 'browser', 'makePlan', 'fileForMe', 'client', 'ceiling', 'startClose', 'connectForMe', 'disconnectAfter',
  'handle', 'submit', 'reads', 'n1']);
const namesOne = (key: string, value: string) =>
  (key === 'key' && (settingKeys.has(value) || /^X[A-Z]{3}$/.test(value))) || (key === 'code' && /^(X[A-Z]{3}|X{1,2}-[A-Z]{3,4})$/.test(value));
/** What a phone may not see in an answer: the place of a file, an address that carries a secret, a secret, and words of the example design. */
function unfit(value: unknown, places: 'no places' | 'places too' = 'no places', at = ''): string[] {
  if (Array.isArray(value)) return value.flatMap((v, i) => unfit(v, places, `${at}[${i}]`));
  if (value && typeof value === 'object') {
    return Object.entries(value).flatMap(([key, v]) => [
      ...(/token|secret|passw|cookie|credential|api_?key|^(pin|sid|key|code)$/i.test(key) && typeof v === 'string' && v !== '' && !namesOne(key, v)
        ? [`${at}.${key}: a field named like a secret, with a value`] : []),
      ...unfit(v, places, `${at}.${key}`),
    ]);
  }
  if (typeof value !== 'string') return [];
  // An aircraft type and the maker of an add-on aircraft are the core's own words.
  const word = value.replace(/\bA\d{2}[0-9A-Z]\b|\bFenix\b/g, '').match(banned)?.[0];
  return [
    ...(places === 'no places' && /(^|[^A-Za-z])[A-Za-z]:[\\/]|\/(Users|home)\/|\\\\/.test(value) ? [`${at}: the place of a file`] : []),
    ...(/\?\S*(token|key|code|sid)\w*=/i.test(value) ? [`${at}: an address that carries a secret`] : []),
    ...(word ? [`${at}: ${word}`] : []),
  ];
}

test('risk 9: no pinned answer holds the place of a file, a secret, or a word of the example design', () => {
  const files = under('tests/fixtures/', /\.json$/);
  assert.ok(files.length > 200, `${files.length} files`);
  assert.deepEqual(files.flatMap((f) => unfit(JSON.parse(file(f)), ofThePc.test(f) ? 'places too' : 'no places').map((w) => `${f}${w}`)), []);
});

test('risk 9: a planted one of each kind is found', () => {
  const found = (planted: unknown) => unfit({ flight: { note: 'Example Air', planted } }).length;
  for (const planted of [
    'C:\\Example\\flight.json', 'in /home/example/x', 'D:/Example/flight.json', 'at x:/Example', '\\\\example\\share', 'https://example.test/a?token=abc', 'https://example.test/a?x=1&sid=4',
    'https://example.test/a?key=4', 'https://example.test/a?code=4', { token: 'abc' }, { apiKey: 'abc' }, { password: 'abc' }, { pin: '2468' }, { key: 'abcd1' }, { key: 'abcdefgh', id: 'example' }, { key: 'a1b2c3d4', name: 'Example' }, { key: 'abcdefgh', label: 'Example' }, { key: 'abc' }, { code: '123456' }, 'Danube 42',
  ]) assert.equal(found(planted), 1, JSON.stringify(planted));
  for (const fine of ['https://example.test/a?page=2', { token: null }, { pinSet: true }, { key: 'signIn', label: 'Example' }, 'http://example.test/a', { code: 'XEXA' }, 'XEXA to XEXB']) assert.equal(found(fine), 0, JSON.stringify(fine));
  // In a file of the PC only the places are let through.
  const ofPc = (planted: unknown) => unfit({ planted }, 'places too').length;
  assert.deepEqual(['C:\\Example\\a.exe', { token: 'abc' }, { key: 'abcdefgh', id: 'x' }, 'https://example.test/a?token=abc', 'Danube 42'].map(ofPc), [0, 1, 1, 1, 1]);
});
