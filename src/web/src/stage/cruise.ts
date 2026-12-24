// Cruise: how far to go, the level and the speeds, the warning ahead, and the way to step away.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { stepAway } from './buttons.ts';
import { cruisePlace, gateAt, heightsOf, nodesOf, warningStretch, type LineModel, type LineStretch } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { cruiseList } from './more.ts';
import { netOf } from './net.ts';
import { headOf } from './head.ts';
import { pictureOf } from './picture.ts';
import { pitchAt } from './pitch.ts';
import { mostUrgent, notAnswering, warningSentence, withPause } from './sentence.ts';
import { airspeed, freshPitch, fuel, groundSpeed, inOrder, landing, level, toGo, wind, type Page } from './values.ts';

function line(s: Snapshot, page: Page): LineModel {
  const { at, placed } = cruisePlace(s, page), nodes = nodesOf(s, page.lost);
  // Who is online on the rest of it is not told yet, so it claims nothing. Without a plan nothing is ahead.
  const ahead: LineStretch[] = live.plan(s) ? [{ from: at, to: gateAt.on, kind: 'aheadUnknown', label: null }] : [];
  return {
    nodes, start: nodes[0]?.at ?? gateAt.off, heights: heightsOf(s), marks: [],
    stretches: [{ from: gateAt.off, to: at, kind: 'flown', label: null }, ...ahead, ...(page.lost ? [] : warningStretch(s, at))],
    aircraft: { at, placed, pitch: pitchAt(at, freshPitch(s, page)), type: live.aircraftType(s)?.value ?? live.planType(s) ?? null, gear: false, dim: !placed },
    camera: { from: 4, to: 11.9, rise: 0.75 },
  };
}

export function cruise(s: Snapshot, page: Page): StageDrawing {
  const list = cruiseList(s, page), drawn = line(s, page);
  return {
    sentence: page.lost ? notAnswering(s, page) : withPause(s, page, mostUrgent(warningSentence(s, page))),
    values: inOrder(s, page, list, toGo(s, page), level(s, page), airspeed(s, page), groundSpeed(s, page), wind(s, page), fuel(s, page), landing(s, page)),
    buttons: { filled: null, quiet: stepAway(s, page), link: null },
    list, line: drawn, picture: pictureOf(drawn, headOf(s), live.toGo(s) ?? null), net: netOf(s, page, false), activity: null,
  };
}
