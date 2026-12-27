// What the core says before the next flight, and where to fly, in words as it makes them (BeforeYouGo.cs, FlyNext.cs): for the tests of Insights and its scenes.
import type { BeforeYouGo, FlyNext } from '../state.ts';

const offer = (to: string, more: Partial<FlyNext['offers'][number]>): FlyNext['offers'][number] => ({ kind: 'place', from: 'XEXA', to, on: '2025-03-17', airMinutes: null, landings: 0, type: null, routeOn: null, of: 0, asLong: 0, unknown: 0, unreadable: 0, leftOut: false, bySession: false, words: '', ...more });
const WAY = offer('XEXB', { kind: 'way', on: '2026-01-10', airMinutes: 101, words: 'The way you came, 1:41 h in the air.' });
export const ideas = (more: Partial<FlyNext> = {}): FlyNext => ({
  stand: { code: 'XEXA', fromSim: false, reason: null, on: '2026-01-10', words: 'From XEXA, where your last flight with wayPoint ended. The sim is not read now.' },
  offers: [WAY,
    offer('XEXC', { landings: 2, of: 6, words: 'Longest not seen of 6 airports from your flights with wayPoint, 2 landings there.' }),
    offer('XEXE', { kind: 'type', on: '2025-10-11', type: 'XPRP', routeOn: '2025-09-16', of: 2, words: 'XPRP, longest not flown of 2 types with wayPoint.' })],
  toCome: 0, ...more,
});
/** After the first flight there is only the way back. */
export const wayBack = (): FlyNext => ideas({ offers: [WAY] });

const been = (more: Partial<BeforeYouGo['been']>): BeforeYouGo['been'] => ({ landings: 0, starts: 0, flights: 40, mayHaveBeen: 0, notRecorded: 0, toCome: 0, sessionsHere: 0, sessionsUnknown: 0, first: false, ...more });
export const planned = (more: Partial<BeforeYouGo> = {}): BeforeYouGo => ({
  from: 'XEXA', to: 'XEXC', type: 'XTWN', been: been({ landings: 5, starts: 5 }), last: { id: 'f1', date: '2026-01-02', type: 'XTWN', runway: '24L', across: 9, g: 1.29, sure: true },
  runways: null, taxiIn: null, taxiInPlan: 5, stable: null, airTime: null, waiting: 0, onlyRunways: false, sets: { 'been.landings': 'to=XEXC', 'been.starts': 'from=XEXC' },
  lines: [
    { id: 'been', on: null, words: '5 landings there in 40 flights with wayPoint.' }, { id: 'last', on: '2026-01-02', words: 'runway 24L, 9 kt across, 1.29 G.' },
    { id: 'runways', on: null, words: '24L on 4 of 5 landings, 06R on 1.' }, { id: 'taxiIn', on: null, words: '6 min, the middle of 5 landings. The plan gives 5 min.' },
    { id: 'stable', on: null, words: 'Stable at 1,000 ft on 4 of 5 landings.' }, { id: 'airTime', on: null, words: '1:38 h to 1:46 h over 4 flights on this route on the XTWN.' },
    { id: 'goal:descent', on: null, words: 'Met on 3 of your last 5 flights that can be judged, on the XTWN.' },
  ], ...more,
});
export const firstTime = (): BeforeYouGo => planned({ to: 'XEXB', been: been({ first: true }), last: null, lines: [{ id: 'been', on: null, words: 'First time for you.' }] });
