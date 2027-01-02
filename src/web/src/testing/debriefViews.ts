// What a debrief is drawn from in its tests, its scene and the check of the maps: the invented flights with their recordings.
import type { Debrief, EndQuestion, Snapshot } from '../state.ts';
import { load, loadDebrief } from './snapshots.ts';

export interface DebriefView { told: Snapshot; debrief: Debrief; own: boolean }
/** The recording could not be read, and why. */
export interface UnreadView { told: Snapshot; debrief: null; own: true; unread: string }
const VATSIM = 'vamsysVatsim';

/** A flight with a plan and all its scores, and a real flight of the same route. */
export function whole(change: (d: Debrief) => void = () => {}): Debrief {
  const d = loadDebrief('scored');
  d.real = {
    source: 'adsblol', outcome: 'found', number: 'XA 123', type: 'XTWN', day: '2026-01-10', compare: { state: 'done', credits: 0 },
    summary: { takeOffAt: '2026-01-10T09:31:00+00:00', landedAt: '2026-01-10T10:09:00+00:00', runwayOff: '09', runwayOn: null, distanceNm: 204, airMinutes: 38 } as NonNullable<Debrief['real']>['summary'],
    lines: [{ topic: 'time', words: 'You were 2 min quicker in the air.' }, { topic: 'level', words: 'You cruised at FL250, the real flight at FL270.' }],
    profile: {
      flown: [[0, 0], [40, 18000], [66, 25000], [128, 25000], [170, 7000], [194, 0]].map(([alongNm, altitudeFt]) => ({ alongNm, altitudeFt })),
      plan: [[0, 0], [60, 25000], [122, 25000], [190, 0]].map(([alongNm, altitudeFt]) => ({ alongNm, altitudeFt })),
      real: [[0, 0], [30, 17000], [52, 27000], [134, 27000], [176, 6000], [196, 0]].map(([alongNm, altitudeFt]) => ({ alongNm, altitudeFt })),
    },
    attribution: 'Example data',
  };
  change(d);
  return d;
}
/** The flight that has just ended, with what its recording says. */
function ended(name: Parameters<typeof load>[0], change: (s: Snapshot) => void = () => {}): Snapshot {
  const s = load(name), d = whole(), f = s.flight!;
  Object.assign(f, { closed: false, start: { ...f.start, ...d.start, scenario: VATSIM } });
  Object.assign(f.figures.touchdown!, d.figures.touchdown);
  f.keptPlaces = [['taxiOut', f.figures.offBlocksAt, 'Parking 25', 'XEXA'] as const, ['onStand', f.figures.onBlocksAt, 'Stand 4', 'XEXB'] as const].map(([stage, at, name, airport]) => ({ stage, at, name, airport, rollBegan: null }));
  change(s);
  return s;
}
const ask = (s: Snapshot, id: string) => s.flight!.asks!.find((a) => a.id === id)!;
/** The tracker has the report, and the connection has ended. */
function over(s: Snapshot): void {
  Object.assign(ask(s, 'completePegasus'), { state: 'seen', closedAt: s.now, fact: 'Pegasus sent your report', activity: undefined, window: undefined });
  s.flight!.report = undefined;
  s.pegasus = undefined;
  s.flight!.allOver = true;
  s.flight!.asks!.push({ ...ask(s, 'completePegasus'), id: 'disconnect', title: 'Disconnect from VATSIM', line: '', fact: 'Off VATSIM' });
}
/** wayPoint disconnects in so many seconds. */
function disconnecting(s: Snapshot): void {
  over(s);
  s.flight!.allOver = undefined;
  const online = load('vatsim-disconnect').flight!;
  Object.assign(s.flight!, { network: online.network });
  Object.assign(s.flight!.values, { network: online.values.network });
  Object.assign(ask(s, 'disconnect'), { state: 'current', closedAt: null, fact: null, line: 'wayPoint disconnects XAMPLE1.', window: 'working', activity: { at: 'counting', since: s.now }, countdown: { round: 3, secondsLeft: 8 } });
}
/** The pilot disconnects: wayPoint doesn't. */
function byHand(s: Snapshot): void {
  disconnecting(s);
  Object.assign(ask(s, 'disconnect'), { countdown: undefined, activity: undefined, window: undefined }, load('vatsim-disconnect').flight!.asks!.find((a) => a.id === 'disconnect'));
}

