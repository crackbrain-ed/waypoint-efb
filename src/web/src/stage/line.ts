// The line of a stage: the same for all of them but for where the aircraft is and which part of it is in the picture.
import type { Snapshot } from '../state.ts';
import { screenStage } from '../flightScreen.ts';
import { live } from '../wire/select.ts';
import { awayMark } from './away.ts';
import { forkOf } from './fork.ts';
import { BEFORE, gateAt, heightsOf, nodesOf, pointsOf, warningStretch, type LineModel, type LineStretch, type Place } from './linePlace.ts';
import { cameraOf } from './leg.ts';
import { offlineOf } from './offline.ts';
import type { StageList } from './more.ts';
import { pitchAt } from './pitch.ts';
import { untoldStretch } from './sector.ts';
import { sectorsOf } from './sectors.ts';
import { unheard } from './sentence.ts';
import { freshPitch, type Page } from './values.ts';
import { windsOf } from './wind.ts';

export interface Shape {
  /** Before the flight. After that it is the leg (leg.ts). */
  camera?: [from: number, to: number];
  /** The stop the stage is at. */
  own?: LineModel['own'];
  /** On its wheels. In the air nothing tells where the gear is, so it is drawn without. */
  ground?: true;
  /** The points of the plan ahead: with their distance, or with the plan's levels. */
  points?: 'distance' | 'level';
  /** The direction the aircraft moves in, or will. */
  along: number | null;
  /** The stops before the flight, where the line begins with them, and their lists. */
  before?: { nodes: LineModel['nodes']; start: number; stops: Record<string, StageList> } | null;
}

const gates = { topOfClimb: 'toc', topOfDescent: 'tod', landing: 'ld' } as const;

export function lineOf(s: Snapshot, page: Page, { at, placed, stands = placed }: Place, { camera, own = null, ground, points, along, before }: Shape): LineModel {
  const nodes = [...(before?.nodes ?? []), ...nodesOf(s, page.lost, at, stands)], start = before?.start ?? (at < gateAt.off ? BEFORE : nodes[0]?.at ?? gateAt.off);
  // Without a plan nothing is ahead but the stops before the flight, and at the end nothing at all.
  const atc = live.plan(s) && placed && !unheard(s) ? sectorsOf(s, page, at) : null, ahead: LineStretch[] = at >= gateAt.on ? [] : atc?.stretches ?? (live.plan(s) ? [{ from: at, to: gateAt.on, kind: 'aheadUnknown', label: null }] : before && at < gateAt.off ? [{ from: at, to: gateAt.off, kind: 'aheadUnknown', label: null }] : []);
  const marks = [...(atc?.marks ?? []), ...(points && placed ? pointsOf(s, at, points === 'level') : [])];
  return {
    nodes, start, own, heights: heightsOf(s), marks, winds: windsOf(s, page, at, along), away: placed ? awayMark(s, page, at) : null,
    stretches: [{ from: Math.min(start, gateAt.off), to: at, kind: 'flown', label: null }, ...offlineOf(s, page, at, placed), ...ahead, ...(page.lost || unheard(s) || !placed ? [] : [...warningStretch(s, at), ...untoldStretch(s, at, gateAt[gates[live.sectorGate(s) ?? 'landing']])])],
    aircraft: { at, placed, pitch: pitchAt(ground ? gateAt.off : at, freshPitch(s, page)), type: live.aircraftType(s)?.value ?? live.planType(s) ?? null, gear: !!ground, dim: !placed },
    camera: camera ? { from: camera[0], to: camera[1], rise: 0.75 } : cameraOf(s, nodes, { at, placed }, marks, ground), fork: forkOf(s, screenStage(s) === 'prepare', { page }),
  };
}
