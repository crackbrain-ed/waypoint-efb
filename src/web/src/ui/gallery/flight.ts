// The invented flight of the line's scenes, by the stages of the approved drawing. Data only: the tests measure the same stages.
import type { LineMark, LineWords, LinePicture, LineStop, LineStretch, NodeState, StretchKind } from '../line/geometry.ts';
import type { LineProps } from '../line/Line.tsx';
import type { Step, StepState, StepsWords } from '../line/StepsUnder.tsx';

export const WORDS: LineWords = {
  states: { ahead: 'to come', at: 'here', done: 'done', working: 'at work', turn: 'your turn', failed: 'failed', skipped: 'skipped' },
  stretches: { flownOffline: 'offline', aheadNoAtc: 'No ATC seen online', turbulence: 'turbulence', storms: 'thunderstorms' }, likely: 'likely',
};
export const STEP_WORDS: StepsWords = { states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped', unknown: 'not known' }, turn: 'Your turn', all: 'All steps' };

const stop = (id: string, at: number, icon: string, label: string, last: string, above = false): Omit<LineStop, 'state'> => ({ id, at, icon, label, note: last, above });
const STOPS = [
  stop('book', -10, 'ticket', 'Book', 'Example Air'), stop('plan', -8, 'route-plane', 'Plan', 'the planner'), stop('file', -6, 'globe', 'File', 'the network'), stop('start', -4, 'power', 'Launch', '4 apps'), stop('connect', -2, 'headset', 'Connect', 'the client'),
  stop('gateOut', -0.7, 'stand', 'At the gate', ''), stop('off', 0, 'off-blocks', 'Off blocks', '10:03Z'), stop('taxiOut', 0.5, 'stage-taxi-out', 'Taxi out', 'to runway 07'), stop('to', 1, 'takeoff', 'Take-off', '10:07Z'), stop('toc', 4.4, 'stage-cruise', 'Top of climb', '10:19Z', true),
  stop('tod', 8.2, 'stage-descent', 'Top of descent', '10:28Z', true), stop('ld', 11.5, 'landing', 'Landing', '10:39Z'), stop('taxiIn', 12.05, 'stage-taxi-in', 'Taxi in', 'to the stand'), stop('on', 12.6, 'on-blocks', 'On blocks', '10:43Z'), stop('gateIn', 13.9, 'stand', 'At the gate', ''),
];
const HEIGHTS: [number, number][] = [[0, 0], [1, 0], [4.4, 1], [8.2, 1], [11.5, 0], [12.6, 0]];
const START = -11.4, END = 13.9;

/** A line with everything done up to `at`, the last stop that is done; `busy` is the stop at work and its look. */
export function flight(at: number, camera: [number, number, number], more: Partial<LinePicture> & { busy?: [string, NodeState, string?]; pitch?: number; gear?: boolean; dim?: boolean } = {}): LinePicture {
  const { busy, pitch = 2.5, gear = false, dim = false, ...rest } = more;
  return {
    words: WORDS, nodes: STOPS.map((n): LineStop => (n.id === busy?.[0] ? { ...n, state: busy[1], note: busy[2] ?? n.note } : { ...n, state: n.at <= at ? 'done' : 'ahead' })),
    start: START, heights: HEIGHTS, stretches: [{ from: START, to: at, kind: 'flown' }, { from: at, to: END, kind: 'aheadUnknown' }], marks: [],
    aircraft: { at, placed: !dim, pitch, gear, dim }, camera: { from: camera[0], to: camera[1], rise: camera[2] }, ...rest,
  };
}
/** Who is online ahead of a place: Example Control, then nobody, then the approach and the tower. */
const online = (at: number): Pick<LinePicture, 'stretches' | 'marks'> => ({
  stretches: ([{ from: START, to: at, kind: 'flown' }, { from: at, to: 7.9, kind: 'aheadAtc' }, { from: Math.max(at, 7.9), to: 9.2, kind: 'aheadNoAtc' }, { from: Math.max(at, 9.2), to: END, kind: 'aheadAtc' }] as LineStretch[]).filter((s) => s.to > s.from),
  marks: ([{ at: 1.7, kind: 'sector', label: 'Example Control', frequency: '126.700', station: 'control' }, { at: 9.2, kind: 'sector', label: 'XEXB Approach', frequency: '124.200', station: 'approach', likely: true }, { at: 10.9, kind: 'sector', label: 'XEXB Tower', frequency: '122.100', station: 'tower' }] as LineMark[]).filter((m) => m.at > at),
});
const rough: LineStretch = { from: 7.2, to: 7.9, kind: 'turbulence' };
export const steps = (under: string, ...list: [string, StepState][]): LineProps['steps'] => ({ under, words: STEP_WORDS, work: list.some(([, s]) => s === 'work'), onAll: () => {}, steps: list.map(([name, state]): Step => ({ name, state })) });
const BEFORE: [number, number, number] = [-11.75, -1, 0.5], FILING: [number, number, number] = [-9.6, -1.6, 0.5], CRUISE: [number, number, number] = [4, 11.9, 0.75];
const away = (left: number, at: number): LineStretch[] => [{ from: START, to: left, kind: 'flown' }, { from: left, to: at, kind: 'flownOffline' }, ...online(at).stretches.slice(1)];

type Stage = Pick<LineProps, 'model' | 'steps' | 'activity' | 'route'>;
/** The stages by the names they have in the approved drawing. */
export const STAGES: Record<string, Stage> = {
  ready: { model: flight(START, [-11.75, 1.4, 0.5]) },
  book: { model: flight(START, BEFORE, { busy: ['book', 'working'] }), activity: { kind: 'run', from: START, to: -10, work: true }, steps: steps('book', ['Open the booking page', 'done'], ['Find XAMPLE1', 'done'], ['Aircraft XX-AAA', 'work'], ['Off blocks 10:03Z', 'toCome'], ['Network', 'toCome'], ['Booked', 'toCome']) },
  plan: { model: flight(-10, BEFORE, { busy: ['plan', 'working'] }), route: 2 / 3, activity: { kind: 'run', from: -10, to: -8, work: true, doneAt: -10 }, steps: steps('plan', ['Open the planner', 'done'], ['XEXA to XEXB', 'done'], ['Make the plan', 'work'], ['Read the plan', 'toCome']) },
  file: { model: flight(-6, FILING, { busy: ['file', 'turn'] }), route: 1, steps: steps('file', ['Open the network page', 'done'], ['Fill in the form', 'done'], ['Tick the box on its page', 'turn'], ['Send', 'toCome']) },
  sent: { model: flight(-6, FILING, { busy: ['file', 'working', 'checking'] }), route: 1, activity: { kind: 'ask', from: -6, to: -6, work: true }, steps: steps('file', ['Sent', 'done'], ['The network has it', 'work']) },
  start: { model: flight(-6, [-9, 1.4, 0.6], { busy: ['start', 'working', '2 of 4'] }), route: 1, activity: { kind: 'run', from: -6, to: -4, work: true }, steps: steps('start', ['Example Sim', 'done'], ['Example Weather', 'done'], ['Example Tracker', 'work'], ['Example Client', 'toCome']) },
  failed: { model: flight(-6, [-9, 1.4, 0.6], { busy: ['start', 'failed', '2 of 4'] }), route: 1, steps: { under: 'start', words: STEP_WORDS, work: false, before: '2 running', onAll: () => {}, steps: [{ name: 'Example Tracker', state: 'failed', words: 'It closed again after 4 s.', press: { id: 'example', label: 'Start it again', icon: 'refresh', run: () => {} } }, { name: 'Example Client', state: 'stopped' }] } },
  conn: { model: flight(-4, [-7, 2.2, 0.7], { busy: ['connect', 'working'] }), route: 1, activity: { kind: 'ask', from: -2, to: -2, work: true, doneAt: -4 }, steps: steps('connect', ['Callsign XAMPLE1', 'done'], ['Connect', 'work'], ['Flight plan found', 'toCome']) },
  stand: { model: flight(0, [-1.6, 5.4, 0.75], { ...online(0), pitch: 0, gear: true }) },
  climb: { model: flight(3, [-0.2, 6, 0.75], { ...online(3), pitch: 5.3 }) },
  cruise: { model: flight(6.2, CRUISE, { stretches: [...online(6.2).stretches, rough], marks: online(6.2).marks }) },
  begins: { model: flight(4.4, CRUISE, { stretches: [...online(4.4).stretches, rough], marks: online(4.4).marks }) },
  away: { model: flight(6.6, CRUISE, { stretches: [...away(5.6, 6.6), rough], marks: online(6.6).marks, away: { at: 8.2, label: 'be back here' } }) },
  soon: { model: flight(7.6, CRUISE, { stretches: away(5.6, 7.6), marks: online(7.6).marks, away: { at: 8.2, label: 'be back here', soon: true } }) },
  back: { model: flight(7, CRUISE, { stretches: [...away(5.6, 7), rough], marks: online(7).marks }), activity: { kind: 'ask', from: 7, to: 7, work: true }, steps: steps('aircraft', ['Callsign is free', 'done'], ['Connect', 'work'], ['Flight plan found', 'toCome']) },
  offline: { model: flight(6.2, CRUISE, { stretches: [{ from: START, to: 6.2, kind: 'flown' }, { from: 6.2, to: END, kind: 'aheadUnknown' }, { ...rough, kind: 'storms' }] }) },
  nosim: { model: flight(5.9, CRUISE, { dim: true }) },
  descent: { model: flight(10, [7.7, 13.3, 0.75], { ...online(10), pitch: -1 }) },
  taxiin: { model: flight(11.9, [10.6, 14.1, 0.75], { pitch: 0, gear: true }) },
  done: { model: flight(END, [-1, 14.3, 1.05], { busy: ['gateIn', 'at'], stretches: [{ from: -0.7, to: END, kind: 'flown' }], start: -0.7, pitch: 0, gear: true }), steps: steps('ld', ['Complete the flight in the tracker', 'done'], ['Submit', 'work'], ['Report sent', 'toCome']) },
  noplan: { model: flight(6.2, CRUISE, { heights: [], nodes: STOPS.filter((n) => n.at >= 0 && n.at < 6).map((n) => ({ ...n, state: 'done' as const })), stretches: [{ from: 0, to: 6.2, kind: 'flown' }], start: 0 }) },
};

/** The scenes' list for the screen reader. The page builds its own from its words. */
export function said(p: LinePicture): string[] {
  const looks: Record<StretchKind, string> = {
    flown: p.aircraft.at < 0 ? 'Done to here.' : 'Flown to here.', flownOffline: 'Flown offline.', aheadAtc: 'ATC online ahead.', aheadNoAtc: 'Then no ATC seen online.', aheadUnknown: 'The rest is still to come.', turbulence: 'Turbulence ahead.', storms: 'Storms ahead.', untold: 'Warnings not read.',
  };
  const lines = p.stretches.map((s) => ({ at: s.from, last: (s.kind === 'turbulence' || s.kind === 'storms'), text: s.kind === 'aheadNoAtc' && s.from <= p.aircraft.at ? 'No ATC seen online here.' : looks[s.kind] }));
  const sectors = p.marks.filter((m) => m.kind === 'sector' && m.at > p.aircraft.at).map((m) => ({ at: m.at, last: false, text: `ATC ahead: ${[m.label, m.likely && 'likely', m.frequency].filter(Boolean).join(', ')}.` }));
  // A sector mark says more than the look of its stretch.
  const plain = sectors.length ? lines.filter((l) => l.text !== looks.aheadAtc) : lines;
  const all = [...plain, ...sectors].sort((a, b) => Number(a.last) - Number(b.last) || a.at - b.at).map((l) => l.text);
  if (p.away) all.push(`${p.away.label[0]?.toUpperCase() ?? ''}${p.away.label.slice(1)}.`);
  return all.filter((text, i) => all.indexOf(text) === i);
}