/** The question of its end stands, or the wait after "Send it". */
export function ending(more: Partial<EndQuestion> = {}): (s: Snapshot) => void {
  return (s) => { byHand(s); s.flight!.report = load('pegasus-send').flight!.report; Object.assign(ask(s, 'completePegasus'), load('pegasus-send').flight!.asks!.find((a) => a.id === 'completePegasus')); s.flight!.endQuestion = { why: 'trackedLate', asksReport: true, later: false, landed: 'XEXB', planned: 'XEXB', tracker: 'Pegasus', client: 'vPilot', connected: true, canDisconnect: true, ...more }; };
}

/** The disconnect after parking: its warning from two minutes before, and `done` once it was made. */
export function parked(s: Snapshot, done = false): Snapshot {
  const since = s.flight!.figures.onBlocksAt!, at = minutesFrom(since, 30);
  s.now = minutesFrom(since, done ? 31 : 28);
  s.parkedDisconnect = { flightId: s.flight!.id, client: 'vPilot', callsign: 'XAMPLE1', since, ...(done ? { doneAt: at } : { at }) };
  if (s.flight!.endQuestion) s.flight!.endQuestion.disconnectsFirst = true;
  return s;
}

const minutesFrom = (at: string, n: number) => new Date(Date.parse(at) + n * 60000).toISOString();
/** A take-off was rejected before the one that was flown. */
function rejectedOnce(): DebriefView {
  const debrief = whole((d) => { d.rejected = [{ at: minutesFrom(d.figures.offBlocksAt!, 2), topKt: 88, runway: 'Runway 16' }]; });
  return { told: ended('pegasus-send', (s) => { over(s); s.flight!.figures = debrief.figures; s.flight!.keptPlaces!.forEach((k, i) => { k.at = i ? debrief.figures.onBlocksAt : debrief.figures.offBlocksAt; }); s.flight!.rejections = debrief.rejected!.map((r) => r.at); }), debrief, own: true };
}
/** Rejected, back at a stand, and flown from there. */
function rejectedThenParked(): DebriefView {
  const view = rejectedOnce(), { debrief } = view, off = debrief.figures.offBlocksAt!, place = (stage: 'taxiOut' | 'prepare', n: number, name: string) => ({ stage, at: minutesFrom(off, n), name, airport: 'XEXA', rollBegan: null });
  debrief.rejected![0].at = minutesFrom(off, -20);
  debrief.keptPlaces = [place('taxiOut', -29, 'Parking 25'), place('prepare', -10, 'Parking 12'), { ...place('taxiOut', 0, 'Parking 12'), at: off }, { ...place('taxiOut', 0, 'Stand 4'), stage: 'onStand', at: debrief.figures.onBlocksAt, airport: 'XEXB' }];
  Object.assign(view.told.flight!, { rejections: debrief.rejected!.map((r) => r.at), keptPlaces: debrief.keptPlaces });
  return view;
}
/** Said on the way: it goes to another airport, and ends there. */
function went(kind: 'back' | 'elsewhere'): DebriefView {
  const airport = kind === 'back' ? 'XEXA' : 'XEXC', debrief = whole((d) => {
    const saidAt = minutesFrom(d.topOfClimbAt!, 4);
    Object.assign(d, { ended: { kind: kind === 'back' ? 'returned' : 'diverted', airport }, end: { seen: { kind: kind === 'back' ? 'returned' : 'diverted', airport, report: 'sent', reportBy: 'trackerLog' }, to: 'XEXB', reportToo: true }, goingTo: { kind, airport, name: 'Example Field', booked: 'XEXB', seenAt: minutesFrom(saidAt, -1), saidAt } });
    d.keptPlaces = [{ stage: 'onStand', at: d.figures.onBlocksAt, name: 'Stand 12', airport, rollBegan: null }];
  });
  return { told: ended('pegasus-send', (s) => { over(s); Object.assign(s.flight!, { figures: debrief.figures, keptPlaces: debrief.keptPlaces, goingTo: debrief.goingTo }); }), debrief, own: true };
}
/** Its end was read wrong, and the pilot has said so. */
function corrected(): DebriefView {
  const debrief = whole((d) => { d.end = { seen: { kind: 'diverted', airport: 'XEXC', report: 'none', reportBy: 'pilot' }, to: 'XEXB', reportToo: true, said: { kind: 'arrived', airport: 'XEXB', report: 'sent', at: '2026-01-10T10:55:00+00:00' } }; });
  return { told: load('vatsim-cruise'), debrief, own: false };
}
/** While its end is asked there is nothing to correct. */
const unanswered = (view: DebriefView): DebriefView => { delete view.debrief.end; return view; };
/** Around once before the landing. */
function wentAround(): DebriefView {
  const debrief = whole((d) => { d.goArounds = [minutesFrom(d.figures.landedAt!, -5)]; });
  return { told: load('vatsim-cruise'), debrief, own: false };
}
/** Rejected, and back at a stand: nothing was flown. */
function neverFlown(): DebriefView {
  const debrief = whole((d) => {
    const off = d.figures.offBlocksAt!;
    Object.assign(d.figures, { takeOffAt: null, landedAt: null, onBlocksAt: null, touchdown: null });
    Object.assign(d, { landing: null, topOfClimbAt: null, topOfDescentAt: null, real: null, flownLevelFt: null, notes: [], rejected: [{ at: minutesFrom(off, 9), topKt: 88, runway: 'Runway 16' }], profile: { points: [], gaps: [] } });
    d.keptPlaces = [{ stage: 'taxiOut', at: off, name: 'Parking 25', airport: 'XEXA', rollBegan: null }, { stage: 'prepare', at: minutesFrom(off, 20), name: 'Parking 12', airport: 'XEXA', rollBegan: null }];
  });
  return { told: load('vatsim-cruise'), debrief, own: false };
}

