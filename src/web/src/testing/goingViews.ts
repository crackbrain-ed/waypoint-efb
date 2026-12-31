// A flight that goes back or lands elsewhere, as the core tells it: asked, and once the pilot has said it. Everything in it is invented.
import type { GoingKind, Snapshot } from '../state.ts';
import { load } from './snapshots.ts';

export const AIRPORT = { back: 'XEXA', elsewhere: 'XEXC' } as const, NAME = { back: 'Example Field', elsewhere: 'Example South' } as const;
export const AHEAD = [['XEXC', NAME.elsewhere], ['XEXD', 'Example North'], ['XEXE', null]] as const;
export const minutes = (s: Snapshot, n: number) => new Date(Date.parse(s.now) + n * 60000).toISOString();

/** The core has seen it turn a moment ago. */
export function asked(kind: GoingKind, name = 'vatsim-climb'): Snapshot {
  const s = load(name);
  s.flight!.goingAsk = { kind, airport: AIRPORT[kind], name: NAME[kind], at: minutes(s, -1), ...(kind === 'back' ? { answers: ['yes', 'no'] } : { answers: ['yes', 'other', 'no'], allAhead: true, airports: AHEAD.map(([icao, name]) => ({ icao, name })) }) };
  return s;
}

/** The arrival is the new airport's from then on; the plan stays the booked one. */
export function goes(kind: GoingKind, name = 'vatsim-climb', left = 7): Snapshot {
  const s = load(name), f = s.flight!, airport = AIRPORT[kind], { departure } = f.weather!, net = f.network!;
  f.goingTo = { kind, airport, name: NAME[kind], booked: 'XEXB', seenAt: minutes(s, -2), saidAt: minutes(s, -1), stage: s.stage.id! };
  f.weather = { departure, arrival: { ...departure!, icao: airport, text: `${airport} 100950Z 25008KT 9999 -RA FEW012 BKN025 07/04 Q1009`, source: 'sim', letter: null, report: { ...departure!.report!, qnhHpa: 1009 } } } as typeof f.weather;
  f.network = { ...net, arrival: { ...net.arrival!, icao: airport, atis: { ...net.arrival!.atis, landing: ['16'], departure: ['16'], letter: 'C' }, online: [], plannedRunway: null } } as typeof f.network;
  if (f.place && !('cantTell' in f.place)) {
    const there = { ident: airport, distanceNm: left * 5, minutes: left, altitudeFt: null };
    f.place = { ...f.place, lastIdent: airport, next: there, upcoming: [there], toGoNm: left * 5, toGoMinutes: left, landingAbout: minutes(s, left), todNm: null, todMinutes: null, todAbout: null, tocNm: null, tocMinutes: null, tocAbout: null, plannedLevelFt: null, planFuelHereKg: null } as typeof f.place;
  }
  if (f.brief) f.brief = { ...f.brief, lines: [{ id: 'runway', text: 'Runway 16: crosswind 8 kt from the right.', before: null, strong: null, warn: false }], rows: [] } as typeof f.brief;
  delete f.sector;
  delete f.warning;
  return s;
}

export const goingViews = {
  back: () => [asked('back'), false], elsewhere: () => { const s = asked('elsewhere', 'vatsim-cruise'); delete s.flight!.warning; return [s, false]; },
  afterBack: () => [goes('back'), false], afterElsewhere: () => [goes('elsewhere', 'vatsim-cruise', 12), false], afterDescent: () => [goes('back', 'vatsim-descent'), false],
} satisfies Record<string, () => [Snapshot, boolean]>;