export const debriefViews = {
  done: () => ({ told: ended('pegasus-send', over), debrief: whole(), own: true }),
  counting: () => ({ told: ended('pegasus-submit-countdown'), debrief: whole(), own: true }),
  pressed: () => ({ told: ended('pegasus-complete-pressed'), debrief: whole(), own: true }),
  'your turn': () => ({ told: ended('pegasus-send'), debrief: whole(), own: true }),
  /** Told to send after a restart, and nobody can see a countdown: wayPoint's window is minimised. */
  held: () => ({ told: ended('pegasus-complete-countdown', (s) => {
    const waitsFor = 'wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself.';
    s.pegasus = undefined;
    Object.assign(ask(s, 'completePegasus'), { line: waitsFor, activity: { at: 'held', since: s.now } });
    s.flight!.report = { canSend: true, mayBeSent: false, afterRestart: true, sends: 'waits', waitsFor };
  }), debrief: whole(), own: true }),
  stopped: () => ({ told: ended('pegasus-cant-tell'), debrief: whole(), own: true }),
  disconnecting: () => ({ told: ended('pegasus-send', disconnecting), debrief: whole(), own: true }),
  'by hand': () => ({ told: ended('pegasus-send', byHand), debrief: whole(), own: true }),
  /** The report and the end of the connection count down at once. */
  both: () => ({ told: ended('pegasus-submit-countdown', (s) => {
    const online = load('vatsim-disconnect').flight!, at = ask(s, 'completePegasus');
    Object.assign(s.flight!, { network: online.network });
    Object.assign(s.flight!.values, { network: online.values.network });
    s.flight!.asks!.push({ ...at, id: 'disconnect', title: 'Disconnect from VATSIM', line: 'wayPoint disconnects XAMPLE1.', window: 'working', activity: { at: 'counting', since: s.now }, countdown: { round: 3, secondsLeft: 24 } });
  }), debrief: whole(), own: true }),
  'not saved': () => ({ told: ended('pegasus-submit-countdown', (s) => { s.recorder = { ...s.recorder, state: 'failed' }; }), debrief: whole(), own: true }),
  stored: () => ({ told: load('vatsim-cruise'), debrief: whole((d) => {
    d.profile.gaps = [{ from: '2026-01-10T10:21:00+00:00', to: '2026-01-10T10:26:00+00:00' }];
    d.profile.points = d.profile.points.filter((p) => p.at < '2026-01-10T10:21' || p.at > '2026-01-10T10:26');
    d.aways = [{ from: '2026-01-10T10:31:00+00:00', to: '2026-01-10T10:37:00+00:00', fromShare: null, toShare: null }] as NonNullable<Debrief['aways']>;
  }), own: false }),
  /** Its report was not seen as sent before another flight began. */
  'stored, report': () => { const view = debriefViews.stored(); return { ...view, told: Object.assign(view.told, { unsentReport: 'XAMPLE1', unsentReportFlight: view.debrief.id, unsentReportTracker: 'pegasus' }) }; },
  /** A compared flight after its 30 days: the answer is cleared, and what wayPoint worked out itself stays. */
  cleared: () => ({ told: load('vatsim-cruise'), debrief: whole((d) => { Object.assign(d.real!, { source: 'fr24', number: null, type: null, day: null, summary: null, profile: null, attribution: null }); }), own: false }),
  first: () => ({ told: load('vatsim-cruise'), debrief: loadDebrief('first'), own: false }),
  rejected: rejectedOnce, 'rejected, parked': rejectedThenParked, returned: neverFlown, back: () => went('back'), elsewhere: () => went('elsewhere'), around: wentAround, corrected,
  asked: () => unanswered({ told: ended('pegasus-send', ending()), debrief: whole(), own: true }),
  folded: () => unanswered({ told: ended('pegasus-send', ending({ later: true })), debrief: whole(), own: true }),
  submit: () => { const view = went('elsewhere'); ending({ why: 'diverted', landed: 'XEXC', sendItAt: '2026-01-10T10:50:00Z', connected: false, canDisconnect: false })(view.told); return unanswered(view); },
  parked: () => ({ told: parked(ended('pegasus-send', (s) => { disconnecting(s); Object.assign(ask(s, 'disconnect'), { state: 'waiting', countdown: undefined, activity: undefined, window: undefined }); })), debrief: whole(), own: true }),
  'parked, asked': () => { const view = debriefViews.asked(); return { ...view, told: parked(view.told) }; },
  disconnected: () => ({ told: parked(ended('pegasus-send', over), true), debrief: whole(), own: true }),
  unrecorded: () => ({ told: load('vatsim-cruise'), debrief: loadDebrief('cant-tell'), own: false }),
} satisfies Record<string, () => DebriefView>;
/** The debrief was not read while something is left to do, and with nothing left. */
export const unreadViews = {
  'unread, report': () => ({ told: ended('pegasus-send'), debrief: null, own: true, unread: 'No answer.' }),
  'unread, by hand': () => ({ told: ended('pegasus-send', byHand), debrief: null, own: true, unread: 'No answer.' }),
  unread: () => ({ told: ended('pegasus-send', over), debrief: null, own: true, unread: 'No answer.' }),
} satisfies Record<string, () => UnreadView>;
/** Those the gallery draws. */
export const drawnViews = ['done', 'counting', 'your turn', 'disconnecting', 'by hand', 'both', 'not saved', 'stored', 'stored, report', 'cleared', 'first', 'unrecorded', 'rejected', 'rejected, parked', 'returned', 'back', 'elsewhere', 'around', 'corrected', 'asked', 'folded', 'submit', 'parked', 'parked, asked', 'disconnected'] as const;
